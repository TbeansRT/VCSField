using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object=UnityEngine.Object;

internal sealed class WorldSkylight : IDisposable {
    sealed class Surface {internal Renderer r;internal LightProbeUsage usage;internal int mask=-1,revision;internal WindowSkylight.Sample daylight;internal Vector4[] coefficients,windowCoefficients;internal Vector3 center;internal bool movable,written,foliage;internal readonly Dictionary<int,MaterialPropertyBlock> original=new Dictionary<int,MaterialPropertyBlock>();}
    sealed class Swap {internal Material material;internal Shader before,after;internal int queue;internal string[] keywords;}
    sealed class Ground {internal Terrain terrain;internal Material before,after;}
    readonly Dictionary<Material,Swap> materials=new Dictionary<Material,Swap>();
    readonly HashSet<Material> examined=new HashSet<Material>();
    readonly HashSet<Material> leafMaterials=new HashSet<Material>();
    readonly Dictionary<Renderer,Surface> probes=new Dictionary<Renderer,Surface>();
    readonly List<Surface> moving=new List<Surface>();
    readonly Dictionary<int,List<Surface>> byBin=new Dictionary<int,List<Surface>>();
    readonly List<Ground> grounds=new List<Ground>();
    readonly HashSet<int> detailCameras=new HashSet<int>();
    readonly Shader grass,grassBillboard,detailMesh;
    readonly int detailLayers;
    readonly List<Material> scratch=new List<Material>();
    readonly HashSet<Renderer> registered=new HashSet<Renderer>();
    readonly MaterialPropertyBlock work=new MaterialPropertyBlock();
    readonly Shader standard,specular,lambert,maskedOverlay,terrain,diffuseTerrain;
    readonly Shader stockStandard=Shader.Find("Standard");
    readonly Color top,horizon,bottom;
    readonly Color[] axes=new Color[6];
    static readonly Vector3[] normals={Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};
    static readonly int[] shNames=Array.ConvertAll(new[]{"unity_SHAr","unity_SHAg","unity_SHAb","unity_SHBr","unity_SHBg","unity_SHBb","unity_SHC"},Shader.PropertyToID);
    readonly Vector4[][] skyCoefficients=new Vector4[1024][];
    internal readonly SkyVisibility field;
    internal bool Active{get;private set;}
    internal bool Writing{get;private set;}
    internal int TerrainCount{get{return grounds.Count;}}
    internal int Materials{get{return materials.Count;}}
    internal int ProbeCount{get{return probes.Count;}}
    internal bool IsAdaptedStandard(Material material){
        Swap swap;
        return material && material.shader==standard && materials.TryGetValue(material,out swap) &&
            swap.after==standard && swap.before==stockStandard && stockStandard;
    }
    internal Color Evaluate(Vector3 p,Vector3 n){
        p+=n*.16f;return Radiance(Mask(p,Vector3.zero),field.windows.At(p,n),n);
    }
    int Mask(Vector3 p,Vector3 offset){
        int result=0;p+=offset;
        for(int i=0;i<9;i++)if(field.Visible(p,i)>.5f)result|=1<<i;
        return result;
    }
    Color Radiance(int mask,WindowSkylight.Sample window,Vector3 normal,bool foliage=false){
        float total=0,seen=0;
        for(int i=0;i<9;i++){float d=Vector3.Dot(SkyVisibility.Directions[i],normal),w=foliage?Mathf.Abs(d):Mathf.Max(0,d);total+=w;if((mask&(1<<i))!=0)seen+=w;}
        float high=seen/Mathf.Max(.001f,total);
        float room=high<.999f?Mathf.Clamp01((window.At(normal)-high)/(1-high)):0;
        return Color.Lerp(horizon,normal.y>=0?top:bottom,Mathf.Abs(normal.y))*high +
            horizon*((1-high)*4*room/(1+3*room));
    }
    public WorldSkylight(MapLightScene map,List<MapWindow> windows,AssetBundle bundle,AmbientMode ambient,Color flat,Color sky,Color equator,Color ground,
                    float intensity,SphericalHarmonicsL2 author,Action<string> log){
        standard=bundle.LoadAsset<Shader>("WorldStandard");specular=bundle.LoadAsset<Shader>("WorldSpecular");lambert=bundle.LoadAsset<Shader>("WorldLambert");
        maskedOverlay=bundle.LoadAsset<Shader>("WorldMaskedOverlay");
        terrain=bundle.LoadAsset<Shader>("WorldTerrain");diffuseTerrain=bundle.LoadAsset<Shader>("WorldDiffuseTerrain");
        if(!standard || !standard.isSupported || !specular || !specular.isSupported || !lambert || !lambert.isSupported ||
           !terrain || !terrain.isSupported || !diffuseTerrain || !diffuseTerrain.isSupported)throw new InvalidOperationException("DX11 world sky shaders unavailable");
        var rgb=new Color[6];author.Evaluate(normals,rgb);
        if(ambient==AmbientMode.Skybox && (rgb[2].maxColorComponent>0 || rgb[3].maxColorComponent>0)){
            top=rgb[2];bottom=rgb[3];horizon=(rgb[0]+rgb[1]+rgb[4]+rgb[5])*.25f;
        }else if(ambient==AmbientMode.Flat){top=horizon=bottom=flat.linear;}
        else{float scale=ambient==AmbientMode.Skybox?intensity:1;top=sky.linear*scale;horizon=equator.linear*scale;bottom=ground.linear*scale;}
        field=new SkyVisibility(map,windows,log);
        foreach(var r in Object.FindObjectsOfType<Renderer>(true))Register(r);
        foreach(var t in Terrain.activeTerrains){
            var old=t.materialTemplate;string name=old && old.shader?old.shader.name:"Nature/Terrain/Standard";
            Shader shader=name=="Nature/Terrain/Standard"?terrain:name=="Nature/Terrain/Diffuse"?diffuseTerrain:null;
            if(!shader){log("World sky terrain uses custom material "+name);continue;}
            var copy=old?new Material(old):new Material(shader);copy.shader=shader;
            grounds.Add(new Ground{terrain=t,before=old,after=copy});
        }
        foreach(var t in Terrain.activeTerrains)if(t.terrainData && t.terrainData.detailPrototypes.Length>0)detailLayers|=1<<t.gameObject.layer;
        if(detailLayers!=0){
            grass=bundle.LoadAsset<Shader>("WorldGrass");grassBillboard=bundle.LoadAsset<Shader>("WorldGrassBillboard");
            detailMesh=bundle.LoadAsset<Shader>("WorldDetailMesh");
        }
        log("World sky receivers materials="+Materials+" probeRenderers="+ProbeCount+" movableReceivers="+moving.Count+" terrainTiles="+TerrainCount+" ambient="+ambient+" linearSky="+top+" linearHorizon="+horizon);
    }
    static bool LitCandidate(Material m){return m && m.shader && m.renderQueue<=2500 && m.shader.name.IndexOf("Unlit",StringComparison.OrdinalIgnoreCase)<0 && (m.HasProperty("_Color") || m.HasProperty("_MainTex"));}
    static bool StandardKeywords(Material m){
        foreach(string k in m.shaderKeywords)switch(k){
            case "_NORMALMAP":case "_METALLICGLOSSMAP":case "_SPECGLOSSMAP":case "_EMISSION":case "_ALPHATEST_ON":case "_DETAIL_MULX2":case "_PARALLAXMAP":case "INSTANCING_ON":break;
            default:return false;
        }
        return true;
    }
    void Inspect(Material m){
        if(!m || !examined.Add(m) || !m.shader || m.renderQueue>2500)return;
        string type=m.GetTag("RenderType",false),shaderName=m.shader.name;
        if(type=="TreeLeaf" || (type=="TransparentCutout" && shaderName.IndexOf("Unlit",StringComparison.OrdinalIgnoreCase)<0 &&
            (shaderName.IndexOf("leaf",StringComparison.OrdinalIgnoreCase)>=0 || shaderName.IndexOf("leaves",StringComparison.OrdinalIgnoreCase)>=0))){
            leafMaterials.Add(m);return;
        }
        Shader next=shaderName=="Legacy Shaders/Diffuse"?lambert:null;
        if(shaderName=="Standard" && StandardKeywords(m))next=standard;
        if(shaderName=="Standard (Specular setup)" && StandardKeywords(m))next=specular;
        if(shaderName=="Custom/StandardMaskedOverlay" && m.HasProperty("_OverlayMask") && m.HasProperty("_PBRMapDetail"))next=maskedOverlay;
        if(!next || !next.isSupported)return;
        RememberShader(m,next);
    }
    void RememberShader(Material m,Shader next){
        var s=new Swap{material=m,before=m.shader,after=next,queue=m.renderQueue==m.shader.renderQueue?-1:m.renderQueue,keywords=m.shaderKeywords};materials.Add(m,s);
        if(Active)SwapShader(s,true);
    }
    static void SwapShader(Swap s,bool on){
        if(!s.material || s.material.shader!=(on?s.before:s.after))return;
        s.material.shader=on?s.after:s.before;s.material.shaderKeywords=s.keywords;s.material.renderQueue=s.queue;
    }
    void BindDetails(Camera c){
        // Unity creates private detail materials when a camera first culls terrain.
        if(c && (c.cameraType!=CameraType.Game || (c.cullingMask&detailLayers)==0 || !detailCameras.Add(c.GetInstanceID())))return;
        foreach(var m in Resources.FindObjectsOfTypeAll<Material>()){
            if(!m || !m.shader || (m.hideFlags&HideFlags.DontSaveInBuild)==0)continue;
            string name=m.shader.name;
            Shader next=name=="Hidden/TerrainEngine/Details/WavingDoublePass"?grass:
                name=="Hidden/TerrainEngine/Details/BillboardWavingDoublePass"?grassBillboard:
                name=="Hidden/TerrainEngine/Details/Vertexlit"?detailMesh:null;
            if(!next || !next.isSupported)continue;
            Swap old;if(materials.TryGetValue(m,out old))SwapShader(old,true);else RememberShader(m,next);
        }
    }
    internal void Register(Renderer r){
        if(!r || (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) || r.gameObject.scene!=SceneManager.GetActiveScene() || !registered.Add(r))return;
        if(r.shadowCastingMode==ShadowCastingMode.ShadowsOnly)return;
        r.GetSharedMaterials(scratch);bool leaf=false,otherProbe=false;
        foreach(var m in scratch){
            Inspect(m);
            if(leafMaterials.Contains(m))leaf=true;
            else if(LitCandidate(m) && !materials.ContainsKey(m))otherProbe=true;
        }
        if(!leaf && !otherProbe)return;
        var s=new Surface{r=r,usage=r.lightProbeUsage,center=r.bounds.center,foliage=leaf && !otherProbe,
            movable=r is SkinnedMeshRenderer || r.GetComponentInParent<Actor>() || r.GetComponentInParent<Weapon>() || r.GetComponentInParent<Vehicle>() || r.GetComponentInParent<Rigidbody>() || r.GetComponentInParent<Animator>()};
        if(r.HasPropertyBlock()){
            Remember(s,-1);
            for(int i=0;i<scratch.Count;i++)Remember(s,i);
        }
        probes.Add(r,s);
        if(s.movable)moving.Add(s);
        else field.VisitBins(r.bounds,delegate(int id){
            List<Surface> list;if(!byBin.TryGetValue(id,out list)){list=new List<Surface>();byBin.Add(id,list);}list.Add(s);
        });
        if(Active)Update(s,true);
    }
    static void Read(Renderer r,MaterialPropertyBlock b,int index){if(index<0)r.GetPropertyBlock(b);else r.GetPropertyBlock(b,index);}
    static void Write(Renderer r,MaterialPropertyBlock b,int index){if(index<0)r.SetPropertyBlock(b);else r.SetPropertyBlock(b,index);}
    static void Remember(Surface s,int index){
        var b=new MaterialPropertyBlock();Read(s.r,b,index);if(b.isEmpty)s.original.Remove(index);else s.original[index]=b;
    }
    internal void External(Renderer r,int index){
        Surface s;if(Writing || !probes.TryGetValue(r,out s))return;
        Remember(s,index);if(Active && s.written && (index<0 || s.original.ContainsKey(index)))SetBlock(s,index);
    }
    void Coefficients(Surface s){
        int key=s.mask+(s.foliage?512:0);
        if(s.daylight.Empty && skyCoefficients[key]!=null){s.coefficients=skyCoefficients[key];return;}
        var cfs=s.daylight.Empty?(skyCoefficients[key]=new Vector4[7]):(s.windowCoefficients??(s.windowCoefficients=new Vector4[7]));
        for(int i=0;i<6;i++)axes[i]=Radiance(s.mask,s.daylight,normals[i],s.foliage);
        Color x=(axes[0]+axes[1])*.5f,y=(axes[2]+axes[3])*.5f,z=(axes[4]+axes[5])*.5f,constant=(x+y)*.5f;
        Color dx=(axes[0]-axes[1])*.5f,dy=(axes[2]-axes[3])*.5f,dz=(axes[4]-axes[5])*.5f;
        for(int c=0;c<3;c++){cfs[c]=new Vector4(dx[c],dy[c],dz[c],constant[c]);cfs[c+3]=new Vector4(0,0,z[c]-constant[c],0);}
        var last=(x-y)*.5f;cfs[6]=new Vector4(last.r,last.g,last.b,1);s.coefficients=cfs;
    }
    void SetBlock(Surface s,int index){
        Read(s.r,work,index);for(int i=0;i<7;i++)work.SetVector(shNames[i],s.coefficients[i]);
        Writing=true;try{Write(s.r,work,index);}finally{Writing=false;}
    }
    void Restore(Surface s){
        if(!s.written)return;
        if(s.r.lightProbeUsage==LightProbeUsage.CustomProvided)s.r.lightProbeUsage=s.usage;
        MaterialPropertyBlock original;s.original.TryGetValue(-1,out original);
        Writing=true;try{Write(s.r,original,-1);foreach(var o in s.original)if(o.Key>=0)Write(s.r,o.Value,o.Key);}finally{Writing=false;}
        s.written=false;
    }
    void Update(Surface s,bool force){
        if(!s.r || !s.r.enabled || !s.r.gameObject.activeInHierarchy){s.mask=-1;return;}
        var b=s.r.bounds;var p=b.center;
        int mask=Mask(p,Vector3.zero);var window=field.windows.At(p,Vector3.zero);
        // An unsupported material spanning both sides of a wall only gets directions
        // shared by the whole receiver. Known large surfaces sample in their base pass.
        // A canopy's trunk can reach below the terrain. Its root corners do not bound the light reaching its leaves.
        if(!s.foliage && b.size.sqrMagnitude>64){
            for(int i=0;i<8 && (mask!=0 || !window.Empty);i++){
                var corner=p+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                if(mask!=0)mask&=Mask(corner,Vector3.zero);
                if(!window.Empty)window.Intersect(field.windows.At(corner,Vector3.zero));
            }
        }
        s.center=p;if(!force && mask==s.mask && s.daylight.side==window.side && Mathf.Approximately(s.daylight.top,window.top))return;
        s.mask=mask;s.daylight=window;if(mask==0 && window.Empty){Restore(s);return;}
        Coefficients(s);s.r.lightProbeUsage=LightProbeUsage.CustomProvided;s.written=true;
        SetBlock(s,-1);foreach(var k in s.original.Keys)if(k>=0)SetBlock(s,k);
    }
    internal void State(bool on){
        if(on==Active)return;
        Active=on;field.Enable(on);
        Shader.SetGlobalVector("_RFWorldTop",top);Shader.SetGlobalVector("_RFWorldHorizon",horizon);Shader.SetGlobalVector("_RFWorldBottom",bottom);
        foreach(var s in materials.Values)SwapShader(s,on);
        foreach(var g in grounds)if(g.terrain && g.terrain.materialTemplate==(on?g.before:g.after))g.terrain.materialTemplate=on?g.after:g.before;
        if(detailLayers!=0){
            if(on){BindDetails(null);Camera.onPreRender+=BindDetails;}
            else{Camera.onPreRender-=BindDetails;detailCameras.Clear();}
        }
        foreach(var s in probes.Values){
            if(!s.r)continue;
            if(on){s.usage=s.r.lightProbeUsage;Update(s,true);}
            else Restore(s);
        }
    }
    internal void Tick(){
        if(!Active)return;int last=field.Revision;field.Changes();
        if(field.Revision!=last)foreach(int id in field.ChangedBins){
            List<Surface> list;if(!byBin.TryGetValue(id,out list))continue;
            foreach(var s in list)if(s.revision!=field.Revision){s.revision=field.Revision;Update(s,false);}
        }
        foreach(var s in moving)if(s.r && s.r.enabled && s.r.gameObject.activeInHierarchy && (field.Revision!=last || s.mask<0 || !s.r.bounds.center.Equals(s.center)))Update(s,false);
    }
    public void Dispose(){State(false);field.Dispose();foreach(var g in grounds)if(g.after)Object.Destroy(g.after);}
}
