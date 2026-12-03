using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

internal enum FixtureLightShape { Point=360, SpotMax=179, Spot135=135 }

internal sealed class RoomLighting : IDisposable
{
    readonly RoomSamples samples;
    readonly List<Light> direct=new List<Light>();
    readonly List<RoomSamples.Patch> sources=new List<RoomSamples.Patch>();
    struct Emitter { public RoomSamples.Patch patch; public Color flux; public float area; }
    readonly List<Emitter> emitters=new List<Emitter>();
    readonly Dictionary<Transform,int> modelLimits=new Dictionary<Transform,int>();
    readonly Light sun;
    readonly OccludedDaylight daylight;
    readonly Func<string,LightType,Color,float,Light> make;
    readonly List<Light> authored=new List<Light>();
    readonly HashSet<RoomSamples.Patch> grouped=new HashSet<RoomSamples.Patch>();
    readonly Action<Vector3,float> moveWindow;
    FrozenLighting frozen;
    internal readonly bool CullByView=OccludedLightingPlugin.Instance.CullFixturesByView;
    readonly FixtureLightShape shape=OccludedLightingPlugin.Instance.FixtureShape;
    int boundRevision=-1,unculledCount;
    internal List<Light> NativeFixtures{get;private set;}
    readonly LightIndex directIndex=new LightIndex();
    internal readonly WallVisibility walls;
    internal bool Preparing{get{return frozen!=null && !frozen.Ready;}}
    internal bool FrozenReady{get{return frozen!=null && frozen.Ready;}}
    internal string Progress{get{return frozen==null?"":frozen.Progress;}}
    internal IEnumerator Prepare(MapLightScene scene,Shader shader,Action<List<Vector3>,List<MapWindow>,BakeRays> windowsAt,Action<string> log){
        frozen=new FrozenLighting(scene,shader,daylight,windowsAt,log);
        NativeFixtures=scene.emittingFixtures;
        return frozen.Prepare();
    }
    internal List<MapWindow> NearbyWindows(Vector3 eye){return frozen.NearbyWindows(eye);}
    internal List<MapWindow> WindowRecords{get{return frozen.WindowRecords;}}
    internal void PrimeMap(){
        frozen.Select(Vector3.zero,0,100);
        if(CullByView)UpdateIndex();
        else BindCamera(null,null,false);
    }
    internal Action<string> Trace;
    bool shadows=true;
    int mode,response=75;
    float sampledRange;
    internal int EligibleLights{get{return frozen!=null?frozen.EligibleDirect:emitters.Count;}}
    internal float SampleRange{get{return sampledRange;}}
    internal int Response{get{return response;}}
    public int Revision {get;private set;}
    public bool LastScanFailed {get;private set;}
    public bool Spatial=true;
    internal List<Light> MaterialSources{get{return direct;}}
    public int MaterialLights {get{return frozen!=null?frozen.DirectCount:sources.Count;}}
    public int EnabledCount {get{return (mode>=4?MaterialLights:0);}}
    public bool IsEmitter(Renderer r){return frozen!=null?frozen.IsEmitter(r):sources.Exists(s=>s.renderer==r);}
    public bool Owns(Light l){return direct.Contains(l);}
    public void Include(Renderer r){samples.Include(r);}
    public void DirectShadows(bool on){shadows=on;foreach(var l in direct)l.shadows=on?LightShadows.Soft:LightShadows.None;}
    public int Refresh(){return Revision+1;}
    public void SetResponse(int percent){
        percent=Mathf.Clamp(percent,50,100);
        response=percent;
    }

    public RoomLighting(Shader shader,RoomMeshes renderers,Light main,OccludedDaylight sky,Action<Vector3,float> updateWindow,
                        Func<string,LightType,Color,float,Light> make,Action<string> trace){
        Trace=trace;sun=main;daylight=sky;walls=new WallVisibility(renderers);moveWindow=updateWindow;this.make=make;samples=new RoomSamples(shader,renderers);
    }
    Light Pooled(int i){
        if(i<direct.Count)return direct[i];
        var l=make("Material emission "+i,shape==FixtureLightShape.Point?LightType.Point:LightType.Spot,Color.white,0);
        Prepare(l,256);if(l.type==LightType.Spot)l.spotAngle=(float)shape;l.shadowStrength=1;
        if(!shadows)l.shadows=LightShadows.None;
        direct.Add(l);return l;
    }
    static void Prepare(Light l,int size){
        l.shadowCustomResolution=size;l.shadowNearPlane=.055f;l.shadowBias=.025f;l.shadowNormalBias=.12f;
    }
    internal static bool Blocked(Vector3 a,Vector3 b){
        return Physics.Linecast(a,b,1,QueryTriggerInteraction.Ignore) || Physics.Linecast(b,a,1,QueryTriggerInteraction.Ignore);
    }
    public void Set(int stage){
        if(stage!=mode)boundRevision=-1;
        mode=stage;
        if(frozen!=null){
            if(stage<4){foreach(var l in direct)if(l && l.enabled)l.enabled=false;foreach(var r in directLights.active)r.enabled=false;}
            return;
        }
        for(int i=0;i<direct.Count;i++){bool on=stage>=4 && i<MaterialLights;if(direct[i].enabled!=on)direct[i].enabled=on;}
    }
    // Bind only finite light volumes that can reach this camera. Lamps outside the
    // screen can still illuminate receivers in the screen, including moving actors.
    sealed class Record {internal Light light;internal int seen,revision=-1;internal bool enabled;}
    sealed class CameraLights {
        internal readonly Dictionary<int,Record> records=new Dictionary<int,Record>();
        internal List<Record> active=new List<Record>(),next=new List<Record>();internal int stamp;
    }
    readonly CameraLights directLights=new CameraLights();
    bool wasReference;
    int ApplyFrozen(List<FrozenLighting.Choice> chosen,int count,UnityEngine.Plane[] planes,List<int> selected){
        int used=0;var state=directLights;state.stamp++;state.next.Clear();
        float angle=(float)shape*.5f*Mathf.Deg2Rad,co=Mathf.Cos(angle),si=Mathf.Sin(angle);
        int moving=response==100 && mode>=4 && selected!=null?chosen.Count-frozen.FixedDirect:0;
        for(int i=0;i<count+moving;i++){
            int id=i>=count?frozen.FixedDirect+i-count:selected==null?i:selected[i];
            var v=chosen[id];if(v.replaced)continue;var at=v.p+v.n*.14f;
            float reach=5+3*Mathf.Sqrt(v.area+RoomSamples.Energy(v.flux));
            bool visible=true;
            if(planes!=null && (selected==null || i>=count))foreach(var p in planes){
                float d=p.GetDistanceToPoint(at);if(d>=0)continue;
                float c=Mathf.Clamp(Vector3.Dot(p.normal,v.n),-1,1);
                float extent=c>=co?1:Mathf.Max(0,c*co+Mathf.Sqrt(1-c*c)*si);
                if(d+reach*extent<-.04f){visible=false;break;}
            }
            if(!visible)continue;
            Light l;used++;
            if(selected!=null || !CullByView){
                Record r;if(!state.records.TryGetValue(v.id,out r)){
                    r=new Record{light=Pooled(state.records.Count)};state.records.Add(v.id,r);
                }
                state.next.Add(r);r.seen=state.stamp;l=r.light;
                if(!r.enabled){l.enabled=true;r.enabled=true;}
                if(r.revision==v.revision)continue;
                r.revision=v.revision;
            }else{l=Pooled(used-1);if(!l.enabled)l.enabled=true;}
            var t=l.transform;
            if(!t.position.Equals(at))t.position=at;
            if(Vector3.Dot(t.forward,v.n)<.999999f)t.forward=v.n;
            var hue=Hue(v.flux);if(!l.color.Equals(hue))l.color=hue;
            float power=Mathf.Min(6,3.4f*Mathf.Sqrt(v.flux.maxColorComponent));
            if(l.intensity!=power)l.intensity=power;if(l.range!=reach)l.range=reach;
        }
        if(selected==null && CullByView){for(int i=used;i<direct.Count;i++)if(direct[i].enabled)direct[i].enabled=false;}
        else{
            foreach(var r in state.active)if(r.seen!=state.stamp && r.enabled){r.light.enabled=false;r.enabled=false;}
            var old=state.active;state.active=state.next;state.next=old;
        }
        return used;
    }
    internal int BindCamera(Camera camera,UnityEngine.Plane[] planes,bool reference,bool checkNative=false){
        if(!CullByView){
            if(mode<4)return 0;
            if(boundRevision!=frozen.DirectRevision){
                unculledCount=ApplyFrozen(frozen.direct,frozen.direct.Count,null,null);
                boundRevision=frozen.DirectRevision;
            }
            return unculledCount;
        }
        if(response<100 && frozen.SelectView(camera.transform.position,Mathf.Max(.1f,camera.farClipPlane*response*.01f),response,false))UpdateIndex();
        if(reference!=wasReference){
            foreach(var l in direct)if(l.enabled)l.enabled=false;
            directLights.records.Clear();directLights.active.Clear();
            wasReference=reference;
        }
        if(mode>=4 && !reference && (frozen.DirectCount!=0 || checkNative))walls.Prepare(camera,planes);
        if(mode<4 || frozen.DirectCount==0){
            if(reference){foreach(var l in direct)if(l.enabled)l.enabled=false;}
            else{foreach(var r in directLights.active)if(r.enabled){r.light.enabled=false;r.enabled=false;}directLights.active.Clear();}
            return 0;
        }
        if(!reference){
            directIndex.Query(camera,planes,walls);
        }
        return ApplyFrozen(frozen.direct,mode<4?0:reference?(response==100?frozen.direct.Count:frozen.DirectCount):directIndex.visible.Count,planes,reference?null:directIndex.visible);
    }
    void UpdateIndex(){
        directIndex.Build(frozen.direct,frozen.FixedDirect,shape);
        Revision++;
    }
    public void Tick(Vector3 eye,float viewDistance){
        if(mode<3)return;
        if(frozen!=null){
            if(!frozen.Ready)return;
            sampledRange=Mathf.Max(.1f,viewDistance*response*.01f);
            bool moved=!frozen.Eye.Equals(eye) || sampledRange!=frozen.Radius;
            if(moved)moveWindow(eye,sampledRange);
            if(frozen.Select(eye,sampledRange,CullByView?response:100) && CullByView)UpdateIndex();
            return;
        }
        if(!Physics.autoSyncTransforms)Physics.SyncTransforms();
        sampledRange=Mathf.Max(.1f,viewDistance*response*.01f);
        moveWindow(eye,sampledRange);
        LastScanFailed=!samples.Sample(eye,sampledRange);
        if(LastScanFailed){if(Trace!=null)Trace("material readback failed");return;}
        authored.Clear();
        var owner=sun.transform.parent;
        foreach(var l in UnityEngine.Object.FindObjectsOfType<Light>(true))
            if(l.transform.parent!=owner && (l.type==LightType.Point || l.type==LightType.Spot))authored.Add(l);
        SelectSources();Set(mode);Revision++;
    }
    static Color Hue(Color flux){
        Color c=flux/Mathf.Max(.0001f,flux.maxColorComponent);
        return QualitySettings.activeColorSpace==ColorSpace.Gamma?c.gamma:c;
    }
    float Rank(RoomSamples.Patch s){
        return s.weight/(1+(s.Position-samples.Eye).sqrMagnitude*.035f);
    }
    void SelectSources(){
        sources.Clear();emitters.Clear();grouped.Clear();
        var fixtures=new FixtureFilter(authored);var candidates=new Dictionary<Transform,List<Emitter>>();
        samples.patches.Sort((a,b)=>Rank(b).CompareTo(Rank(a)));
        foreach(var patch in samples.patches){
            if(!patch.renderer || !patch.renderer.enabled || !patch.material || grouped.Contains(patch) || patch.area<.014f || patch.weight<.008f)continue;
            var owner=fixtures.ModelOf(patch.renderer.transform);if(fixtures.HasAuthor(owner))continue;
            Vector3 p=patch.Position+patch.Normal*.14f;
            Color flux=patch.flux;float area=patch.area;
            // Several visible parts of one finite strip can share a shadow map. Keep its origin on the strongest part.
            if(patch.renderer.bounds.size.sqrMagnitude<169)foreach(var other in samples.patches){
                if(other==patch || grouped.Contains(other) || other.renderer!=patch.renderer || other.material!=patch.material ||
                    Vector3.Dot(patch.Normal,other.Normal)<.8f)continue;
                var delta=other.Position-patch.Position;
                if(delta.sqrMagnitude>22 || Mathf.Abs(Vector3.Dot(delta,patch.Normal))>.38f ||
                    Blocked(p,other.Position+other.Normal*.14f))continue;
                flux+=other.flux;area+=other.area;grouped.Add(other);
            }
            grouped.Add(patch);
            List<Emitter> group;
            if(!candidates.TryGetValue(owner,out group)){group=new List<Emitter>();candidates.Add(owner,group);}
            group.Add(new Emitter{patch=patch,flux=flux,area=area});
        }
        ModelLampShape shapes=null;
        try{
            foreach(var pair in candidates){
                var group=pair.Value;group.Sort((a,b)=>RoomSamples.Energy(b.flux).CompareTo(RoomSamples.Energy(a.flux)));
                var first=group[0];emitters.Add(first);if(group.Count==1)continue;
                int limit;if(!modelLimits.TryGetValue(pair.Key,out limit)){
                    if(shapes==null)shapes=new ModelLampShape(OccludedLightingPlugin.Instance.ShapeGeometry);
                    limit=shapes.Limit(pair.Key,r=>fixtures.ModelOf(r.transform));modelLimits.Add(pair.Key,limit);
                }
                if(limit<2)continue;
                int best=0,selected=-1;
                for(int i=1;i<group.Count;i++){
                    var other=group[i];int face=ModelLampShape.SecondFacePriority(first.patch.Position,first.patch.Normal,first.area,
                        other.patch.Position,other.patch.Normal,other.area);
                    if(face<=best)continue;
                    selected=i;best=face;if(face==2)break;
                }
                if(selected>=0)emitters.Add(group[selected]);
            }
        }finally{if(shapes!=null)shapes.Dispose();}
        int count=(emitters.Count*response+99)/100;
        for(int i=0;i<count;i++){
            var e=emitters[i];var patch=e.patch;var flux=e.flux;
            var l=Pooled(i);sources.Add(patch);
            l.transform.position=patch.Position+patch.Normal*.14f;l.transform.forward=patch.Normal;
            l.color=Hue(flux);l.intensity=Mathf.Min(6,3.4f*Mathf.Sqrt(flux.maxColorComponent));
            l.range=5+3*Mathf.Sqrt(e.area+RoomSamples.Energy(flux));
            if(Trace!=null)Trace("emitter "+patch.renderer.name+" / "+patch.material.name+" pos="+l.transform.position.ToString("F2")+" normal="+patch.Normal.ToString("F2")+
                " area="+e.area.ToString("F3")+" flux="+flux.ToString("F3")+" power="+l.intensity.ToString("F2"));
        }
        if(Trace!=null)Trace("scan slots="+samples.EmitterSlots+" bright patches="+samples.patches.Count+" accepted="+count);
    }
    public void Dispose(){walls.Dispose();if(frozen!=null)frozen.Dispose();samples.Dispose();}
}
