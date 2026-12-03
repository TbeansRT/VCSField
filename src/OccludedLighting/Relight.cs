using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

// Isolated daylight study. A rig describes one sample area in world space.
internal sealed class Relight : IDisposable
{
    struct Surface {
        public Renderer r;
        public int lightmap, realtime;
        public ReflectionProbeUsage reflection;
        public LightProbeUsage probes;
        public ShadowCastingMode cast;
        public bool receive, recast, structure;
    }
    struct Background {
        public Camera camera;
        public CameraClearFlags clear;
        public Color color;
        public Skybox skybox;
        public Material originalMaterial;
        public bool originalEnabled, added;
    }
    readonly List<Surface> surfaces = new List<Surface>();
    readonly List<Renderer> skyReflectors=new List<Renderer>();
    readonly List<Light> oldLights = new List<Light>();
    readonly Dictionary<Light,bool> mutedLocals=new Dictionary<Light,bool>();
    struct LocalShadow {public Light light; public LightShadows shadows; public float strength;}
    readonly List<LocalShadow> localShadows=new List<LocalShadow>();
    readonly Dictionary<ReflectionProbe,float> oldReflections = new Dictionary<ReflectionProbe,float>();
    readonly List<Background> backgrounds = new List<Background>();
    readonly Dictionary<Terrain, int[]> terrainMaps = new Dictionary<Terrain, int[]>();
    readonly LightmapData[] maps = LightmapSettings.lightmaps;
    readonly LightProbes probes = LightmapSettings.lightProbes;
    readonly Light oldSun = RenderSettings.sun;
    readonly AmbientMode ambient = RenderSettings.ambientMode;
    readonly Color flat = RenderSettings.ambientLight, top = RenderSettings.ambientSkyColor,
        horizon = RenderSettings.ambientEquatorColor, bottom = RenderSettings.ambientGroundColor;
    readonly SphericalHarmonicsL2 ambientProbe = RenderSettings.ambientProbe;
    readonly float ambientScale = RenderSettings.ambientIntensity, specular = RenderSettings.reflectionIntensity;
    readonly bool fog = RenderSettings.fog;
    readonly Light gameSun = GameManager.instance.sceneSunlight;
    readonly Color gameAmbient = GameManager.instance.sceneAmbientColor, gameSunColor = GameManager.instance.sceneSunlightColorMultIntensity;
    readonly float gameSunPower = GameManager.instance.sceneSunlightDefaultIntensity;
    readonly Behaviour oldBounce;
    readonly bool bounceEnabled;
    readonly Material sky;
    readonly Cubemap cube;
    readonly GameObject root;
    readonly Light sun, opening, openSky;
    readonly List<Light> windows=new List<Light>();
    struct Aperture {public Vector3 position,dir;public float score;}
    readonly List<Aperture> apertures=new List<Aperture>();
    readonly float[] exits=new float[32];
    int response=75,windowCount;
    float lastRange;
    readonly OccludedDaylight daylight;
    readonly RoomMeshes meshes;
    internal readonly RoomDraws Draws;
    bool validOpening, validSky, fixedReflections, spatial=true;
    Vector3 lastEye;
    Bounds skyRegion;
    public readonly RoomLighting Rooms;
    readonly ReflectionProbe skyProbe;
    internal WorldSkylight WorldSky {get;private set;}
    bool requestWorld=true;
    bool WorldActive {get{return requestWorld && spatial && WorldSky!=null;}}
    public string openingFrom {get;private set;}
    public int Stage { get; private set; }
    public int BakedCount { get { return maps.Count(m=>m!=null && m.lightmapColor); } }
    public int BakedSurfaces { get { return surfaces.Count(s=>ValidMap(s.lightmap)); } }
    public int OldLightCount { get { return oldLights.Count; } }
    public int EnabledOldLights { get { return oldLights.Count(l=>l && l.isActiveAndEnabled); } }
    public int BoundOldMaps { get { return surfaces.Count(s=>s.r && ValidMap(s.r.lightmapIndex)); } }
    public int OldReflections { get { return oldReflections.Count; } }
    public string StrayLights { get { return string.Join(", ",Object.FindObjectsOfType<Light>().Where(l=>l.isActiveAndEnabled && l!=sun && !windows.Contains(l) && l!=openSky && !Rooms.Owns(l)).Select(l=>l.name).ToArray()); } }
    public int OwnLights { get { return (sun.enabled?1:0)+(Stage>=3?windowCount:0)+(openSky.enabled?1:0)+Rooms.EnabledCount; } }
    public bool ViewHasDay(Camera c){return daylight.HasDay(c);}
    internal bool SkyOpen(Vector3 p,Vector3 dir){return daylight.Open(p,dir);}

    static bool ValidMap(int n) {return n>=0 && n<65534;}
    static bool Hit(Vector3 from, Vector3 dir, float max, out RaycastHit hit) {
        return Physics.Raycast(from,dir,out hit,max,1,QueryTriggerInteraction.Ignore);
    }
    static Color SkyColor(Vector3 d) {
        return Color.Lerp(new Color(.64f,.75f,.84f),new Color(.25f,.47f,.72f),Mathf.Pow(Mathf.Clamp01(d.y),.55f));
    }
    static Cubemap SkyReflection() {
        const int n=16;
        var skyCube=new Cubemap(n,TextureFormat.RGBA32,true);
        var sides=new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};
        for(int k=0;k<sides.Length;k++){
            var face=(CubemapFace)k;
            var up=k==2?Vector3.back:k==3?Vector3.forward:Vector3.up;
            var right=Vector3.Cross(sides[k],up);
            var pixels=new Color[n*n];
            for(int y=0;y<n;y++) for(int x=0;x<n;x++){
                var d=(sides[k]+right*((x+.5f)*2/n-1)+up*(1-(y+.5f)*2/n)).normalized;
                var color=SkyColor(d);
                pixels[y*n+x]=Color.Lerp(color,new Color(.20f,.21f,.18f),Mathf.Clamp01(-d.y*3));
            }
            skyCube.SetPixels(pixels,face);
        }
        skyCube.Apply(true,true);
        return skyCube;
    }
    Light Source(string name, LightType type, Color color, float strength) {
        var obj=new GameObject(name);
        obj.transform.SetParent(root.transform,false);
        var l=obj.AddComponent<Light>();
        l.enabled=false;
        l.type=type;
        l.color=color;
        l.intensity=strength;
        l.shadows=LightShadows.Soft;
        l.shadowStrength=.95f;
        l.shadowBias=.035f;
        l.shadowNormalBias=.18f;
        l.renderMode=LightRenderMode.ForcePixel;
        return l;
    }
    bool HasRoof(Vector3 point) {
        if(spatial)return !daylight.Open(point,Vector3.up);
        RaycastHit hit;
        return Hit(point,Vector3.up,10,out hit);
    }
    static Vector3 WindowDirection(int i,int count){return Quaternion.Euler(0,360f*i/count,0)*Vector3.forward;}
    void FindWindows(Vector3 eye,float range) {
        apertures.Clear();
        if(!HasRoof(eye))return;
        int count=exits.Length;
        Array.Clear(exits,0,count);
        int start=0;
        for(int i=0;i<count;i++){
            Vector3 dir=WindowDirection(i,count);
            RaycastHit wall;
            float end=Hit(eye,dir,range,out wall)?wall.distance-.3f:range;
            for(float t=.7f;t<end-.9f;t+=Mathf.Max(.6f,t*.045f)){
                var point=eye+dir*t;
                if(!HasRoof(point) && !HasRoof(point+dir*.8f)){exits[i]=t;break;}
            }
            if(exits[i]==0)start=(i+1)%count;
        }
        WindowGroups(eye,start);
    }
    void WindowGroups(Vector3 eye,int start){
        int count=exits.Length;
        // Each contiguous opening contributes once, even when it spans the 0 degree seam.
        var best=new Aperture();bool found=false;
        for(int n=0;n<=count;n++){
            int i=(start+n)%count;
            if(n==count || exits[i]==0){
                if(found)apertures.Add(best);
                found=false;continue;
            }
            int neighbours=0;
            for(int k=1;k<=3;k++){if(exits[(i+k)%count]>0)neighbours++;if(exits[(i+count-k)%count]>0)neighbours++;}
            float score=neighbours-exits[i]*.08f;
            if(found && score<=best.score)continue;
            best.dir=WindowDirection(i,count);best.position=eye+best.dir*exits[i]+Vector3.up*.10f;
            best.score=score;found=true;
        }
        apertures.Sort((a,b)=>b.score.CompareTo(a.score));
    }
    Light NewWindow(){
        var l=Source("Window sky "+windows.Count,LightType.Spot,new Color(.67f,.81f,1),1.18f);
        l.range=12;l.spotAngle=118;l.shadowNearPlane=.10f;windows.Add(l);return l;
    }
    public Relight(Shader shader, Shader sampler, Shader packed, Vector3 eye,float viewDistance,int percent, Action<string> trace) {
        response=percent;
        var renderers=Object.FindObjectsOfType<Renderer>();
        var bounds=new Bounds(eye,Vector3.one);
        foreach(var r in renderers){
            if(r.gameObject.layer==0 && r is MeshRenderer)bounds.Encapsulate(r.bounds);
            int lm=r.lightmapIndex, rt=r.realtimeLightmapIndex;
            bool structure=r.gameObject.layer==0 && r is MeshRenderer && r.bounds.size.sqrMagnitude>=6.25f;
            bool solid=(structure || ValidMap(lm)) && r.gameObject.layer==0 && r is MeshRenderer && r.sharedMaterials.All(m=>m && m.renderQueue<=2450);
            surfaces.Add(new Surface{r=r,lightmap=lm,realtime=rt,reflection=r.reflectionProbeUsage,probes=r.lightProbeUsage,
                                     cast=r.shadowCastingMode,receive=r.receiveShadows,recast=solid && ValidMap(lm),structure=solid && structure});
        }
        oldLights.AddRange(Object.FindObjectsOfType<Light>().Where(l=>l.isActiveAndEnabled));
        foreach(var l in oldLights)if(IsLocal(l))localShadows.Add(new LocalShadow{light=l,shadows=l.shadows,strength=l.shadowStrength});
        foreach(var t in Terrain.activeTerrains)terrainMaps[t]=new[]{t.lightmapIndex,t.realtimeLightmapIndex};
        foreach(var probe in Object.FindObjectsOfType<ReflectionProbe>())
            if(probe.isActiveAndEnabled)oldReflections[probe]=probe.intensity;
        foreach(var c in Camera.allCameras)ObserveCamera(c);
        BepInEx.PluginInfo previous;
        if(BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("local.rfopt.bounce",out previous))oldBounce=previous.Instance;
        bounceEnabled=oldBounce && oldBounce.enabled;
        sky=new Material(shader);
        cube=SkyReflection();
        root=new GameObject("Independent daylight study");
        skyProbe=root.AddComponent<ReflectionProbe>();
        skyProbe.enabled=false;
        skyProbe.mode=ReflectionProbeMode.Custom;
        skyProbe.customBakedTexture=cube;
        skyProbe.size=Vector3.one*100000;
        skyProbe.importance=32767;
        skyProbe.blendDistance=0;
        skyProbe.intensity=.16f;
        sun=Source("Study sun",LightType.Directional,new Color(1,.92f,.79f),1.18f);
        foreach(var t in Terrain.activeTerrains)if(t.terrainData){
            var terrain=t.terrainData.bounds;terrain.center+=t.transform.position;bounds.Encapsulate(terrain);
        }
        daylight=new OccludedDaylight(sun,bounds);
        AimSun(238);
        opening=NewWindow();
        openSky=Source("Visible outdoor skylight",LightType.Spot,new Color(.67f,.81f,1),1.3f);
        openSky.spotAngle=136;openSky.range=42;openSky.shadowStrength=1;openSky.shadowCustomResolution=512;
        UpdateWindow(eye,viewDistance*percent*.01f);
        meshes=new RoomMeshes(Object.FindObjectsOfType<MeshRenderer>(true));
        Rooms=new RoomLighting(sampler,meshes,sun,daylight,UpdateWindow,Source,trace);
        Draws=new RoomDraws(packed,meshes,openSky,opening,Rooms);
    }
    internal System.Collections.IEnumerator PrepareMap(Shader shader,AssetBundle skyShaders,Action<string> log){
        var map=new MapLightScene(meshes,sun,shader);
        var direct=Rooms.Prepare(map,shader,BakeWindows,log);
        try{while(direct.MoveNext())yield return direct.Current;}
        finally{var disposable=direct as IDisposable;if(disposable!=null)disposable.Dispose();}
        WorldSky=new WorldSkylight(map,Rooms.WindowRecords,skyShaders,ambient,flat,top,horizon,bottom,ambientScale,ambientProbe,log);
        UpdateWindow(lastEye,lastRange);
    }
    internal void UseWorldSky(bool enabled){
        if(requestWorld==enabled)return;
        requestWorld=enabled;UpdateWindow(lastEye,lastRange);Set(Stage);
    }
    const int WindowBatch=32, Directions=32, Steps=4;
    readonly float[] limits=new float[WindowBatch*Directions],distances=new float[WindowBatch*Directions],foundAt=new float[WindowBatch*Directions];
    readonly int[] queryStart=new int[WindowBatch*Directions],queryCount=new int[WindowBatch*Directions];
    readonly float[] queryDistance=new float[WindowBatch*Directions*Steps];
    readonly bool[] roof=new bool[WindowBatch];
    readonly Vector3[] azimuths=MakeDirections();
    static Vector3[] MakeDirections(){
        var result=new Vector3[Directions];for(int d=0;d<Directions;d++)result[d]=WindowDirection(d,Directions);return result;
    }
    void BakeWindows(List<Vector3> sites,List<MapWindow> records,BakeRays rays){
        for(int first=0;first<sites.Count;first+=WindowBatch){
            int count=Math.Min(WindowBatch,sites.Count-first);rays.Count=0;
            for(int i=0;i<count;i++){var p=sites[first+i];rays.Both(p,daylight.End(p,Vector3.up));}
            rays.RunOpen();for(int i=0;i<count;i++)roof[i]=!rays.Open(i);
            rays.Count=0;
            for(int i=0;i<count;i++)if(roof[i]){
                var eye=sites[first+i];float range=daylight.MapReach(eye);
                for(int d=0;d<Directions;d++)rays.Segment(eye,eye+azimuths[d]*range);
            }
            rays.Run();int hit=0;
            for(int i=0;i<count;i++)if(roof[i])for(int d=0;d<Directions;d++){
                int k=i*Directions+d;var wall=rays.Hit(hit++);
                limits[k]=(wall.collider?wall.distance-.3f:daylight.MapReach(sites[first+i]))-.9f;distances[k]=.7f;foundAt[k]=0;
            }
            for(;;){
                rays.Count=0;
                for(int i=0;i<count;i++)if(roof[i])for(int d=0;d<Directions;d++){
                    int k=i*Directions+d;queryStart[k]=rays.Count;int n=0;float t=distances[k];
                    if(foundAt[k]==0)for(;n<Steps && t<limits[k];n++,t+=Mathf.Max(.6f,t*.045f)){
                        queryDistance[k*Steps+n]=t;var q=sites[first+i]+azimuths[d]*t;var next=q+azimuths[d]*.8f;
                        rays.Both(q,daylight.End(q,Vector3.up));rays.Both(next,daylight.End(next,Vector3.up));
                    }
                    distances[k]=t;queryCount[k]=n;
                }
                if(rays.Count==0)break;rays.RunOpen();
                for(int i=0;i<count;i++)if(roof[i])for(int d=0;d<Directions;d++){
                    int k=i*Directions+d;for(int j=0;j<queryCount[k];j++){
                        int k0=queryStart[k]+j*2;if(rays.Open(k0) && rays.Open(k0+1)){foundAt[k]=queryDistance[k*Steps+j];break;}
                    }
                }
            }
            for(int i=0;i<count;i++){
                var site=sites[first+i];apertures.Clear();if(roof[i]){
                    int start=0;for(int d=0;d<Directions;d++){exits[d]=foundAt[i*Directions+d];if(exits[d]==0)start=(d+1)%Directions;}
                    WindowGroups(site,start);
                }
                StoreWindows(site,records);
            }
        }
    }
    void StoreWindows(Vector3 p,List<MapWindow> records){
        if(apertures.Count==0)records.Add(new MapWindow{anchor=p,position=p});
        foreach(var a in apertures)records.Add(new MapWindow{anchor=p,position=a.position,outward=a.dir,score=a.score});
    }
    internal static bool IsLocal(Light l){
        return (l.type==LightType.Point || l.type==LightType.Spot) && (l.cullingMask&1)!=0 &&
               l.bakingOutput.lightmapBakeType!=LightmapBakeType.Baked;
    }
    public void ObserveCamera(Camera c){
        if(!c || backgrounds.Any(b=>b.camera==c))return;
        var box=c.GetComponent<Skybox>();if(c.clearFlags!=CameraClearFlags.Skybox && !box)return;
        bool added=!box;
        if(added){box=c.gameObject.AddComponent<Skybox>();box.enabled=false;}
        backgrounds.Add(new Background{camera=c,clear=c.clearFlags,color=c.backgroundColor,skybox=box,
            added=added,originalMaterial=box.material,originalEnabled=box.enabled});
        if(Stage>=2){box.material=sky;box.enabled=true;}
    }
    void UpdateWindow(Vector3 eye,float range){
        bool hadSky=validSky;
        lastEye=eye;lastRange=range;
        if(WorldActive){
            if(!fixedReflections){
                fixedReflections=true;validSky=true;validOpening=false;windowCount=0;
                foreach(var l in windows)l.enabled=false;
                openSky.enabled=false;openingFrom="world sky field";
                skyProbe.center=Vector3.zero;skyProbe.size=Vector3.one*100000;
                skyProbe.enabled=Stage>=2;
                if(Stage>0)RefreshReflectors();
            }
            return;
        }
        fixedReflections=false;
        if(Rooms!=null && Rooms.FrozenReady){
            apertures.Clear();
            var cached=HasRoof(eye)?Rooms.NearbyWindows(eye):null;
            if(cached!=null)foreach(var w in cached)if(w.outward.sqrMagnitude>.5f && (w.position-eye).sqrMagnitude<=range*range)
                apertures.Add(new Aperture{position=w.position,dir=w.outward,score=w.score});
        }else FindWindows(eye,range);
        windowCount=(apertures.Count*response+99)/100;validOpening=windowCount>0;
        for(int i=0;i<windowCount;i++){
            var l=i<windows.Count?windows[i]:NewWindow();var aperture=apertures[i];
            l.transform.SetPositionAndRotation(aperture.position,Quaternion.LookRotation((-aperture.dir+Vector3.down*.15f).normalized));
        }
        for(int i=0;i<windows.Count;i++)windows[i].enabled=!WorldActive && i<windowCount && Stage>=3;
        openingFrom=validOpening?"geometry opening "+apertures[0].position.ToString("F2"):"no verified opening";
        validSky=false;
        if(spatial){
            var at=eye;
            if(!daylight.Open(at,Vector3.up) && validOpening)at=apertures[0].position+apertures[0].dir*1.1f;
            if(daylight.Open(at,Vector3.up)){
                RaycastHit h;
                float ground=Hit(at+Vector3.up*.2f,Vector3.down,18,out h)?h.point.y:at.y-1.6f;
                var min=at-new Vector3(16,0,16);var max=at+new Vector3(16,0,16);
                if(Hit(at,Vector3.left,16,out h))min.x=at.x-Mathf.Max(.1f,h.distance-.1f);
                if(Hit(at,Vector3.right,16,out h))max.x=at.x+Mathf.Max(.1f,h.distance-.1f);
                if(Hit(at,Vector3.back,16,out h))min.z=at.z-Mathf.Max(.1f,h.distance-.1f);
                if(Hit(at,Vector3.forward,16,out h))max.z=at.z+Mathf.Max(.1f,h.distance-.1f);
                min.y=ground-.1f;max.y=at.y+13;skyRegion.SetMinMax(min,max);
                skyProbe.center=skyRegion.center-root.transform.position;skyProbe.size=skyRegion.size;
                openSky.transform.position=new Vector3(at.x,at.y+11,at.z);openSky.transform.forward=Vector3.down;
                validSky=true;
            }
        }else{skyProbe.center=Vector3.zero;skyProbe.size=Vector3.one*100000;}
        skyProbe.enabled=Stage>=2 && (!spatial || validSky);
        openSky.enabled=!WorldActive && Stage>=2 && spatial && validSky;
        if(Stage>0 && spatial && (validSky || hadSky))RefreshReflectors();
    }
    public void UseOcclusion(bool on){
        if(spatial==on)return;
        spatial=on;Rooms.Spatial=on;UpdateWindow(lastEye,lastRange);
        if(Stage>0){ApplyLights(true);ApplyReceivers(true);Set(Stage);Rooms.Refresh();}
    }
    void ApplyLights(bool owned){
        foreach(var l in oldLights)if(l){
            if(!IsLocal(l)){l.enabled=!owned;continue;}
            bool previous;
            if(owned && (!spatial || Stage<2)){
                if(!mutedLocals.ContainsKey(l))mutedLocals.Add(l,l.enabled);
                l.enabled=false;
            }else if(mutedLocals.TryGetValue(l,out previous)){
                l.enabled=previous;mutedLocals.Remove(l);
            }
        }
        foreach(var s in localShadows)if(s.light){
            s.light.shadows=owned && spatial && Stage>=2 && s.shadows==LightShadows.None?LightShadows.Soft:s.shadows;
            s.light.shadowStrength=owned && spatial && Stage>=2?1:s.strength;
        }
    }
    void ApplyReceivers(bool owned){
        skyReflectors.Clear();
        foreach(var s in surfaces){
            var r=s.r;if(!r)continue;
            if(s.reflection!=ReflectionProbeUsage.Off){
                r.reflectionProbeUsage=owned?(spatial?ReflectionProbeUsage.Off:ReflectionProbeUsage.Simple):s.reflection;
            }
            if(s.recast || s.structure){
                var casting=s.cast;
                if(owned && spatial && s.structure && casting!=ShadowCastingMode.ShadowsOnly)casting=ShadowCastingMode.TwoSided;
                else if(owned && s.recast && casting==ShadowCastingMode.Off)casting=ShadowCastingMode.On;
                r.shadowCastingMode=casting;r.receiveShadows=s.receive || (owned && (s.recast || (spatial && s.structure)));
            }
        }
        if(owned && spatial)RefreshReflectors();
    }
    void RefreshReflectors(){
        foreach(var r in skyReflectors)if(r)r.reflectionProbeUsage=ReflectionProbeUsage.Off;
        skyReflectors.Clear();if(!validSky)return;
        foreach(var s in surfaces){
            if(s.reflection==ReflectionProbeUsage.Off || !s.r || !s.r.enabled || !s.r.gameObject.activeInHierarchy)continue;
            var b=s.r.bounds;
            if(WorldActive){
                // Keep the sky cubemap off receivers that extend under a roof.
                var p=b.center+Vector3.up*.15f;
                if(WorldSky.field.Visible(p,0)<.5f)continue;
                if(b.size.sqrMagnitude>64){
                    bool exposed=true;
                    for(int i=0;i<4 && exposed;i++)exposed=WorldSky.field.Visible(new Vector3(
                        (i&1)==0?b.min.x:b.max.x,b.min.y+.15f,(i&2)==0?b.min.z:b.max.z),0)>.5f;
                    if(!exposed)continue;
                }
            }else if(!skyRegion.Contains(b.min) || !skyRegion.Contains(b.max) || !daylight.Open(b.center,Vector3.up))continue;
            s.r.reflectionProbeUsage=ReflectionProbeUsage.Simple;skyReflectors.Add(s.r);
        }
    }
    void SwitchScene(bool off) {
        if(oldBounce)oldBounce.enabled=!off && bounceEnabled;
        ApplyLights(off);ApplyReceivers(off);
        foreach(var saved in oldReflections)if(saved.Key)saved.Key.intensity=off?0:saved.Value;
        if(maps.Length>0)LightmapSettings.lightmaps=off?new LightmapData[0]:maps;
        if(probes)LightmapSettings.lightProbes=off?null:probes;
        foreach(var pair in terrainMaps)if(pair.Key){
            if(ValidMap(pair.Value[0]))pair.Key.lightmapIndex=off?-1:pair.Value[0];
            if(ValidMap(pair.Value[1]))pair.Key.realtimeLightmapIndex=off?-1:pair.Value[1];
        }
        foreach(var s in surfaces){
            var r=s.r;if(!r)continue;
            if(ValidMap(s.lightmap))r.lightmapIndex=off?-1:s.lightmap;
            if(ValidMap(s.realtime))r.realtimeLightmapIndex=off?-1:s.realtime;
            if(s.probes!=LightProbeUsage.Off)r.lightProbeUsage=off?LightProbeUsage.Off:s.probes;
        }
    }
    public void AimSun(float yaw) {
        sun.transform.rotation=Quaternion.Euler(36,yaw,0);
        sky.SetVector("_SunDir",-sun.transform.forward);
    }
    public void SetResponse(int percent){
        response=percent;Rooms.SetResponse(percent);
    }
    bool nightVision;
    static readonly Color goggleFill=new Color(.42f,.42f,.42f);
    public void SyncNightVision(){
        bool enabled=Stage>=2 && spatial && NightVision.isEnabled;
        if(nightVision==enabled){
            // Spawn and atmosphere callbacks can replace the flat colour without changing its mode or scale.
            if(WorldActive && Stage>=2 && (RenderSettings.ambientMode!=AmbientMode.Flat ||
                RenderSettings.ambientIntensity!=(enabled?1:0) || RenderSettings.ambientLight!=(enabled?goggleFill:Color.black)))
                SetGoggleAmbient(enabled);
            return;
        }
        nightVision=enabled;
        if(Stage>=2 && spatial)SetGoggleAmbient(enabled);
        if(WorldSky!=null)WorldSky.State(WorldActive && Stage>=2 && !enabled);
    }
    static void SetGoggleAmbient(bool enabled){
        // Gain alone cannot reveal a surface whose incoming radiance is exactly zero.
        // Only the active goggles receive this diffuse floor in a sealed room.
        Color fill=enabled?goggleFill:Color.black;
        RenderSettings.ambientMode=AmbientMode.Flat;
        RenderSettings.ambientLight=fill;RenderSettings.ambientIntensity=enabled?1:0;
        var probe=new SphericalHarmonicsL2();
        if(enabled)probe.AddAmbientLight(QualitySettings.activeColorSpace==ColorSpace.Linear?fill.linear:fill);
        RenderSettings.ambientProbe=probe;
        GameManager.instance.sceneAmbientColor=fill;
    }
    public void Set(int value) {
        int old=Stage;
        if(WorldSky!=null && (value<2 || !WorldActive))WorldSky.State(false);
        Stage=value;
        if((old==0)!=(value==0))SwitchScene(value>0);
        else if(spatial && value>0 && (old==1)!=(value==1))ApplyLights(true);
        sun.enabled=value>=2;
        sun.shadowStrength=spatial?1:.95f;
        daylight.Activate(spatial && value>=2 && !WorldActive);
        for(int i=0;i<windows.Count;i++){windows[i].enabled=!WorldActive && value>=3 && i<windowCount;windows[i].shadowStrength=spatial?1:.95f;}
        Rooms.Set(value);
        openSky.enabled=!WorldActive && value>=2 && spatial && validSky;
        Draws.Refresh(spatial && value>=4);
        skyProbe.enabled=value>=2 && (!spatial || validSky);
        foreach(var b in backgrounds)if(b.camera && b.skybox){
            b.camera.clearFlags=value==1 && b.clear==CameraClearFlags.Skybox?CameraClearFlags.SolidColor:b.clear;
            b.camera.backgroundColor=value==1?Color.black:b.color;
            b.skybox.material=value>=2?sky:b.originalMaterial;
            b.skybox.enabled=value>=2 || (value==0 && b.originalEnabled);
        }
        if(value>0){
            RenderSettings.sun=sun;
            RenderSettings.fog=false;
            // Keep Unity's map-owned runtime default cubemap alive. Its fallback
            // contributes zero while the independent probe and camera sky are active.
            RenderSettings.reflectionIntensity=0;
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientIntensity=value>=2?1:0;
            RenderSettings.ambientSkyColor=value>=2?new Color(.235f,.275f,.34f):Color.black;
            RenderSettings.ambientEquatorColor=value>=2?new Color(.12f,.137f,.15f):Color.black;
            RenderSettings.ambientGroundColor=value>=2?new Color(.065f,.064f,.060f):Color.black;
            if(spatial || value==1){
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;
                RenderSettings.ambientIntensity=0;RenderSettings.ambientProbe=new SphericalHarmonicsL2();
            }
            GameManager.instance.sceneSunlight=sun;
            GameManager.instance.sceneSunlightDefaultIntensity=sun.enabled?sun.intensity:0;
            GameManager.instance.sceneSunlightColorMultIntensity=sun.color*GameManager.instance.sceneSunlightDefaultIntensity;
            GameManager.instance.sceneAmbientColor=spatial?Color.black:RenderSettings.ambientEquatorColor;
            nightVision=false;SyncNightVision();
            if(WorldSky!=null)WorldSky.State(WorldActive && value>=2 && !nightVision);
        }else{
            nightVision=false;
            RenderSettings.sun=oldSun;RenderSettings.fog=fog;RenderSettings.reflectionIntensity=specular;
            RenderSettings.ambientLight=flat;
            RenderSettings.ambientSkyColor=top;RenderSettings.ambientEquatorColor=horizon;RenderSettings.ambientGroundColor=bottom;
            RenderSettings.ambientProbe=ambientProbe;RenderSettings.ambientIntensity=ambientScale;RenderSettings.ambientMode=ambient;
            GameManager.instance.sceneSunlight=gameSun;GameManager.instance.sceneSunlightDefaultIntensity=gameSunPower;
            GameManager.instance.sceneSunlightColorMultIntensity=gameSunColor;GameManager.instance.sceneAmbientColor=gameAmbient;
        }
    }
    public void Dispose(){Release(true);}
    internal void Release(bool restoreScene) {
        if(WorldSky!=null){WorldSky.Dispose();WorldSky=null;}
        restoreScene=restoreScene && sun && GameManager.instance;
        if(Stage!=0 && restoreScene)Set(0);
        if(Stage!=0 && !restoreScene){
            // The active scene now owns its own lightmaps and RenderSettings. Only release surviving scene objects.
            ApplyLights(false);ApplyReceivers(false);
            if(oldBounce)oldBounce.enabled=bounceEnabled;
            foreach(var pair in oldReflections)if(pair.Key)pair.Key.intensity=pair.Value;
            foreach(var s in surfaces)if(s.r){
                if(ValidMap(s.lightmap))s.r.lightmapIndex=s.lightmap;
                if(ValidMap(s.realtime))s.r.realtimeLightmapIndex=s.realtime;
                s.r.lightProbeUsage=s.probes;
            }
            foreach(var b in backgrounds)if(b.camera && b.skybox){b.skybox.material=b.originalMaterial;b.skybox.enabled=b.originalEnabled;
                b.camera.clearFlags=b.clear;b.camera.backgroundColor=b.color;}
        }
        Draws.Dispose();daylight.Dispose();Rooms.Dispose();
        foreach(var b in backgrounds)if(b.added && b.skybox)Object.Destroy(b.skybox);
        Object.Destroy(root);Object.Destroy(sky);Object.Destroy(cube);
    }
}
