using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

// Each ray is addressed by its intersection with a fixed horizontal plane. From any
// height, the first surface seen looking down that ray bounds direct access to sky.
internal sealed class SkyVisibility : IDisposable {
    const int Sub=4, Batch=4096, Upload=32, Page=256, Bin=8, Format=9;
    internal readonly WindowSkylight windows;
    internal static readonly Vector3[] Directions=MakeDirections();
    readonly Bounds domain;
    readonly float span, bottom, height, middle, loX, loZ;
    readonly int coarse,n;
    internal const int SunLayer=9;
    readonly ushort[][] layers=new ushort[SunLayer+1][];
    readonly Vector3 sunward;
    Vector3 Direction(int dir){return dir==SunLayer?sunward:Directions[dir];}
    readonly List<Bounds> structures=new List<Bounds>();
    sealed class Moving {
        internal Collider collider;internal Bounds bounds;internal bool active;
        internal Transform transform;internal GameObject owner;internal bool rigidShape;internal MeshCollider meshCollider;
        internal Matrix4x4 pose;internal Mesh mesh;
    }
    readonly Dictionary<int,Moving> tracked=new Dictionary<int,Moving>();
    readonly HashSet<Destructible> destructibles=new HashSet<Destructible>();
    readonly List<int> gone=new List<int>();
    readonly List<Bounds> dirty=new List<Bounds>();
    internal readonly HashSet<int> ChangedBins=new HashSet<int>();
    readonly HashSet<int> uploadIds=new HashSet<int>();
    readonly List<int> uploadOrder=new List<int>();
    readonly ushort[] page=new ushort[Page*Page];
    readonly ushort[] skyPage=new ushort[Page*Page*4];
    readonly int[] sampled;
    readonly int binsAcross,tilesAcross;
    int generation;
    Texture2D atlas,upload,skyUpload,sunDepth;
    BakeRays batch;
    internal bool Cached {get;private set;}
    internal int Recasts {get;private set;}
    internal int Revision {get;private set;}
    internal int Size {get{return n;}}
    internal int Watched {get{return tracked.Count;}}
    internal Texture Texture {get{return atlas;}}
    static Vector3[] MakeDirections(){
        var a=new Vector3[9];a[0]=Vector3.up;
        for(int i=1;i<a.Length;i++)a[i]=Quaternion.Euler(0,(i-1)*45f,0)*new Vector3(0,.58f,.815f).normalized;
        return a;
    }
    static bool Relevant(Collider c,Scene scene){
        return c && c.gameObject.layer==0 && !c.isTrigger && c.gameObject.scene==scene &&
            !c.GetComponentInParent<Actor>() && !c.GetComponentInParent<Vehicle>() && !c.GetComponentInParent<Weapon>() &&
            !c.GetComponentInParent<Projectile>() && !c.GetComponentInParent<Camera>();
    }
    static bool Articulated(Collider c){
        if(c.GetComponentInParent<Animator>() || c.GetComponentInParent<Animation>())return true;
        for(var t=c.transform;t;t=t.parent){
            if(t.name.IndexOf("door",StringComparison.OrdinalIgnoreCase)>=0 || t.name.IndexOf("gate",StringComparison.OrdinalIgnoreCase)>=0)return true;
        }
        return false;
    }
    static bool CanMove(Collider c){return (c.attachedRigidbody && (Active(c) || !c.GetComponentInParent<Destructible>())) || Articulated(c);}
    static bool Active(Collider c){return c && c.enabled && c.gameObject.activeInHierarchy;}
    static Mesh MeshOf(Collider c){var m=c as MeshCollider;return m?m.sharedMesh:null;}
    // The native destruction callback brackets the exact intact and broken geometry.
    // Dormant destructibles do not need a transform poll in every gameplay frame.
    internal void NewDestructible(Destructible owner){
        if(!destructibles.Add(owner))return;
        ChangedGroup(owner.gameObject);
    }
    internal void ChangedGroup(GameObject root){
        if(!root || !root.activeInHierarchy)return;
        var scene=SceneManager.GetActiveScene();
        foreach(var c in root.GetComponentsInChildren<Collider>()){
            if(!Active(c) || !Relevant(c,scene))continue;
            dirty.Add(c.bounds);
            if(CanMove(c))Track(c);
        }
    }
    internal void Track(Collider c){
        if(!c || tracked.ContainsKey(c.GetInstanceID()))return;
        bool active=Active(c);
        tracked.Add(c.GetInstanceID(),new Moving{collider=c,transform=c.transform,owner=c.gameObject,active=active,
            rigidShape=c.attachedRigidbody && !Articulated(c),meshCollider=c as MeshCollider,
            bounds=active?c.bounds:new Bounds(),pose=c.transform.localToWorldMatrix,mesh=MeshOf(c)});
        if(atlas && active)dirty.Add(c.bounds);
    }
    internal SkyVisibility(MapLightScene scene,List<MapWindow> openings,Action<string> log){
        sunward=scene.towardSun;
        var sc=SceneManager.GetActiveScene();bool any=false;Bounds world=new Bounds();
        foreach(var owner in Object.FindObjectsOfType<Destructible>(true))if(owner.gameObject.scene==sc)destructibles.Add(owner);
        foreach(var c in Object.FindObjectsOfType<Collider>(true)){
            if(!Relevant(c,sc))continue;
            if(CanMove(c))Track(c);
            if(!Active(c))continue;
            var b=c.bounds;if(b.size.sqrMagnitude<.001f)continue;
            if(!any){world=b;any=true;}else world.Encapsulate(b);
            if(!(c is TerrainCollider))structures.Add(b);
        }
        if(!any)world=new Bounds(Vector3.zero,Vector3.one*16);
        world.Expand(new Vector3(8,8,8));domain=world;
        bottom=world.min.y;height=Mathf.Max(1,world.size.y);middle=bottom+height*.5f;
        span=Mathf.Max(world.size.x,world.size.z)+height*1.41f+4;
        loX=world.center.x-span*.5f;loZ=world.center.z-span*.5f;
        coarse=Mathf.Clamp(Mathf.CeilToInt(span/8),16,192);n=coarse*Sub+1;
        if(n*3>SystemInfo.maxTextureSize)throw new NotSupportedException("Sky atlas exceeds the device texture limit");
        sampled=new int[n*n];binsAcross=(n+Bin-1)/Bin;tilesAcross=(n+Upload-1)/Upload;
        for(int dir=0;dir<layers.Length;dir++)layers[dir]=new ushort[n*n];
        batch=new BakeRays(Batch);
        windows=new WindowSkylight(world,openings);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        string file=scene.path==null?null:Path.Combine(Path.GetDirectoryName(scene.path),"sky"+Format+"-"+MapLightCache.Hex(scene.key)+"-"+MovingSignature()+".bin");
        if(file!=null && File.Exists(file))try{Cached=Read(file);}catch(IOException){}catch(InvalidDataException){}
        if(!Cached){
            for(int dir=0;dir<layers.Length;dir++)Bake(dir);
            windows.Bake(openings,batch);
            if(file!=null)try{Save(file);}catch(IOException e){log("Sky visibility cache: "+e.Message);}catch(UnauthorizedAccessException e){log("Sky visibility cache: "+e.Message);}
        }
        try{CreateTexture();windows.Upload();}
        catch{Dispose();throw;}
        structures.Clear();
        log("Window sky: "+openings.Count+" portal records, "+windows.ProbeCount+" receiver probes, "+windows.Casts+" shallow rays, cached="+Cached);
        log("World sky and sun "+(Cached?"cache hit":"built")+" grid="+n+"x"+n+"x"+layers.Length+" span="+span.ToString("F1")+" bounds="+domain+" rays="+Recasts+" movers="+tracked.Count+" ms="+clock.ElapsedMilliseconds);
    }
    string MovingSignature(){
        var ids=new List<string>();
        foreach(var s in tracked.Values){
            var p=s.collider.transform;var b=s.bounds;var q=p.rotation;
            ids.Add(s.collider.name+"|"+s.active+"|"+p.position.ToString("F2")+"|"+q.ToString("F3")+"|"+b.size.ToString("F2"));
        }
        ids.Sort(StringComparer.Ordinal);
        using(var sha=SHA256.Create())return MapLightCache.Hex(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",ids.ToArray())))).Substring(0,12);
    }
    bool Read(string file){
        using(var stream=File.OpenRead(file))using(var r=new BinaryReader(stream)){
            if(r.ReadInt32()!=0x57534b59 || r.ReadInt32()!=Format || r.ReadInt32()!=n || r.ReadSingle()!=span || r.ReadSingle()!=loX || r.ReadSingle()!=loZ || r.ReadSingle()!=bottom || r.ReadSingle()!=height)return false;
            if(!windows.Matches(r))return false;
            byte[] expected=r.ReadBytes(32);
            using(var sha=SHA256.Create())using(var zipped=new DeflateStream(stream,CompressionMode.Decompress)){
                var bytes=new byte[65536];
                foreach(var layer in CacheLayers()){
                    int length=Buffer.ByteLength(layer);
                    for(int at=0;at<length;){
                        int got=zipped.Read(bytes,0,Math.Min(bytes.Length,length-at));if(got==0)return false;
                        sha.TransformBlock(bytes,0,got,bytes,0);Buffer.BlockCopy(bytes,0,layer,at,got);at+=got;
                    }
                }
                sha.TransformFinalBlock(new byte[0],0,0);
                if(zipped.ReadByte()!=-1 || expected.Length!=32)return false;
                for(int i=0;i<32;i++)if(sha.Hash[i]!=expected[i])return false;
                return true;
            }
        }
    }
    IEnumerable<Array> CacheLayers(){foreach(var a in layers)yield return a;foreach(var a in windows.depths)yield return a;foreach(var a in windows.volume)if(a!=null)yield return a;}
    void Save(string file){
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=File.Create(tmp))using(var w=new BinaryWriter(stream))using(var sha=SHA256.Create()){
                w.Write(0x57534b59);w.Write(Format);w.Write(n);w.Write(span);w.Write(loX);w.Write(loZ);w.Write(bottom);w.Write(height);
                windows.Layout(w);long header=stream.Position;w.Write(new byte[32]);
                using(var zipped=new DeflateStream(stream,System.IO.Compression.CompressionLevel.Fastest,true)){
                    var bytes=new byte[65536];
                    foreach(var layer in CacheLayers())for(int at=0;at<Buffer.ByteLength(layer);at+=bytes.Length){
                        int count=Math.Min(bytes.Length,Buffer.ByteLength(layer)-at);Buffer.BlockCopy(layer,at,bytes,0,count);
                        sha.TransformBlock(bytes,0,count,bytes,0);zipped.Write(bytes,0,count);
                    }
                }
                sha.TransformFinalBlock(new byte[0],0,0);stream.Position=header;w.Write(sha.Hash);
            }
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    void Grid(Vector3 p,int dir,out float x,out float z){
        var d=Direction(dir);float t=(p.y-middle)/d.y;
        x=(p.x-t*d.x-loX)*(n-1)/span;z=(p.z-t*d.z-loZ)*(n-1)/span;
    }
    RectInt Project(Bounds b,int dir){
        float x,z;Grid(b.center,dir,out x,out z);
        var ext=b.extents;var d=Direction(dir);float s=(n-1)/span;
        float dx=(ext.x+ext.y*Mathf.Abs(d.x/d.y))*s+1, dz=(ext.z+ext.y*Mathf.Abs(d.z/d.y))*s+1;
        int x0=Mathf.Clamp(Mathf.FloorToInt(x-dx),0,n),z0=Mathf.Clamp(Mathf.FloorToInt(z-dz),0,n);
        return new RectInt(x0,z0,Mathf.Clamp(Mathf.CeilToInt(x+dx)+1,0,n)-x0,Mathf.Clamp(Mathf.CeilToInt(z+dz)+1,0,n)-z0);
    }
    readonly int[] writes=new int[Batch];
    void Add(int dir,int x,int z){
        var d=Direction(dir);var p=new Vector3(loX+x*span/(n-1),middle,loZ+z*span/(n-1));
        float t=height*.5f/d.y;
        writes[batch.Count]=z*n+x;batch.Segment(p+t*d,p-t*d);if(batch.Count==Batch)Flush(dir);
    }
    void Flush(int dir){
        if(batch.Count==0)return;
        bool old=Physics.queriesHitBackfaces;
        try{Physics.queriesHitBackfaces=true;batch.Run();}finally{Physics.queriesHitBackfaces=old;}
        var layer=layers[dir];for(int i=0;i<batch.Count;i++){
            var hit=batch.Hit(i);int id=writes[i];ushort depth=hit.distance>0?(ushort)Mathf.Clamp(Mathf.RoundToInt((hit.point.y-bottom)/height*65535),0,65535):(ushort)0;
            if(layer[id]==depth)continue;
            layer[id]=depth;if(atlas)MarkSample(dir,id);
        }
        Recasts+=batch.Count;batch.Count=0;
    }
    void Bake(int dir){
        for(int z=0;z<n;z+=Sub)for(int x=0;x<n;x+=Sub)Add(dir,x,z);
        Flush(dir);
        var fine=new bool[coarse*coarse];
        foreach(var b in structures){
            var rect=Project(b,dir);
            for(int z=rect.yMin/Sub;z<coarse && z<=rect.yMax/Sub;z++)
                for(int x=rect.xMin/Sub;x<coarse && x<=rect.xMax/Sub;x++)fine[z*coarse+x]=true;
        }
        var layer=layers[dir];float unit=height/65535;
        for(int z=0;z<n;z++)for(int x=0;x<n;x++){
            if(z%Sub==0 && x%Sub==0)continue;
            int cx=Math.Min(x/Sub,coarse-1),cz=Math.Min(z/Sub,coarse-1),i=cz*Sub*n+cx*Sub;
            float a=layer[i],b=layer[i+Sub],c=layer[i+Sub*n],d=layer[i+Sub*n+Sub];
            if(fine[cz*coarse+cx] || (Mathf.Max(Mathf.Max(a,b),Mathf.Max(c,d))-Mathf.Min(Mathf.Min(a,b),Mathf.Min(c,d)))*unit>2.5f)Add(dir,x,z);
            else{
                float u=(x-cx*Sub)/(float)Sub,v=(z-cz*Sub)/(float)Sub;
                layer[z*n+x]=(ushort)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(a,b,u),Mathf.Lerp(c,d,u),v));
            }
        }
        Flush(dir);
    }
    void PackRow(ushort[] data,int x,int z,int count,ushort[] dest,int start){
        int a=z*n+x,b=Math.Min(z+1,n-1)*n+x;
        for(int j=0;j<count;j++){
            int next=x+j+1<n?1:0;
            dest[start++]=data[a];dest[start++]=data[a+next];dest[start++]=data[b];dest[start++]=data[b+next];a++;b++;
        }
    }
    void CreateTexture(){
        int size=n*3;var pixels=new ushort[size*size*4];
        for(int d=0;d<9;d++)for(int z=0;z<n;z++)PackRow(layers[d],0,z,n,pixels,4*(((d/3)*n+z)*size+(d%3)*n));
        atlas=new Texture2D(size,size,TextureFormat.RGBA64,false,true){name="RF world sky depth neighbourhoods",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
        atlas.SetPixelData(pixels,0);atlas.Apply(false,true);
        sunDepth=new Texture2D(n,n,TextureFormat.R16,false,true){name="RF fixed sunlight depth",filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
        sunDepth.SetPixelData(layers[SunLayer],0);sunDepth.Apply(false,true);
        Shader.SetGlobalTexture("_RFFixedSunDepth",sunDepth);
        Shader.SetGlobalVector("_RFFixedSun",sunward);
        upload=new Texture2D(Page,Page,TextureFormat.R16,false,true);
        skyUpload=new Texture2D(Page,Page,TextureFormat.RGBA64,false,true);
        Shader.SetGlobalTexture("_RFWorldSkyDepth",atlas);
        Shader.SetGlobalVector("_RFWorldGrid",new Vector4(loX,loZ,1/span,n));
        var ds=new Vector4[9];for(int i=0;i<9;i++)ds[i]=Directions[i];Shader.SetGlobalVectorArray("_RFWorldDirs",ds);
    }
    internal void Enable(bool on){Shader.SetGlobalVector("_RFWorldHeight",new Vector4(bottom,height,middle,on?1:0));}
    internal float Visible(Vector3 p,int dir){
        float x,z;Grid(p,dir,out x,out z);if(x<0 || z<0 || x>n-1 || z>n-1)return 1;
        int x0=Math.Min((int)x,n-2),z0=Math.Min((int)z,n-2),i=z0*n+x0;float u=x-x0,v=z-z0;
        var a=layers[dir];float h=(p.y+.09f-bottom)*(65535f/height);
        return Mathf.Lerp(Mathf.Lerp(a[i]<=h?1:0,a[i+1]<=h?1:0,u),Mathf.Lerp(a[i+n]<=h?1:0,a[i+n+1]<=h?1:0,u),v);
    }
    internal void Changes(){
        bool synced=Physics.autoSyncTransforms;
        foreach(var kv in tracked){
            var m=kv.Value;
            if(!m.collider){if(m.active)dirty.Add(m.bounds);gone.Add(kv.Key);continue;}
            bool active=m.collider.enabled && m.owner.activeInHierarchy;
            if(!active && !m.active)continue;
            var pose=m.transform.localToWorldMatrix;bool moved=!m.pose.Equals(pose);
            var mesh=m.meshCollider?m.meshCollider.sharedMesh:null;
            if(active && m.active && !moved && m.rigidShape && m.mesh==mesh)continue;
            if(!synced && active && (!m.active || moved)){Physics.SyncTransforms();synced=true;}
            var b=active?m.collider.bounds:new Bounds();
            if(m.active==active && !moved && m.bounds.Equals(b) && m.mesh==mesh)continue;
            if(m.active)dirty.Add(m.bounds);if(active)dirty.Add(b);
            m.bounds=b;m.pose=pose;m.active=active;m.mesh=mesh;
        }
        foreach(int id in gone)tracked.Remove(id);gone.Clear();if(dirty.Count==0)return;
        if(!synced)Physics.SyncTransforms();
        ChangedBins.Clear();uploadIds.Clear();uploadOrder.Clear();
        for(int dir=0;dir<layers.Length;dir++){
            generation++;
            foreach(var b in dirty){
                RectInt r=Project(b,dir);
                float ceiling=(b.max.y-bottom)*65535f/height+1;
                for(int z=r.yMin;z<r.yMax;z++)for(int x=r.xMin;x<r.xMax;x++){
                    int id=z*n+x;
                    // An intact surface above both ends of the movement still blocks this ray.
                    if(sampled[id]==generation || layers[dir][id]>ceiling)continue;
                    sampled[id]=generation;Add(dir,x,z);
                }
            }
            Flush(dir);
        }
        // Diffuse window light is baked at deployment. Moving occluders still update direct sunlight.
        dirty.Clear();
        if(uploadOrder.Count>0){UploadChanges();Revision++;}
    }
    internal void VisitBins(Bounds b,Action<int> visit){
        for(int dir=0;dir<9;dir++){
            var r=Project(b,dir);if(r.width==0 || r.height==0)continue;
            for(int z=r.yMin/Bin;z<=(r.yMax-1)/Bin;z++)for(int x=r.xMin/Bin;x<=(r.xMax-1)/Bin;x++)visit((dir*binsAcross+z)*binsAcross+x);
        }
    }
    void MarkSample(int dir,int id){
        int x=id%n,z=id/n;
        MarkCell(dir,x,z);
        if(dir==SunLayer)return;
        if(x>0)MarkCell(dir,x-1,z);
        if(z>0)MarkCell(dir,x,z-1);
        if(x>0 && z>0)MarkCell(dir,x-1,z-1);
    }
    void MarkCell(int dir,int x,int z){
        ChangedBins.Add((dir*binsAcross+z/Bin)*binsAcross+x/Bin);
        int key=(dir*tilesAcross+z/Upload)*tilesAcross+x/Upload;
        if(uploadIds.Add(key))uploadOrder.Add(key);
    }
    void UploadChanges(){
        const int across=Page/Upload,capacity=across*across;
        for(int start=0;start<uploadOrder.Count;start+=capacity){
            int count=Math.Min(capacity,uploadOrder.Count-start);bool skyChanged=false,sunChanged=false;
            for(int j=0;j<count;j++){
                int k=uploadOrder[start+j],x=k%tilesAcross*Upload,z=(k/tilesAcross)%tilesAcross*Upload,d=k/(tilesAcross*tilesAcross);
                int p=j%across*Upload+j/across*Upload*Page;
                if(d==SunLayer)sunChanged=true;else skyChanged=true;
                for(int row=0;row<Math.Min(Upload,n-z);row++){
                    int width=Math.Min(Upload,n-x);
                    if(d==SunLayer)Array.Copy(layers[d],(z+row)*n+x,page,p+row*Page,width);
                    else PackRow(layers[d],x,z+row,width,skyPage,4*(p+row*Page));
                }
            }
            if(sunChanged){upload.SetPixelData(page,0);upload.Apply(false);}
            if(skyChanged){skyUpload.SetPixelData(skyPage,0);skyUpload.Apply(false);}
            for(int j=0;j<count;j++){
                int k=uploadOrder[start+j],x=k%tilesAcross*Upload,z=(k/tilesAcross)%tilesAcross*Upload,d=k/(tilesAcross*tilesAcross);
                bool solar=d==SunLayer;
                Graphics.CopyTexture(solar?upload:skyUpload,0,0,j%across*Upload,j/across*Upload,Math.Min(Upload,n-x),Math.Min(Upload,n-z),solar?sunDepth:atlas,0,0,solar?x:(d%3)*n+x,solar?z:(d/3)*n+z);
            }
        }
    }
    public void Dispose(){Enable(false);windows.Dispose();if(batch!=null)batch.Dispose();if(upload)Object.Destroy(upload);if(skyUpload)Object.Destroy(skyUpload);if(atlas)Object.Destroy(atlas);if(sunDepth)Object.Destroy(sunDepth);}
}
