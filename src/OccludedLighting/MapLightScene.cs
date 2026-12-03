using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

internal sealed class MapLightScene : IDisposable {
    internal sealed class Slot {
        internal Renderer renderer;
        internal Material material;
        internal int index,source=-1,revision;
        internal Bounds bounds;
        internal bool floor,cutout;
        internal Color tint;
        internal Matrix4x4 toWorld,normalToWorld;
        internal bool checkedZero,explicitZero,hasFootprint;
        internal Texture mask;
        internal uint maskRevision;
        internal Vector4 uv;
        internal FixtureFace face;
        internal Transform nativeOwner;
    }
    internal readonly List<Slot> slots=new List<Slot>(),sources=new List<Slot>();
    internal readonly List<Slot> changedMasks=new List<Slot>(),changedSources=new List<Slot>();
    internal readonly List<Light> native=new List<Light>();
    internal readonly List<Light> emittingFixtures=new List<Light>();
    internal readonly Vector3 towardSun;
    internal readonly byte[] key,windowKey;
    internal readonly string path,windowPath;
    internal int broadSlots;
    sealed class Part {internal string name;internal int start,end;internal Transform decoration;internal readonly List<Slot> lit=new List<Slot>();}
    sealed class Names {
        readonly Dictionary<Transform,int> index=new Dictionary<Transform,int>();
        readonly Dictionary<Transform,string> names=new Dictionary<Transform,string>();
        static void Mark(Transform node,Dictionary<Transform,int> ids,Dictionary<string,int> counts){
            string n=node.name;int i;counts.TryGetValue(n,out i);ids[node]=i;counts[n]=i+1;
        }
        internal Names(Scene scene){
            var counts=new Dictionary<string,int>();var roots=scene.GetRootGameObjects();Array.Sort(roots,(a,b)=>a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex()));
            foreach(var r in roots)Mark(r.transform,index,counts);
        }
        internal string PathOf(Transform t){
            string found;if(names.TryGetValue(t,out found))return found;
            var p=t.parent;string prefix=p?PathOf(p):"";int id;
            if(!index.TryGetValue(t,out id)){var counts=new Dictionary<string,int>();for(int j=0;j<p.childCount;j++)Mark(p.GetChild(j),index,counts);id=index[t];}
            string n=t.name;found=prefix+"/"+n.Length+"#"+n+"["+id+"]";names.Add(t,found);return found;
        }
    }
    readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
    readonly List<Material> assigned=new List<Material>();
    readonly Dictionary<Renderer,List<Slot>> watched=new Dictionary<Renderer,List<Slot>>();
    internal readonly List<Slot> tracked=new List<Slot>();
    internal static MapLightScene Current;
    readonly Shader sampleShader;
    readonly FixtureFilter fixtures;
    readonly Dictionary<Transform,List<Light>> nativeFixtures=new Dictionary<Transform,List<Light>>();
    readonly List<Light> activatedObjects=new List<Light>(),activatedComponents=new List<Light>();
    List<MapLamp> initialSamples;
    internal Transform ModelOf(Renderer renderer){return fixtures.ModelOf(renderer.transform);}
    Material probe;
    RenderTexture probeTarget;
    Texture2D probePixel;
    static readonly int emission=Shader.PropertyToID("_EmissionColor");
    static string Hierarchy(Transform t,Dictionary<Transform,string> paths){
        string path;if(paths.TryGetValue(t,out path))return path;
        path=(t.parent?Hierarchy(t.parent,paths):t.gameObject.scene.path)+"/"+t.name+"["+t.GetSiblingIndex()+"]";
        paths.Add(t,path);return path;
    }
    static void WriteColor(BinaryWriter w,Color c){w.Write(c.r);w.Write(c.g);w.Write(c.b);w.Write(c.a);}
    static void WriteTexture(BinaryWriter w,Texture t){w.Write(t?t.name:"");w.Write(t?t.width:0);w.Write(t?t.height:0);}
    static void Matrix(BinaryWriter w,Matrix4x4 m){for(int i=0;i<16;i++)w.Write(m[i]);}
    static void AddDecorations<T>(Scene scene,Dictionary<Renderer,Transform> result) where T:Behaviour {
        foreach(var spinner in Object.FindObjectsOfType<T>(true)){
            if(spinner.gameObject.scene!=scene || spinner.GetComponentInChildren<Collider>(true))continue;
            foreach(var r in spinner.GetComponentsInChildren<MeshRenderer>(true))result[r]=spinner.transform;
        }
    }
    internal MapLightScene(RoomMeshes meshes,Light sun,Shader shader){
        towardSun=-sun.transform.forward;
        sampleShader=shader;bool disk=true;var paths=new Dictionary<Transform,string>();
        var scene=SceneManager.GetActiveScene();var names=new Names(scene);var parts=new List<Part>();var offsets=new List<int>();
        var world=meshes.World.FindAll(r=>r && r.gameObject.scene==scene && !r.GetComponentInParent<Weapon>() &&
            !r.GetComponentInParent<Projectile>() && !r.GetComponentInParent<Camera>());
        foreach(var r in world)Hierarchy(r.transform,paths);
        world.Sort((a,b)=>String.CompareOrdinal(paths[a.transform],paths[b.transform]));
        var localOwners=new List<Light>();
        foreach(var l in Object.FindObjectsOfType<Light>(true))
            if(l.gameObject.scene==scene && (l.type==LightType.Point || l.type==LightType.Spot) &&
                !l.GetComponentInParent<Actor>() && !l.GetComponentInParent<Vehicle>() && !l.GetComponentInParent<Weapon>() &&
                !l.GetComponentInParent<Projectile>() && !l.GetComponentInParent<Camera>()){
                localOwners.Add(l);
                if(l.transform.parent!=sun.transform.parent && Relight.IsLocal(l)){Hierarchy(l.transform,paths);native.Add(l);}
            }
        native.Sort((a,b)=>String.CompareOrdinal(paths[a.transform],paths[b.transform]));
        bool strict=OccludedLightingPlugin.Instance.StrictFixtures;
        fixtures=new FixtureFilter(localOwners,strict);
        foreach(var l in native){
            var owner=fixtures.ModelOf(l.transform);List<Light> group;
            if(!nativeFixtures.TryGetValue(owner,out group)){group=new List<Light>();nativeFixtures.Add(owner,group);}
            group.Add(l);
        }
        foreach(var l in localOwners)if(l.isActiveAndEnabled && !Relight.IsLocal(l))nativeFixtures.Remove(fixtures.ModelOf(l.transform));
        var candidates=new List<Slot>();
        var decorations=new Dictionary<Renderer,Transform>();AddDecorations<Rotate>(scene,decorations);AddDecorations<Spin>(scene,decorations);
        bool changedFloorInputs=false;
        using(var buffer=new MemoryStream())using(var w=new BinaryWriter(buffer))using(var sha=SHA256.Create()){
            // Version the light solution independently of changes to camera submission.
            w.Write(MapLightCache.Version);w.Write("0.6.0");w.Write(Application.buildGUID??"");w.Write(Application.version??"");w.Write(scene.path);w.Write(scene.name);
            var entry=GameManager.instance.lastMapEntry;
            string file=entry==null?"":entry.sceneName??"";
            var parameters=GameManager.GameParameters();
            w.Write(file);w.Write(entry!=null && entry.nightVersion);w.Write(parameters!=null && parameters.nightMode);
            if(File.Exists(file))try{using(var stream=File.OpenRead(file))w.Write(sha.ComputeHash(stream));}
                catch(IOException){disk=false;}catch(UnauthorizedAccessException){disk=false;}
            w.Write((int)QualitySettings.activeColorSpace);MapLightCache.Vector(w,sun.transform.forward);WriteColor(w,sun.color);w.Write(sun.intensity);
            int prefixLength=(int)buffer.Position;
            foreach(var r in world){
                if(r.shadowCastingMode==UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)continue;
                var meshFilter=r.GetComponent<MeshFilter>();if(!meshFilter || !meshFilter.sharedMesh)continue;
                bool live=r.enabled && r.gameObject.activeInHierarchy;
                w.Write(paths[r.transform]);var part=new Part{name="R"+names.PathOf(r.transform),start=(int)buffer.Position};parts.Add(part);w.Write(live);Matrix(w,r.localToWorldMatrix);
                decorations.TryGetValue(r,out part.decoration);
                var mesh=meshFilter.sharedMesh;w.Write(mesh.name);w.Write(mesh.vertexCount);w.Write(mesh.subMeshCount);
                MapLightCache.Vector(w,r.bounds.center);MapLightCache.Vector(w,r.bounds.size);
                r.GetSharedMaterials(assigned);
                for(int i=0;i<assigned.Count;i++){
                    var m=assigned[i];if(!m || !m.shader || !m.shader.isSupported)continue;
                    bool lit=m.HasProperty(emission) && (m.IsKeywordEnabled("_EMISSION") || (m.HasProperty("_EmissionMap") && m.GetTexture("_EmissionMap")));
                    bool floor=live && m.renderQueue<=2500 && (m.HasProperty("_MainTex") || m.HasProperty("_Color"));
                    var face=m.HasProperty(emission)?fixtures.Identify(r,mesh,m):FixtureFace.None;
                    Transform nativeOwner=null;
                    if(face==FixtureFace.None && lit && live){
                        var owner=fixtures.ModelOf(r.transform);
                        if(nativeFixtures.ContainsKey(owner)){
                            face=fixtures.Identify(r,mesh,m,true);
                            if(face!=FixtureFace.None)nativeOwner=owner;
                        }
                    }
                    if(!lit && !floor && face==FixtureFace.None)continue;
                    var bounds=r.bounds;
                    if(!live && !r.isPartOfStaticBatch){
                        var local=mesh.bounds;var transform=r.transform.localToWorldMatrix;
                        bounds=new Bounds(transform.MultiplyPoint3x4(local.center),Vector3.zero);
                        for(int k=0;k<8;k++)bounds.Encapsulate(transform.MultiplyPoint3x4(local.center+Vector3.Scale(local.extents,
                            new Vector3((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1))));
                    }
                    var slot=new Slot{renderer=r,material=m,index=i,bounds=bounds,floor=floor && !part.decoration,cutout=m.IsKeywordEnabled("_ALPHATEST_ON"),face=face,nativeOwner=nativeOwner};
                    if(floor && part.decoration)changedFloorInputs=true;
                    if(lit || face!=FixtureFace.None)ReadSource(slot,m);
                    if(FixtureFilter.Allows(face,slot.mask) || (face==FixtureFace.Masked && lit)){
                        candidates.Add(slot);part.lit.Add(slot);
                    }
                    if(slot.floor)slots.Add(slot);
                    // Keep the 0.6.4 geometry/lighting fingerprint for verified window import.
                    if(!lit && !floor)continue;
                    w.Write(i);w.Write(m.shader.name);if(lit)offsets.Add((int)buffer.Position);w.Write(lit?broadSlots++:-1);w.Write(slot.cutout);
                    WriteColor(w,m.HasProperty("_Color")?m.color:Color.white);if(slot.cutout && m.HasProperty("_Cutoff"))w.Write(m.GetFloat("_Cutoff"));
                    if(m.HasProperty("_MainTex")){WriteTexture(w,m.mainTexture);w.Write(m.mainTextureScale.x);w.Write(m.mainTextureScale.y);w.Write(m.mainTextureOffset.x);w.Write(m.mainTextureOffset.y);}
                    if(lit){
                        WriteColor(w,slot.tint);WriteTexture(w,m.HasProperty("_EmissionMap")?m.GetTexture("_EmissionMap"):null);
                    }
                    w.Write(r.HasPropertyBlock());
                    if(r.HasPropertyBlock()){
                        ReadBlock(slot);WriteTexture(w,block.GetTexture("_EmissionMap"));WriteTexture(w,block.GetTexture("_MainTex"));
                        WriteColor(w,block.GetColor("_Color"));WriteColor(w,block.GetVector("_MainTex_ST"));w.Write(block.GetFloat("_Cutoff"));
                    }
                }
                part.end=(int)buffer.Position;
            }
            foreach(var l in native){
                w.Write(paths[l.transform]);var part=new Part{name="L"+names.PathOf(l.transform),start=(int)buffer.Position};parts.Add(part);w.Write(l.isActiveAndEnabled);w.Write((int)l.type);Matrix(w,l.transform.localToWorldMatrix);
                WriteColor(w,l.color);w.Write(l.intensity);w.Write(l.range);w.Write(l.spotAngle);w.Write(l.cullingMask);part.end=(int)buffer.Position;
            }
            foreach(var terrain in Terrain.activeTerrains)if(terrain.terrainData){
                var part=new Part{name="T"+names.PathOf(terrain.transform),start=(int)buffer.Position};parts.Add(part);
                w.Write(terrain.terrainData.name);MapLightCache.Vector(w,terrain.transform.position);MapLightCache.Vector(w,terrain.terrainData.size);part.end=(int)buffer.Position;
            }
            w.Flush();
            // Runtime pool roots can be created in different orders. IDs on disk follow
            // like-named siblings; pose, mesh, materials and light state remain in the digest.
            foreach(int offset in offsets){buffer.Position=offset;w.Write(0);}
            parts.Sort((a,b)=>String.CompareOrdinal(a.name,b.name));fixtures.SelectLods(candidates);
            using(var stable=new MemoryStream())using(var dst=new BinaryWriter(stable)){
                var raw=buffer.GetBuffer();dst.Write("RFOpt canonical lights 1");dst.Write(raw,0,prefixLength);
                foreach(var part in parts){
                    dst.Write(part.name);dst.Write(part.end-part.start);dst.Write(raw,part.start,part.end-part.start);
                    foreach(var slot in part.lit)if(slot.face!=FixtureFace.None){
                        slot.source=sources.Count;sources.Add(slot);
                        if(slot.nativeOwner)continue;
                        List<Slot> list;if(!watched.TryGetValue(slot.renderer,out list)){list=new List<Slot>();watched.Add(slot.renderer,list);}list.Add(slot);
                    }
                }
                dst.Flush();stable.Position=0;windowKey=sha.ComputeHash(stable);
                byte[] geometryKey=windowKey;
                if(decorations.Count>0){
                    stable.SetLength(0);stable.Position=0;dst.Write(raw,0,prefixLength);
                    foreach(var part in parts){
                        dst.Write(part.name);
                        // Spin/Rotate changes the visual mesh phase every launch. Its stationary
                        // parent collider still determines window occlusion and remains in the key.
                        if(part.decoration && part.lit.Count==0){
                            dst.Write(-1);var t=part.decoration;
                            Matrix(dst,t.parent?t.parent.localToWorldMatrix:Matrix4x4.identity);
                            MapLightCache.Vector(dst,t.localPosition);MapLightCache.Vector(dst,t.localScale);
                        }else{dst.Write(part.end-part.start);dst.Write(raw,part.start,part.end-part.start);}
                    }
                    dst.Flush();stable.Position=0;geometryKey=sha.ComputeHash(stable);
                }
                stable.SetLength(0);stable.Position=0;dst.Write(strict?"RFOpt fixture direct 4":"RFOpt all emissive direct 1");dst.Write(geometryKey);
                foreach(var slot in sources){
                    dst.Write(names.PathOf(slot.renderer.transform));dst.Write(slot.index);dst.Write((int)slot.face);
                    dst.Write(slot.material.name);WriteTexture(dst,slot.mask);WriteColor(dst,slot.uv);dst.Write(slot.nativeOwner?names.PathOf(slot.nativeOwner):"");
                }
                dst.Flush();stable.Position=0;key=sha.ComputeHash(stable);
            }
        }
        string folder=Path.Combine(BepInEx.Paths.CachePath,"RFOpt.OccludedLighting");
        path=disk?Path.Combine(folder,"fixtures-"+MapLightCache.Hex(key)+".bin"):null;
        windowPath=disk && !changedFloorInputs?Path.Combine(folder,"direct-"+MapLightCache.Hex(windowKey)+".bin"):null;
        Current=this;
    }
    internal void ResolveFaces(List<MapLamp> data){
        initialSamples=data;
        var confirmed=new HashSet<int>();foreach(var record in data)confirmed.Add(record.binding);
        tracked.Clear();
        foreach(var s in sources){
            s.hasFootprint=confirmed.Contains(s.source);
            if(s.nativeOwner)continue;
            if(s.face!=FixtureFace.VehiclePair || s.hasFootprint)tracked.Add(s);
            else watched[s.renderer].Remove(s);
        }
    }
    internal int InitializeNativeFixtures(){
        if(initialSamples==null)return 0;
        var samples=initialSamples;initialSamples=null;
        var emitting=new HashSet<Transform>();var checkedSlots=new HashSet<int>();
        sharedEmission.Clear();
        foreach(var patch in samples){
            var s=sources[patch.binding];
            if(!s.nativeOwner || !s.renderer || emitting.Contains(s.nativeOwner))continue;
            if(checkedSlots.Add(s.source)){
                s.renderer.GetSharedMaterials(assigned);
                var mask=s.mask;var uv=s.uv;var revision=s.maskRevision;
                s.checkedZero=false;
                ReadSource(s,s.index<assigned.Count?assigned[s.index]:null);
                if(s.index>=assigned.Count || assigned[s.index]!=s.material || s.mask!=mask || s.maskRevision!=revision || s.uv!=uv)s.tint=Color.clear;
            }
            if(RoomSamples.Energy(patch.flux*s.tint)>=.008f)emitting.Add(s.nativeOwner);
        }
        int count=0;
        foreach(var owner in emitting){
            if(!owner.gameObject.activeInHierarchy)continue;
            var group=nativeFixtures[owner];
            emittingFixtures.AddRange(group);
            if(group.Exists(l=>l && l.isActiveAndEnabled))continue;
            foreach(var l in group){
                if(!l || l.intensity<=0 || l.range<=0 || l.color.maxColorComponent<=0)continue;
                if(l.gameObject.activeInHierarchy){if(l.enabled)continue;activatedComponents.Add(l);l.enabled=true;}
                else{
                    // Never wake an inactive assembly, gameplay script or sibling component.
                    var t=l.transform;
                    if(!l.enabled || l.gameObject.activeSelf || !t.parent || !t.parent.gameObject.activeInHierarchy ||
                        t.childCount!=0 || l.GetComponents<Component>().Length!=2)continue;
                    activatedObjects.Add(l);l.gameObject.SetActive(true);
                }
                count++;break;
            }
        }
        return count;
    }
    internal static void BlockChanged(Renderer __instance){
        List<Slot> slots;
        if(Current!=null && Current.watched.TryGetValue(__instance,out slots))foreach(var s in slots)s.checkedZero=false;
    }
    bool ExplicitZero(){
        // Unity 2020's GetVector returns zero for both a missing property and an
        // explicit black override. Let the renderer resolve this once per changed block.
        if(!probe){
            probe=new Material(sampleShader);probe.SetColor(emission,Color.white);
            probeTarget=new RenderTexture(1,1,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);probeTarget.Create();
            probePixel=new Texture2D(1,1,TextureFormat.RGBA32,false,true);
        }
        var old=RenderTexture.active;var cmd=new UnityEngine.Rendering.CommandBuffer();
        try{
            cmd.SetRenderTarget(probeTarget);cmd.SetViewport(new Rect(0,0,1,1));
            cmd.DrawProcedural(Matrix4x4.identity,probe,1,MeshTopology.Triangles,3,1,block);
            Graphics.ExecuteCommandBuffer(cmd);RenderTexture.active=probeTarget;
            probePixel.ReadPixels(new Rect(0,0,1,1),0,0,false);return probePixel.GetPixel(0,0).r<.5f;
        }finally{RenderTexture.active=old;cmd.Release();}
    }
    void ReadBlock(Slot slot){
        slot.renderer.GetPropertyBlock(block,slot.index);
        if(block.isEmpty)slot.renderer.GetPropertyBlock(block);
    }
    struct Emission {internal Texture mask;internal Color tint;internal Vector4 uv;internal bool emits;}
    readonly Dictionary<Material,Emission> sharedEmission=new Dictionary<Material,Emission>();
    Emission Shared(Material m){
        Emission v;if(m && sharedEmission.TryGetValue(m,out v))return v;
        v=new Emission{uv=new Vector4(1,1,0,0)};if(!m)return v;
        if(m.HasProperty("_EmissionMap"))v.mask=m.GetTexture("_EmissionMap");
        if(m.HasProperty("_MainTex")){var sc=m.mainTextureScale;var off=m.mainTextureOffset;v.uv=new Vector4(sc.x,sc.y,off.x,off.y);}
        v.emits=m.HasProperty(emission) && m.IsKeywordEnabled("_EMISSION");if(v.emits)v.tint=m.GetColor(emission);
        sharedEmission.Add(m,v);return v;
    }
    void ReadSource(Slot s,Material m){
        var r=s.renderer;
        s.toWorld=r.localToWorldMatrix;s.normalToWorld=r.worldToLocalMatrix.transpose;
        var shared=Shared(m);s.mask=shared.mask;
        bool overrides=r.HasPropertyBlock();
        s.uv=shared.uv;
        if(overrides){ReadBlock(s);var tex=block.GetTexture("_EmissionMap");if(tex)s.mask=tex;var uv=block.GetVector("_MainTex_ST");if(uv!=Vector4.zero)s.uv=uv;}
        s.maskRevision=s.mask?s.mask.updateCount:0;
        Color c=Color.clear;
        if(r.enabled && r.gameObject.activeInHierarchy && shared.emits){
            c=shared.tint;
            if(overrides){
                var local=block.GetVector(emission);
                if(local!=Vector4.zero)c=new Color(local.x,local.y,local.z,local.w);
                else if(!block.isEmpty && c.maxColorComponent>0){
                    if(!s.checkedZero){s.explicitZero=ExplicitZero();s.checkedZero=true;}
                    if(s.explicitZero)c=Color.clear;
                }
            }
            if(s.mask==Texture2D.blackTexture)c=Color.clear;
            if(QualitySettings.activeColorSpace==ColorSpace.Gamma)c=c.linear;
        }
        s.tint=c;
    }
    internal bool SyncSources(){
        sharedEmission.Clear();changedMasks.Clear();changedSources.Clear();Renderer previous=null;
        foreach(var s in tracked){
            if(!s.renderer){if(s.tint.maxColorComponent>0){s.tint=Color.clear;s.revision++;changedSources.Add(s);}continue;}
            if(previous!=s.renderer){previous=s.renderer;previous.GetSharedMaterials(assigned);}
            Color old=s.tint;var pose=s.toWorld;var mask=s.mask;uint rev=s.maskRevision;var uv=s.uv;
            var m=s.index<assigned.Count?assigned[s.index]:null;ReadSource(s,m);
            bool materialChanged=s.material!=m;
            if(materialChanged){s.material=m;s.face=m?fixtures.Identify(s.renderer,s.renderer.GetComponent<MeshFilter>().sharedMesh,m):FixtureFace.None;}
            if(!FixtureFilter.Allows(s.face,s.mask))s.tint=Color.clear;
            bool maskChanged=m && (materialChanged || mask!=s.mask || rev!=s.maskRevision || !uv.Equals(s.uv));
            if(maskChanged || (m && !s.hasFootprint && old.maxColorComponent<=0 && s.tint.maxColorComponent>0)){
                s.cutout=m.IsKeywordEnabled("_ALPHATEST_ON");
                if(s.renderer.enabled && s.renderer.gameObject.activeInHierarchy)s.bounds=s.renderer.bounds;
                changedMasks.Add(s);
            }
            if(maskChanged || !s.tint.Equals(old) || (s.tint.maxColorComponent>0 && !s.toWorld.Equals(pose))){s.revision++;changedSources.Add(s);}
        }
        return changedSources.Count!=0;
    }
    public void Dispose(){
        foreach(var l in activatedObjects)if(l && l.isActiveAndEnabled)l.gameObject.SetActive(false);
        foreach(var l in activatedComponents)if(l && l.isActiveAndEnabled)l.enabled=false;
        if(Current==this)Current=null;
        if(probe)Object.Destroy(probe);if(probePixel)Object.Destroy(probePixel);if(probeTarget)Object.Destroy(probeTarget);
    }
}
