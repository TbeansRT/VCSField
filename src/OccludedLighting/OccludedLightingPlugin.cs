using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.IO;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[assembly:InternalsVisibleTo("OwnedLightTrial")]

[BepInPlugin("local.rfopt.occluded-lighting","RFOpt Occluded Lighting","0.6.20")]
[BepInDependency("rfopt.workshop")]
[DefaultExecutionOrder(16400)]
public sealed class OccludedLightingPlugin : BaseUnityPlugin
{
    internal const string ShaderBundle="relightsky-061";
    internal static OccludedLightingPlugin Instance;
    internal Relight Rig { get; private set; }
    Action<string> trace;
    internal event Action<string> Trace {
        add{trace+=value;if(Rig!=null)Rig.Rooms.Trace=trace;}
        remove{trace-=value;if(Rig!=null)Rig.Rooms.Trace=trace;}
    }
    ConfigEntry<bool> use;
    internal ConfigEntry<int> Response;
    internal bool StrictFixtures,CullFixturesByView;
    internal FixtureLightShape FixtureShape;
    internal Slider ResponseSlider;
    Text responseLabel;
    GameObject responseRow;
    Harmony hooks;
    AssetBundle bundle,skyShaders;
    internal Shader ShapeGeometry{get;private set;}
    Shader sky,sampler,packed,mapSurface;
    IEnumerator preparation;
    GameManager waiting;
    bool releasing,sceneReady,failed,wasIngame,starting,atGate,canSplit;
    LoadingLoop loadingLoop;
    float savedScale;
    readonly System.Collections.Generic.List<Camera> hiddenCameras=new System.Collections.Generic.List<Camera>();
    System.Diagnostics.Stopwatch loadingTime;
    int prepareFrame;
    Camera lastCamera;
    int owner;
    bool unsupported;
    void Awake(){
        Instance=this;loadingLoop=new LoadingLoop(Pump);
        use=Config.Bind("Lighting","Enabled",true,"Enable independent lighting with geometry-occluded sunlight.");
        StrictFixtures=Config.Bind("Diagnostics","StrictFixtureIdentification",false,"Require fixture identity before an emissive surface can light its surroundings. Restart the game to apply.").Value;
        CullFixturesByView=Config.Bind("Diagnostics","CullFixturesByView",false,"Use the camera, opaque walls and the range/count setting to select fixture lights. Restart the game to apply.").Value;
        FixtureShape=Config.Bind("Lighting","FixtureLightShape",FixtureLightShape.Point,
            "Shape of supplemental model lights. Restart the game to apply.").Value;
        if(!Enum.IsDefined(typeof(FixtureLightShape),FixtureShape))FixtureShape=FixtureLightShape.Point;
        Logger.LogInfo("Fixture identification="+(StrictFixtures?"strict":"all emissive surfaces")+"; fixture submission="+(CullFixturesByView?"per camera":"all models")+"; model light cap: round 1, other 2");
        Response=Config.Bind("Lighting","ResponsePercent",75,new ConfigDescription(
            "Percentage of lighting range and eligible sources. Direct lights follow their sources.",
            new AcceptableValueRange<int>(50,100)));
        Response.SettingChanged+=ResponseChanged;
        hooks=new Harmony("local.rfopt.occluded-lighting");
        hooks.Patch(AccessTools.Method(typeof(Renderer),"SetPropertyBlock",new[]{typeof(MaterialPropertyBlock)}),postfix:new HarmonyMethod(typeof(OccludedLightingPlugin),"BlockChanged"));
        hooks.Patch(AccessTools.Method(typeof(Renderer),"SetPropertyBlock",new[]{typeof(MaterialPropertyBlock),typeof(int)}),postfix:new HarmonyMethod(typeof(OccludedLightingPlugin),"SlotChanged"));
        var gear=new HarmonyMethod(typeof(OccludedLightingPlugin),"NewReceiver");
        hooks.Patch(AccessTools.Method(typeof(Actor),"SpawnAt"),postfix:gear);
        hooks.Patch(AccessTools.Method(typeof(Weapon),"Equip"),postfix:gear);
        hooks.Patch(AccessTools.Method(typeof(Destructible),"Start"),postfix:new HarmonyMethod(typeof(OccludedLightingPlugin),"NewBlocker"));
        hooks.Patch(AccessTools.Method(typeof(Destructible),"Die"),prefix:new HarmonyMethod(typeof(OccludedLightingPlugin),"RemoveIntact"),postfix:new HarmonyMethod(typeof(OccludedLightingPlugin),"AddDebris"));
        hooks.Patch(AccessTools.Method(typeof(GameManager),"StartGame"),prefix:new HarmonyMethod(typeof(OccludedLightingPlugin),"BeginGame"),transpiler:new HarmonyMethod(typeof(OccludedLightingPlugin),"GateBeforePlayer"));
        hooks.Patch(AccessTools.Method(typeof(Options),"Awake"),postfix:new HarmonyMethod(typeof(OccludedLightingPlugin),"AddControl"));
        if(Options.instance)AddControl(Options.instance);
        var prefix=new HarmonyMethod(typeof(OccludedLightingPlugin),"AllowLegacy");
        foreach(string method in new[]{"Tick","ApplyShadowQuality","OnGameManagerLightUpdated"})
            hooks.Patch(AccessTools.Method(typeof(RFOptLegacyLighting),method),prefix:prefix);
        hooks.Patch(AccessTools.Method(typeof(RFOptInteriorLighting),"Tick"),prefix:prefix);
        foreach(string property in new[]{"SuppressNightVision","SuppressTimeOfDay"})
            hooks.Patch(AccessTools.PropertyGetter(typeof(RFOptLegacyLighting),property),
                prefix:new HarmonyMethod(typeof(OccludedLightingPlugin),"KeepNativeAtmosphere"));
        hooks.Patch(AccessTools.Method(typeof(RFOptLegacyLighting),"AddProfile"),
            prefix:new HarmonyMethod(typeof(OccludedLightingPlugin),"KeepGoggleProfile"));
        SceneManager.activeSceneChanged+=Changed;
    }
    static bool AllowLegacy(){
        var p=Instance;
        if(!p || !p.isActiveAndEnabled || !p.use.Value || !p.canSplit)return true;
        // On a graphics fallback the map owns its atmosphere, including native night vision.
        if(p.unsupported || p.failed)return false;
        if(p.waiting)return false;
        if(p.Rig!=null)return p.Rig.Stage==0;
        // The map's first RFOpt tick can precede StartGame and the author-atmosphere snapshot.
        bool nonGameplay;
        return p.sceneReady || !GameManager.instance || !GameManager.IsIngame(out nonGameplay) || nonGameplay;
    }
    static WorldSkylight Field(){return Instance && Instance.Rig!=null?Instance.Rig.WorldSky:null;}
    public static bool IsAdaptedStandard(Material material){
        var world=Field();return world!=null && world.IsAdaptedStandard(material);
    }
    static void BlockChanged(Renderer __instance){SlotChanged(__instance,-1);}
    static void SlotChanged(Renderer __instance,int __1){
        var world=Field();if(world!=null && world.Writing)return;
        MapLightScene.BlockChanged(__instance);if(world!=null)world.External(__instance,__1);
    }
    static void NewReceiver(Component __instance){
        var world=Field();if(world==null)return;
        foreach(var r in __instance.GetComponentsInChildren<Renderer>(true))world.Register(r);
    }
    static void NewBlocker(Destructible __instance){
        var world=Field();if(world==null || __instance.GetComponentInParent<Vehicle>())return;
        world.field.NewDestructible(__instance);
    }
    static void RemoveIntact(Destructible __instance){
        var world=Field();if(world==null || __instance.disableOnDeath==null)return;
        foreach(var part in __instance.disableOnDeath)world.field.ChangedGroup(part);
    }
    static void AddDebris(Destructible __instance){
        var world=Field();if(world==null || __instance.activateOnDeath==null)return;
        foreach(var part in __instance.activateOnDeath)world.field.ChangedGroup(part);
    }
    static bool KeepNativeAtmosphere(ref bool __result){
        if(AllowLegacy())return true;
        __result=false;return false;
    }
    static bool KeepGoggleProfile(PostProcessProfile p){
        var pp=PostProcessingManager.instance;
        // The legacy list is captured before deployment. The goggles' own volume
        // carries the stock green channel mix and is only active when switched on.
        return !Instance || !Instance.isActiveAndEnabled || !Instance.use.Value || !pp || !p ||
            p!=pp.nightVisionProfile || p==pp.ingameProfile || p==pp.menuProfile || p==pp.aoProfile;
    }
    // At this point the native level, time of day, minimap, physics and scene lights are ready.
    // The remaining portion of StartGame has no live locals and has not spawned the player or mode.
    static IEnumerable<CodeInstruction> GateBeforePlayer(IEnumerable<CodeInstruction> instructions,ILGenerator il){
        var code=new List<CodeInstruction>(instructions);var create=AccessTools.Method(typeof(GameManager),"InstantiatePlayerActor");
        Instance.canSplit=false;
        int cut=code.FindIndex(x=>x.Calls(create))-1;
        if(cut<1 || code[cut].opcode!=OpCodes.Ldarg_0 || code[cut].blocks.Count!=0){
            Instance.Logger.LogWarning("Unknown level-start layout, using native lighting");return code;
        }
        for(int i=cut;i<code.Count;i++)if(code[i].opcode.Name.StartsWith("ldloc") || code[i].opcode.Name.StartsWith("stloc")){
            Instance.Logger.LogWarning("Level-start continuation requires local state, using native lighting");return code;
        }
        Instance.canSplit=true;
        var resume=il.DefineLabel();var fresh=il.DefineLabel();var at=code[cut];
        var begin=new CodeInstruction(OpCodes.Ldarg_0);begin.labels.AddRange(at.labels);at.labels.Clear();at.labels.Add(resume);
        code.InsertRange(cut,new[]{begin,new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(OccludedLightingPlugin),"HoldGame")),
            new CodeInstruction(OpCodes.Brfalse,resume),new CodeInstruction(OpCodes.Ret)});
        code[0].labels.Add(fresh);
        code.InsertRange(0,new[]{new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(OccludedLightingPlugin),"ResumeGame")),
            new CodeInstruction(OpCodes.Brfalse,fresh),new CodeInstruction(OpCodes.Br,resume)});
        return code;
    }
    static bool ResumeGame(){return Instance && Instance.releasing;}
    static bool BeginGame(GameManager __instance){
        var p=Instance;if(!p || p.starting || p.releasing || !p.isActiveAndEnabled || !p.canSplit || !p.use.Value || p.unsupported)return true;
        if(p.waiting)return false;
        p.owner=SceneManager.GetActiveScene().handle;p.waiting=__instance;p.atGate=false;p.prepareFrame=Time.frameCount;
        p.savedScale=Time.timeScale;p.loadingLoop.Start();return false;
    }
    void Pump(){
        if(!waiting || Time.frameCount<=prepareFrame)return;
        if(!atGate){
            starting=true;
            try{AccessTools.Method(typeof(GameManager),"StartGame").Invoke(waiting,null);}
            catch(Exception e){
                var game=waiting;waiting=null;loadingLoop.Stop();
                if(atGate){Time.timeScale=savedScale;if(game)game.ingame=wasIngame;atGate=false;}
                RestoreCameras();failed=true;Logger.LogError("Native level setup failed before deployment: "+e);return;
            }finally{starting=false;}
        }
        if(atGate)LateUpdate();
    }
    static bool HoldGame(GameManager game){
        var p=Instance;if(!p || !p.starting || p.waiting!=game)return false;
        p.atGate=true;p.wasIngame=game.ingame;game.ingame=false;Time.timeScale=0;
        p.loadingTime=System.Diagnostics.Stopwatch.StartNew();
        foreach(var c in Camera.allCameras)if(c && c.enabled && c.gameObject.scene.handle==p.owner){p.hiddenCameras.Add(c);c.enabled=false;}
        return true;
    }
    void RestoreCameras(){foreach(var c in hiddenCameras)if(c)c.enabled=true;hiddenCameras.Clear();}
    void StartPrepared(bool apply){
        var gm=waiting;waiting=null;loadingLoop.Stop();RestoreCameras();if(!gm)return;
        if(!atGate){
            starting=true;try{AccessTools.Method(typeof(GameManager),"StartGame").Invoke(gm,null);}finally{starting=false;}return;
        }
        atGate=false;Time.timeScale=savedScale;gm.ingame=wasIngame;releasing=true;
        try{AccessTools.Method(typeof(GameManager),"StartGame").Invoke(gm,null);}
        finally{releasing=false;}
        sceneReady=true;
        if(apply && Rig!=null){
            var enter=System.Diagnostics.Stopwatch.StartNew();
            try{
                Rig.SyncNightVision();
                var fp=LocalPlayer.controller;var cam=fp?fp.fpCamera:null;
                if(cam && cam.cullingMask!=0){
                    Rig.Rooms.Tick(cam.transform.position,cam.farClipPlane);
                    Rig.Draws.BindFrozen(cam);
                }
            }catch(Exception e){ReturnToMap(e);return;}
            Logger.LogInfo("First gameplay view ready; lighting loading time "+(loadingTime.ElapsedMilliseconds+enter.ElapsedMilliseconds)+" ms");
        }
    }
    void Changed(Scene from,Scene to){
        if(waiting && owner!=to.handle){waiting=null;loadingLoop.Stop();if(atGate)Time.timeScale=savedScale;atGate=false;RestoreCameras();}
        sceneReady=false;failed=false;if(Rig!=null && owner!=to.handle)Close(false);
    }
    static void AddControl(Options __instance){
        var self=Instance;
        if(!self || !__instance.videoOptions || (self.ResponseSlider && self.ResponseSlider.transform.IsChildOf(__instance.transform)))return;
        var anchor=Array.Find(__instance.videoOptions.GetComponentsInChildren<OptionDropdown>(true),x=>(int)x.id==0);
        var template=Array.Find(__instance.GetComponentsInChildren<OptionSlider>(true),x=>x.id==OptionSlider.Id.Fov);
        if(!anchor || !template)return;
        self.ResponseSlider=LightingSlider(template,anchor.transform,"RFOpt Lighting Range and Count",50,100,1,out self.responseRow,out self.responseLabel);
        self.ResponseChanged(null,EventArgs.Empty);
        if(self.ResponseSlider)self.ResponseSlider.onValueChanged.AddListener(v=>self.Response.Value=Mathf.RoundToInt(v));
    }
    static Slider LightingSlider(OptionSlider template,Transform anchor,string name,int min,int max,int offset,out GameObject row,out Text label){
        row=UnityEngine.Object.Instantiate(template.gameObject,anchor.parent,false);
        row.name=name;
        row.transform.SetSiblingIndex(anchor.GetSiblingIndex()+offset);
        var stock=row.GetComponent<OptionSlider>();stock.enabled=false;UnityEngine.Object.Destroy(stock);
        var slider=row.GetComponentInChildren<Slider>(true);
        label=row.GetComponent<Text>();
        if(!label)label=Array.Find(row.GetComponentsInChildren<Text>(true),t=>!t.GetComponent<SliderLabel>());
        if(!slider || !label){UnityEngine.Object.Destroy(row);return null;}
        foreach(var old in row.GetComponentsInChildren<SliderLabel>(true)){
            old.enabled=false;var text=old.GetComponent<Text>();if(text && text!=label)text.text="";
        }
        slider.onValueChanged=new Slider.SliderEvent();
        slider.minValue=min;slider.maxValue=max;slider.wholeNumbers=true;
        row.SetActive(true);return slider;
    }
    void ResponseChanged(object sender,EventArgs args){
        if(ResponseSlider){ResponseSlider.SetValueWithoutNotify(Response.Value);responseLabel.text="Lighting Range & Count  "+Response.Value+"%"+(CullFixturesByView?"":" (fixtures: all)");}
        if(Rig!=null)Rig.SetResponse(Response.Value);
    }
    static string MissingGpuFeature(){
        if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Direct3D11)return "Direct3D 11";
        if(!SystemInfo.supportsAsyncGPUReadback)return "asynchronous GPU readback";
        if(SystemInfo.supportedRenderTargetCount<2 || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat) ||
           !SystemInfo.IsFormatSupported(UnityEngine.Experimental.Rendering.GraphicsFormat.R32G32B32A32_SFloat,
                                        UnityEngine.Experimental.Rendering.FormatUsage.ReadPixels))return "float surface sampling / readback";
        if(!SystemInfo.SupportsTextureFormat(TextureFormat.RGBA64) || !SystemInfo.SupportsTextureFormat(TextureFormat.R16) ||
           (SystemInfo.copyTextureSupport & UnityEngine.Rendering.CopyTextureSupport.Basic)==0)return "sky texture format / copy";
        return null;
    }
    Relight Open(Camera cam){
        Close(owner==SceneManager.GetActiveScene().handle);
        string missing=MissingGpuFeature();
        if(missing!=null){unsupported=true;Logger.LogWarning("Using map lighting: missing "+missing);return null;}
        if(!bundle){
            bundle=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(Info.Location),ShaderBundle));
            sky=bundle?bundle.LoadAsset<Shader>("OwnedSky"):null;
            sampler=bundle?bundle.LoadAsset<Shader>("RoomSurface"):null;
            packed=bundle?bundle.LoadAsset<Shader>("PackedDiffuse"):null;
            mapSurface=bundle?bundle.LoadAsset<Shader>("MapSurface"):null;
        }
        if(!skyShaders)skyShaders=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(Info.Location),"world-sky"));
        if(skyShaders && !ShapeGeometry)ShapeGeometry=skyShaders.LoadAsset<Shader>("FixtureGeometry");
        if(!skyShaders || !sky || !sky.isSupported || !sampler || !sampler.isSupported || !mapSurface || !mapSurface.isSupported){
            unsupported=true;Logger.LogWarning("Using map lighting: required shader unavailable");return null;
        }
        owner=SceneManager.GetActiveScene().handle;lastCamera=cam;
        var eye=cam?cam.transform.position:GameManager.instance.transform.position;
        Rig=new Relight(sky,sampler,packed,eye,cam?cam.farClipPlane:1000,Response.Value,trace);
        Rig.Rooms.walls.Use(bundle.LoadAsset<Shader>("VisibilityDepth"),bundle.LoadAsset<ComputeShader>("ReceiverDepth"));
        preparation=Rig.PrepareMap(mapSurface,skyShaders,msg=>Logger.LogInfo(msg));
        return Rig;
    }
    void Close(bool restoreScene){
        var task=preparation as IDisposable;preparation=null;if(task!=null)task.Dispose();
        if(Rig==null)return;
        Rig.Release(restoreScene);Rig=null;lastCamera=null;
    }
    void LateUpdate(){
        if(waiting){
            if(!atGate || Time.frameCount<=prepareFrame)return;
            bool ready=false;
            try{
                if(use.Value && (Rig!=null || Open(null)!=null)){
                    if(preparation!=null && preparation.MoveNext())return;
                    preparation=null;
                    Rig.SetResponse(Response.Value);Rig.Set(4);
                    int authored=MapLightScene.Current.InitializeNativeFixtures();
                    Rig.Rooms.PrimeMap();
                    Logger.LogInfo("Map lighting fixed before deployment: "+Rig.Rooms.EligibleLights+" eligible model lights, "+authored+" authored lights initialized");
                    ready=true;
                }
            }catch(Exception e){ReturnToMap(e);}
            loadingTime.Stop();StartPrepared(ready); 
        }
        bool menu;
        if(!use.Value || unsupported || !GameManager.instance || !GameManager.IsIngame(out menu) || menu){
            if(Rig!=null)Close(owner==SceneManager.GetActiveScene().handle);
            return;
        }
        if(failed || !sceneReady || Rig==null)return;
        var fp=LocalPlayer.controller;var cam=fp?fp.GetActiveCamera():null;
        if(!cam || !cam.isActiveAndEnabled)cam=Camera.main;
        if(!cam)return;
        try{
            if(cam!=lastCamera){Rig.ObserveCamera(cam);lastCamera=cam;}
            Rig.SyncNightVision();
            if(Rig.WorldSky!=null)Rig.WorldSky.Tick();
            var revision=Rig.Rooms.Revision;Rig.Rooms.Tick(cam.transform.position,cam.farClipPlane);
            if(revision!=Rig.Rooms.Revision)Rig.Draws.Refresh(Rig.Stage==4 && Rig.Rooms.Spatial);
        }catch(Exception e){ReturnToMap(e);}
    }
    void ReturnToMap(Exception error){
        failed=true;Logger.LogWarning("Restoring map lighting: "+error);Close(true);
    }
    void OnGUI(){
        if(!waiting)return;
        GUI.depth=-10000;var old=GUI.color;GUI.color=Color.black;GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
        GUI.color=Color.white;GUI.Box(new Rect((Screen.width-460)*.5f,(Screen.height-44)*.5f,460,44),"Preparing map lighting   "+(Rig==null?"map geometry":Rig.Rooms.Progress));GUI.color=old;
    }
    void OnApplicationQuit(){waiting=null;loadingLoop.Stop();if(atGate)Time.timeScale=savedScale;atGate=false;RestoreCameras();Close(false);}
    void OnDisable(){Close(owner==SceneManager.GetActiveScene().handle);if(waiting)StartPrepared(false);}
    void OnDestroy(){
        SceneManager.activeSceneChanged-=Changed;Close(owner==SceneManager.GetActiveScene().handle);
        Response.SettingChanged-=ResponseChanged;
        if(responseRow)UnityEngine.Object.Destroy(responseRow);
        if(hooks!=null)hooks.UnpatchSelf();
        if(bundle)bundle.Unload(false);if(skyShaders)skyShaders.Unload(false);Instance=null;
    }
}
