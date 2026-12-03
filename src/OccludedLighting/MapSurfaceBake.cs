using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// Orthographic charts use actual rendered geometry/UVs, including non-readable workshop meshes.
// Depth peeling visits stacked floors in the same column before advancing to the next columns.
internal sealed class MapSurfaceBake : IDisposable {
    const int Pixels=24, Across=8, Batch=Across*Across, Size=Pixels*Across;
    const float FloorWidth=18;
    sealed class View {
        internal Vector3 eye,dir,right,up,extent;
        internal MapLightScene.Slot source;
        internal List<MapLightScene.Slot> floor,instances;
    }
    readonly MapLightScene scene;
    readonly Shader shader;
    readonly Dictionary<Material,Material> copies=new Dictionary<Material,Material>();
    readonly RenderTexture color;
    readonly RenderTexture[] geo=new RenderTexture[2];
    readonly Color[] colors=new Color[Size*Size],points=new Color[Size*Size];
    readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
    readonly bool[] active=new bool[Batch];
    bool disposed,error;
    int pending;
    internal string Progress {get;private set;}
    internal MapSurfaceBake(MapLightScene scene,Shader shader){
        this.scene=scene;this.shader=shader;
        try{color=Target(24);geo[0]=Target(0);geo[1]=Target(0);}
        catch{Dispose();throw;}
    }
    static RenderTexture Target(int depth){
        var t=new RenderTexture(Size,Size,depth,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
        t.filterMode=FilterMode.Point;if(!t.Create() || t.format!=RenderTextureFormat.ARGBFloat){
            Object.Destroy(t);throw new InvalidOperationException("Could not create the float map sampling target");
        }
        return t;
    }
    static float Half(Bounds b,Vector3 axis){var e=b.extents;return Mathf.Abs(axis.x)*e.x+Mathf.Abs(axis.y)*e.y+Mathf.Abs(axis.z)*e.z;}
    struct Template : IEquatable<Template> {
        internal Mesh mesh;internal Material material;internal int index;internal Matrix4x4 axes;internal Vector3 bounds;
        public bool Equals(Template t){return mesh==t.mesh && material==t.material && index==t.index && axes.Equals(t.axes) && bounds.Equals(t.bounds);}
        public override bool Equals(object o){return o is Template && Equals((Template)o);}
        public override int GetHashCode(){return ((mesh.GetInstanceID()*397)^material.GetInstanceID())*397^index^axes.GetHashCode()^bounds.GetHashCode();}
    }
    internal readonly Dictionary<int,List<MapLightScene.Slot>> coincident=new Dictionary<int,List<MapLightScene.Slot>>();
    internal int Charts;internal long ConsumeTicks;
    List<View> Emitters(MapLightScene.Slot only){
        var views=new List<View>();
        var axes=new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};
        var templates=new Dictionary<Template,List<MapLightScene.Slot>>();var samePose=new Dictionary<Template,MapLightScene.Slot>();coincident.Clear();
        foreach(var slot in scene.sources){
            if(only!=null && slot!=only)continue;
            if(!FixtureFilter.Allows(slot.face,slot.mask))continue;
            List<MapLightScene.Slot> instances=null;
            if(only==null && !slot.renderer.isPartOfStaticBatch && !slot.renderer.HasPropertyBlock()){
                var m=slot.renderer.localToWorldMatrix;m.SetColumn(3,new Vector4(0,0,0,1));
                var key=new Template{mesh=slot.renderer.GetComponent<MeshFilter>().sharedMesh,material=slot.material,index=slot.index,axes=m,bounds=slot.bounds.size};
                var pose=key;pose.axes=slot.renderer.localToWorldMatrix;MapLightScene.Slot prior;
                if(samePose.TryGetValue(pose,out prior) && prior.bounds.center.Equals(slot.bounds.center)){
                    List<MapLightScene.Slot> copiesAtPoint;if(!coincident.TryGetValue(prior.source,out copiesAtPoint)){
                        copiesAtPoint=new List<MapLightScene.Slot>();coincident.Add(prior.source,copiesAtPoint);
                    }
                    copiesAtPoint.Add(slot);continue;
                }
                samePose[pose]=slot;
                if(templates.TryGetValue(key,out instances)){instances.Add(slot);continue;}
                instances=new List<MapLightScene.Slot>();templates.Add(key,instances);
            }
            foreach(var dir in axes){
                var b=slot.bounds;var right=Vector3.Cross(Mathf.Abs(dir.y)>.5f?Vector3.forward:Vector3.up,dir);var up=Vector3.Cross(dir,right);
                float w=Mathf.Max(.02f,2*Half(b,right)+.002f),h=Mathf.Max(.02f,2*Half(b,up)+.002f),d=Half(b,dir)+.1f;
                int nx=Mathf.CeilToInt(w/6),ny=Mathf.CeilToInt(h/6);
                for(int y=0;y<ny;y++)for(int x=0;x<nx;x++)
                    views.Add(new View{source=slot,instances=instances,dir=dir,right=right,up=up,extent=new Vector3(w/(2*nx),h/(2*ny),2*d),
                        eye=b.center-dir*d+right*(w*((x+.5f)/nx-.5f))+up*(h*((y+.5f)/ny-.5f))});
            }
        }
        return views;
    }
    List<View> Floors(){
        var columns=new Dictionary<Vector2Int,View>();
        foreach(var s in scene.slots)if(s.floor){
            var lo=s.bounds.min;var hi=s.bounds.max;
            for(int z=Mathf.FloorToInt(lo.z/FloorWidth);z<=Mathf.FloorToInt(hi.z/FloorWidth);z++)
                for(int x=Mathf.FloorToInt(lo.x/FloorWidth);x<=Mathf.FloorToInt(hi.x/FloorWidth);x++){
                    var key=new Vector2Int(x,z);View v;
                    if(!columns.TryGetValue(key,out v)){
                        v=new View{floor=new List<MapLightScene.Slot>(),right=Vector3.right,up=Vector3.forward,dir=Vector3.down,
                            eye=new Vector3((x+.5f)*FloorWidth,hi.y+.1f,(z+.5f)*FloorWidth),extent=new Vector3(FloorWidth*.5f,FloorWidth*.5f,.2f+hi.y-lo.y)};
                        columns.Add(key,v);
                    }else{
                        float bottom=Mathf.Min(v.eye.y-v.extent.z,lo.y-.1f);v.eye.y=Mathf.Max(v.eye.y,hi.y+.1f);v.extent.z=v.eye.y-bottom;
                    }
                    v.floor.Add(s);
                }
        }
        var views=new List<View>(columns.Values);
        views.Sort((a,b)=>{int x=a.eye.x.CompareTo(b.eye.x);return x!=0?x:a.eye.z.CompareTo(b.eye.z);});return views;
    }
    void Draw(CommandBuffer cb,MapLightScene.Slot s){
        var r=s.renderer;if(!r || !s.material)return;
        Material m;
        if(!copies.TryGetValue(s.material,out m)){
            m=new Material(shader);m.CopyPropertiesFromMaterial(s.material);copies.Add(s.material,m);
        }
        cb.SetGlobalFloat("_RFBakeCutout",s.cutout?1:0);
        if(r.enabled && r.gameObject.activeInHierarchy){cb.DrawRenderer(r,m,s.index,0);return;}
        var f=r.GetComponent<MeshFilter>();if(!f || !f.sharedMesh || r.isPartOfStaticBatch || s.index>=f.sharedMesh.subMeshCount)return;
        r.GetPropertyBlock(block,s.index);if(block.isEmpty)r.GetPropertyBlock(block);
        cb.DrawMesh(f.sharedMesh,r.localToWorldMatrix,m,s.index,0,block);
    }
    static Vector3 Normal(float packed){
        int v=Mathf.RoundToInt(packed)-1;
        float x=(v%256)/127.5f-1,y=(v/256)/127.5f-1,z=1-Mathf.Abs(x)-Mathf.Abs(y);
        if(z<0){float old=x;x=(1-Mathf.Abs(y))*Mathf.Sign(old);y=(1-Mathf.Abs(old))*Mathf.Sign(y);}
        return new Vector3(x,y,z).normalized;
    }
    AsyncGPUReadbackRequest Read(RenderTexture t,Color[] output){
        pending++;
        return AsyncGPUReadback.Request(t,0,delegate(AsyncGPUReadbackRequest request){
            try{if(!disposed){if(request.hasError)error=true;else request.GetData<Color>().CopyTo(output);}}
            finally{pending--;}
        });
    }
    AsyncGPUReadbackRequest readColor,readGeo;
    int first,count,layer;
    void Begin(int at,int size,List<View> views,bool floor){
        first=at;count=Math.Min(Batch,size-at);layer=0;for(int i=0;i<count;i++)active[i]=true;
        Submit(views,floor);
    }
    void Submit(List<View> views,bool floor){
            int target=layer%2;var cb=new CommandBuffer{name="RF map light cache"};
            try{
                cb.SetRenderTarget(new RenderTargetIdentifier[]{color,geo[target]},color);
                cb.SetViewport(new Rect(0,0,Size,Size));
                cb.ClearRenderTarget(true,true,Color.clear);
                cb.SetGlobalTexture("_RFPeelGeometry",geo[1-target]);
                cb.SetGlobalFloat("_RFBakePeel",layer==0?0:1);cb.SetGlobalFloat("_RFBakeFloor",floor?1:0);
                for(int i=0;i<count;i++)if(active[i]){
                    var v=views[first+i];cb.SetViewport(new Rect((i%Across)*Pixels,(i/Across)*Pixels,Pixels,Pixels));
                    cb.SetGlobalFloat("_RFBakePage",i+1);cb.SetGlobalVector("_RFBakeEye",v.eye);
                    cb.SetGlobalVector("_RFBakeDir",v.dir);cb.SetGlobalVector("_RFBakeRight",v.right);
                    cb.SetGlobalVector("_RFBakeUp",v.up);cb.SetGlobalVector("_RFBakeExtent",v.extent);
                    if(floor){foreach(var s in v.floor)Draw(cb,s);}else Draw(cb,v.source);
                }
                Graphics.ExecuteCommandBuffer(cb);
            }finally{cb.Release();}
        readColor=Read(color,colors);readGeo=Read(geo[target],points);
    }
    bool Consume(List<View> views,Action<MapLightScene.Slot,Vector3,Vector3,Color,float> visit){
        Array.Clear(active,0,count);bool more=false;
        for(int k=0;k<points.Length;k++){
            var p=points[k];if(p.a==0)continue;
            int i=Mathf.RoundToInt(colors[k].a)-1;if(i<0 || i>=count)throw new InvalidOperationException("Invalid map chart index");
            var v=views[first+i];active[i]=true;more=true;var normal=Normal(p.a);
            float area=4*v.extent.x*v.extent.y/(Pixels*Pixels*Mathf.Max(.15f,Mathf.Abs(Vector3.Dot(normal,v.dir))));
            var rgb=colors[k];rgb.a=1;var pos=new Vector3(p.r,p.g,p.b);visit(v.source,pos,normal,rgb,area);
            if(v.instances!=null)foreach(var instance in v.instances)visit(instance,pos+(instance.bounds.center-v.source.bounds.center),normal,rgb,area);
        }
        layer++;return more;
    }
    internal IEnumerator Capture(bool floor,Action<MapLightScene.Slot,Vector3,Vector3,Color,float> visit,MapLightScene.Slot changed=null){
        Material copy;if(changed!=null && copies.TryGetValue(changed.material,out copy))copy.CopyPropertiesFromMaterial(changed.material);
        var views=floor?Floors():Emitters(changed);Charts=views.Count;ConsumeTicks=0;if(views.Count==0)yield break;
        int lanes=Math.Min(changed==null?6:1,(views.Count+Batch-1)/Batch);
        var stream=new MapSurfaceBake[lanes];stream[0]=this;
        try{
            for(int i=0;i<lanes;i++){
                if(i>0)stream[i]=new MapSurfaceBake(scene,shader);stream[i].Begin(i*Batch,views.Count,views,floor);
            }
            float deadline=Time.realtimeSinceStartup+.045f;
            for(int at=0;at<views.Count;at+=Batch){
                var lane=stream[(at/Batch)%lanes];Progress=(floor?"surfaces ":"emitters ")+Math.Min(at+Batch,views.Count)+"/"+views.Count;
                for(;;){
                    if(lane.pending>0){lane.readColor.WaitForCompletion();lane.readGeo.WaitForCompletion();}
                    if(lane.pending>0 || lane.error)throw new InvalidOperationException("GPU surface readback did not complete");
                    long t=System.Diagnostics.Stopwatch.GetTimestamp();bool more=lane.Consume(views,visit);ConsumeTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-t;
                    if(more)lane.Submit(views,floor);
                    else if(at+lanes*Batch<views.Count)lane.Begin(at+lanes*Batch,views.Count,views,floor);
                    if(changed==null && Time.realtimeSinceStartup>=deadline){yield return null;deadline=Time.realtimeSinceStartup+.045f;}
                    if(!more)break;
                }
            }
        }finally{for(int i=1;i<lanes;i++)if(stream[i]!=null)stream[i].Dispose();}
    }
    public void Dispose(){
        disposed=true;Object.Destroy(color);foreach(var t in geo)Object.Destroy(t);
        foreach(var m in copies.Values)Object.Destroy(m);
    }
}
