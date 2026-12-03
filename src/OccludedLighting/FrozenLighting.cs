using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

internal sealed class FrozenLighting : IDisposable {
    internal struct Choice {internal int id,binding,revision;internal bool replaced;internal Vector3 p,n;internal Color flux;internal float area,rank;}
    sealed class Patch {
        internal int binding;internal Vector3 seed,axis,sum,normal;internal Color flux;internal float weight,area;
        internal void Add(Vector3 p,Vector3 n,Color light,float a){
            float w=RoomSamples.Energy(light)*a;
            sum+=(p-seed)*w;normal+=n*w;flux+=light*a;weight+=w;area+=a;
        }
    }
    readonly MapLightScene scene;
    readonly Shader shader;
    readonly OccludedDaylight daylight;
    readonly Action<List<Vector3>,List<MapWindow>,BakeRays> windowsAt;
    readonly List<MapWindow> openings=new List<MapWindow>();
    internal List<MapWindow> WindowRecords{get{return openings;}}
    readonly Dictionary<Vector3Int,List<List<MapWindow>>> windowIndex=new Dictionary<Vector3Int,List<List<MapWindow>>>();
    readonly Action<string> log;
    readonly List<MapLamp> data=new List<MapLamp>();

    internal readonly List<Choice> direct=new List<Choice>();
    internal int DirectCount{get;private set;}
    internal int DirectRevision{get;private set;}
    internal bool Ready{get;private set;}
    internal Vector3 Eye{get;private set;}
    internal float Radius{get;private set;}
    internal string Progress{get{return capture!=null?capture.Progress:"reading map";}}
    MapSurfaceBake capture;
    MapSurfaceBake directCapture;
    readonly Dictionary<int,List<MapLamp>> liveMasks=new Dictionary<int,List<MapLamp>>();
    sealed class Model {
        internal readonly List<int> bindings=new List<int>();
        internal readonly Lamp first=new Lamp();
        internal Lamp second;
    }
    sealed class Lamp {
        internal Choice choice;
        internal int id,fixedSlot=-1;
        internal bool lit,promoted;
    }
    readonly List<Lamp> lamps=new List<Lamp>(),promoted=new List<Lamp>();
    readonly HashSet<Model> changedModels=new HashSet<Model>();
    Model[] byBinding;
    List<MapLamp>[] baked;
    int fixedActive;
    internal int FixedDirect{get;private set;}
    internal int EligibleDirect{get{return selectedPercent==100?DirectCount:direct.Count;}}
    int selectedPercent=-1;
    struct PatchCell : IEquatable<PatchCell> {
        internal int binding;internal Vector3Int spatial;
        public bool Equals(PatchCell v){return binding==v.binding && spatial.Equals(v.spatial);}
        public override bool Equals(object o){return o is PatchCell && Equals((PatchCell)o);}
        public override int GetHashCode(){return spatial.GetHashCode()*397^binding;}
    }
    readonly Dictionary<PatchCell,List<Patch>> groups=new Dictionary<PatchCell,List<Patch>>();
    readonly List<Patch> ordered=new List<Patch>();
    readonly Dictionary<Vector3Int,List<Vector3>> portals=new Dictionary<Vector3Int,List<Vector3>>();
    readonly List<Vector3> newSites=new List<Vector3>();
    internal FrozenLighting(MapLightScene scene,Shader shader,OccludedDaylight daylight,
        Action<List<Vector3>,List<MapWindow>,BakeRays> windowsAt,Action<string> log){
        this.scene=scene;this.shader=shader;this.daylight=daylight;this.windowsAt=windowsAt;this.log=log;
    }
    internal IEnumerator Prepare(){
        var clock=System.Diagnostics.Stopwatch.StartNew();
        List<MapLamp> saved=null;List<MapWindow> savedWindows=null;
        try{
            if(scene.path!=null && !MapLightCache.Read(scene.path,scene.key,scene.sources.Count,out saved,out savedWindows) &&
                MapLightCache.ReadWindows(scene.windowPath,scene.windowKey,out savedWindows))
                log("Imported "+savedWindows.Count+" verified window records from 0.6.4");
        }
        catch(IOException e){log("Cache read: "+e.Message);}catch(UnauthorizedAccessException e){log("Cache read: "+e.Message);}
        if(saved!=null){data.AddRange(saved);scene.ResolveFaces(data);openings.AddRange(savedWindows);IndexWindows();Ready=true;log("Cache hit: "+data.Count+" direct records, "+openings.Count+" window records, "+clock.ElapsedMilliseconds+" ms; "+scene.path);yield break;}
        log("Building lighting for "+scene.sources.Count+" fixture slots; broad material scan "+scene.broadSlots);
        if(!Physics.autoSyncTransforms)Physics.SyncTransforms();
        capture=new MapSurfaceBake(scene,shader);
        try{
            if(scene.sources.Count>0){
                var emit=capture.Capture(false,Emitter);
                while(emit.MoveNext())yield return null;
            }
            log("Map emitter charts "+capture.Charts+" finished at "+clock.ElapsedMilliseconds+" ms; CPU grouping "+Ms(capture.ConsumeTicks)+" ms; coincident groups "+capture.coincident.Count);
            FinishPatches(data);
            // Floor geometry locates window openings. It contributes no indirect lighting.
            if(savedWindows!=null)openings.AddRange(savedWindows);
            else{
                rays=new BakeRays(32*32*4*2);
                var floors=capture.Capture(true,WindowFloor);
                while(floors.MoveNext())yield return null;
                FlushWindowFloors();
                FlushWindowSites();
            }
        }finally{if(rays!=null){rays.Dispose();rays=null;}if(capture!=null)capture.Dispose();capture=null;}
        portals.Clear();scene.ResolveFaces(data);
        IndexWindows();
        try{if(scene.path!=null)MapLightCache.Write(scene.path,scene.key,data,openings);}
        catch(IOException e){log("Using in-memory lighting: "+e.Message);}catch(UnauthorizedAccessException e){log("Using in-memory lighting: "+e.Message);}
        Ready=true;log("Cache built: "+data.Count+" direct records, "+openings.Count+" window records, "+clock.ElapsedMilliseconds+" ms; "+scene.path);
    }
    static long Ms(long ticks){return ticks*1000/System.Diagnostics.Stopwatch.Frequency;}
    void AddPatch(int binding,Vector3 p,Vector3 n,Color rgb,float area){
        var cell=new PatchCell{binding=binding,spatial=Vector3Int.FloorToInt(new Vector3(p.x/3,p.y,p.z/3))};List<Patch> bucket;
        if(!groups.TryGetValue(cell,out bucket)){bucket=new List<Patch>();groups.Add(cell,bucket);}
        Patch hit=null;
        foreach(var a in bucket)if(Vector3.Dot(a.axis,n)>.85f && Mathf.Abs(Vector3.Dot(p-a.seed,n))<.55f &&
                (p-a.seed).sqrMagnitude<10 && !RoomLighting.Blocked(a.seed+a.axis*.16f,p+n*.16f)){hit=a;break;}
        if(hit==null){hit=new Patch{binding=binding,seed=p,axis=n};bucket.Add(hit);ordered.Add(hit);}
        hit.Add(p,n,rgb,area);
    }
    void Emitter(MapLightScene.Slot s,Vector3 p,Vector3 n,Color rgb,float area){AddPatch(s.source,p,n,rgb,area);}
    void FinishPatches(List<MapLamp> output){
        var lenses=new Dictionary<int,List<MapLamp>>();
        foreach(var a in ordered){
            if(a.weight<=0 || a.area<.014f)continue;
            var pos=a.seed+a.sum/a.weight;var normal=a.normal.normalized;var flux=a.flux;
            if(RoomLighting.Blocked(a.seed+a.axis*.18f,pos+normal*.18f))pos=a.seed;
            var r=scene.sources[a.binding].renderer;if(!r)continue;
            pos=r.worldToLocalMatrix.MultiplyPoint3x4(pos);normal=r.localToWorldMatrix.transpose.MultiplyVector(normal).normalized;
            var lamp=new MapLamp{binding=a.binding,position=pos,normal=normal,flux=flux,area=a.area};AddFace(lamp,lenses,output);
            List<MapLightScene.Slot> same;
            if(capture!=null && capture.coincident.TryGetValue(a.binding,out same)){
                foreach(var s in same){lamp.binding=s.source;AddFace(lamp,lenses,output);}
            }
        }
        foreach(var item in lenses)VehicleLenses.Append(scene.sources[item.Key],item.Value,output);
        ordered.Clear();groups.Clear();
    }
    void AddFace(MapLamp lamp,Dictionary<int,List<MapLamp>> lenses,List<MapLamp> output){
        var s=scene.sources[lamp.binding];if(!FixtureFilter.Allows(s.face,s.mask))return;
        if(s.face!=FixtureFace.VehiclePair){output.Add(lamp);return;}
        List<MapLamp> list;if(!lenses.TryGetValue(lamp.binding,out list)){list=new List<MapLamp>();lenses.Add(lamp.binding,list);}list.Add(lamp);
    }
    const int FloorBatch=512;
    readonly Vector3[] floorPoints=new Vector3[FloorBatch];
    int floorCount;
    BakeRays rays;
    void WindowFloor(MapLightScene.Slot slot,Vector3 point,Vector3 normal,Color unused,float area){
        floorPoints[floorCount++]=point+normal*.1f;
        if(floorCount==FloorBatch)FlushWindowFloors();
    }
    void FlushWindowFloors(){
        if(floorCount==0)return;
        rays.Count=0;
        for(int i=0;i<floorCount;i++)rays.Both(floorPoints[i],daylight.End(floorPoints[i],Vector3.up));
        rays.RunOpen();int inside=0;
        for(int i=0;i<floorCount;i++)if(!rays.Open(i))floorPoints[inside++]=floorPoints[i];
        rays.Count=0;
        for(int i=0;i<inside;i++){
            var at=floorPoints[i]+Vector3.up*.38f;rays.Segment(at,at+Vector3.down*.62f);
        }
        if(inside>0)rays.Run();
        for(int i=0;i<inside;i++){
            var p=floorPoints[i];var hit=rays.Hit(i);
            if(hit.collider && hit.normal.y>.65f)p.y=Mathf.Max(p.y,hit.point.y+.1f);
            var anchor=p+Vector3.up*1.45f;var cell=WindowCell(anchor);List<Vector3> sites;
            if(!portals.TryGetValue(cell,out sites)){sites=new List<Vector3>();portals.Add(cell,sites);}
            bool known=false;foreach(var site in sites)if(!RoomLighting.Blocked(anchor,site)){known=true;break;}
            if(!known){sites.Add(anchor);newSites.Add(anchor);}
        }
        floorCount=0;
        if(newSites.Count>=512)FlushWindowSites();
    }
    void FlushWindowSites(){
        if(newSites.Count==0)return;
        windowsAt(newSites,openings,rays);newSites.Clear();
    }
    static Vector3Int WindowCell(Vector3 p){return Vector3Int.FloorToInt(new Vector3(p.x/8,p.y/2,p.z/8));}
    void IndexWindows(){
        List<MapWindow> group=null;
        foreach(var w in openings){
            if(group==null || !group[0].anchor.Equals(w.anchor)){
                var key=WindowCell(w.anchor);List<List<MapWindow>> sites;
                if(!windowIndex.TryGetValue(key,out sites)){sites=new List<List<MapWindow>>();windowIndex.Add(key,sites);}
                group=new List<MapWindow>();sites.Add(group);
            }
            group.Add(w);
        }
    }
    internal List<MapWindow> NearbyWindows(Vector3 eye){
        var key=WindowCell(eye);List<MapWindow> nearest=NearestWindows(eye,key);
        if(nearest!=null)return nearest;
        RaycastHit floor;
        return Physics.Raycast(eye,Vector3.down,out floor,daylight.MapReach(eye),1,QueryTriggerInteraction.Ignore)?
            NearestWindows(eye,WindowCell(floor.point+Vector3.up*1.55f)):null;
    }
    List<MapWindow> NearestWindows(Vector3 eye,Vector3Int key){
        List<MapWindow> nearest=null;float best=float.MaxValue;
        for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)for(int z=-1;z<=1;z++){
            List<List<MapWindow>> sites;if(!windowIndex.TryGetValue(key+new Vector3Int(x,y,z),out sites))continue;
            foreach(var list in sites){
                var anchor=list[0].anchor;float d=(anchor-eye).sqrMagnitude;
                if(d<best && !RoomLighting.Blocked(eye,anchor)){best=d;nearest=list;}
            }
        }
        return nearest;
    }
    void PrepareModels(){
        if(byBinding!=null)return;
        var owners=new Dictionary<Transform,Model>();
        byBinding=new Model[scene.sources.Count];baked=new List<MapLamp>[byBinding.Length];
        foreach(var s in scene.sources){
            if(!s.renderer || s.nativeOwner)continue;
            var owner=scene.ModelOf(s.renderer);Model model;
            if(!owners.TryGetValue(owner,out model)){
                model=new Model();model.first.id=s.source*2;owners.Add(owner,model);
            }
            model.bindings.Add(s.source);byBinding[s.source]=model;
        }
        foreach(var patch in data){
            if(byBinding[patch.binding]==null)continue;
            var records=baked[patch.binding];
            if(records==null)baked[patch.binding]=records=new List<MapLamp>();
            records.Add(patch);
        }
        using(var shapes=new ModelLampShape(OccludedLightingPlugin.Instance.ShapeGeometry)){
            foreach(var pair in owners){
                var model=pair.Value;lamps.Add(model.first);
                if(shapes.Limit(pair.Key,scene.ModelOf)==2){
                    model.second=new Lamp{id=model.first.id+1};lamps.Add(model.second);
                }
                ChooseLamps(model);
            }
        }
    }
    bool ChooseLamps(Model model){
        bool changed=ChooseLamp(model,model.first,null);
        if(model.second!=null)changed|=ChooseLamp(model,model.second,model.first);
        return changed;
    }
    bool ChooseLamp(Model model,Lamp lamp,Lamp first){
        int bestFace=0;float best=0;MapLamp winner=default(MapLamp);Color color=Color.clear;
        foreach(int binding in model.bindings){
            var s=scene.sources[binding];if(!s.renderer || s.tint.maxColorComponent<=0)continue;
            List<MapLamp> records;
            if(!liveMasks.TryGetValue(binding,out records))records=baked[binding];
            if(records==null)continue;
            foreach(var patch in records){
                var flux=patch.flux*s.tint;float power=RoomSamples.Energy(flux);
                if(power<.008f || (first!=null && !first.lit))continue;
                int face=first==null?1:ModelLampShape.SecondFacePriority(first.choice.p,first.choice.n,first.choice.area,
                    s.toWorld.MultiplyPoint3x4(patch.position),s.normalToWorld.MultiplyVector(patch.normal).normalized,patch.area);
                if(face==0 || face<bestFace || (face==bestFace && power<=best))continue;
                bestFace=face;best=power;winner=patch;color=flux;
            }
        }
        if(best==0){bool was=lamp.lit;lamp.lit=false;return was;}
        var source=scene.sources[winner.binding];
        var position=source.toWorld.MultiplyPoint3x4(winner.position);
        var normal=source.normalToWorld.MultiplyVector(winner.normal).normalized;
        var previous=lamp.choice;
        if(lamp.lit && previous.binding==winner.binding && previous.p.Equals(position) && previous.n.Equals(normal) &&
            previous.area==winner.area && previous.flux.Equals(color))return false;
        lamp.lit=true;
        lamp.choice=new Choice{id=lamp.id,revision=previous.revision+1,binding=winner.binding,
            p=position,n=normal,area=winner.area,flux=color};
        return true;
    }
    void ChangedMask(MapLightScene.Slot s){
        if(!FixtureFilter.Allows(s.face,s.mask)){s.hasFootprint=false;liveMasks[s.source]=new List<MapLamp>();return;}
        if(directCapture==null)directCapture=new MapSurfaceBake(scene,shader);
        var job=directCapture.Capture(false,Emitter,s);var result=new List<MapLamp>();
        try{while(job.MoveNext()){}FinishPatches(result);liveMasks[s.source]=result;s.hasFootprint=result.Count!=0;}
        catch(InvalidOperationException e){ordered.Clear();groups.Clear();log("Fixture mask: "+e.Message);}
    }
    void Promote(Lamp model){
        if(model.promoted)return;
        model.promoted=true;promoted.Add(model);
        if(model.fixedSlot<0)return;
        var old=direct[model.fixedSlot];old.replaced=true;direct[model.fixedSlot]=old;fixedActive--;
    }
    static int Rank(Choice a,Choice b){int c=b.rank.CompareTo(a.rank);return c!=0?c:a.id.CompareTo(b.id);}
    internal bool Select(Vector3 eye,float radius,int percent){
        scene.SyncSources();
        foreach(var s in scene.changedMasks)ChangedMask(s);
        PrepareModels();
        bool changed=false,full=selectedPercent==100 && percent==100;
        changedModels.Clear();
        foreach(var s in scene.changedSources)if(byBinding[s.source]!=null)changedModels.Add(byBinding[s.source]);
        foreach(var model in changedModels){
            if(!ChooseLamps(model))continue;
            changed=true;if(full){Promote(model.first);if(model.second!=null)Promote(model.second);}
        }
        if(full){
            if(changed){
                DirectRevision++;
                direct.RemoveRange(FixedDirect,direct.Count-FixedDirect);
                foreach(var lamp in promoted)if(lamp.lit)direct.Add(lamp.choice);
                DirectCount=fixedActive+direct.Count-FixedDirect;
            }
            Eye=eye;Radius=radius;return false;
        }
        return SelectView(eye,radius,percent,changed);
    }
    internal bool SelectView(Vector3 eye,float radius,int percent,bool changed){
        if(!changed && selectedPercent==percent && Radius==radius && Eye.Equals(eye))return false;
        if(!changed && selectedPercent==100 && percent==100){Eye=eye;Radius=radius;return false;}
        PrepareModels();promoted.Clear();direct.Clear();DirectRevision++;
        Eye=eye;Radius=radius;selectedPercent=percent;float max=radius*radius;
        foreach(var lamp in lamps){
            lamp.promoted=false;lamp.fixedSlot=-1;if(!lamp.lit)continue;
            var v=lamp.choice;float d=(v.p-eye).sqrMagnitude;
            if(percent<100 && d>max)continue;
            v.rank=RoomSamples.Energy(v.flux)/(1+d*.035f);
            if(percent==100)lamp.fixedSlot=direct.Count;
            direct.Add(v);
        }
        if(percent<100)direct.Sort(Rank);
        DirectCount=(direct.Count*percent+99)/100;FixedDirect=DirectCount;fixedActive=DirectCount;
        return true;
    }
    internal bool IsEmitter(Renderer r){for(int i=0;i<(selectedPercent==100?direct.Count:DirectCount);i++)if(!direct[i].replaced && scene.sources[direct[i].binding].renderer==r)return true;return false;}
    public void Dispose(){if(capture!=null){capture.Dispose();capture=null;}if(directCapture!=null)directCapture.Dispose();scene.Dispose();}
}
