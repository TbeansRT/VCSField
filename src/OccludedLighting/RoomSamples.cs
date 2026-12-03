using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// Capture emissive surfaces in one atlas before scene cameras render.
internal sealed class RoomSamples : IDisposable
{
    const int Size=80, DetailSize=16;
    static readonly Vector3[] Directions={Vector3.right,Vector3.left,Vector3.forward,Vector3.back,Vector3.up,Vector3.down};
    struct Slot {
        public Renderer r; public Material original,copy; public Bounds bounds; public int index;
        public bool cutout; public float zoom; public Vector3 axis; public Patch head;
    }
    internal sealed class Patch {
        public Renderer renderer;
        public Material material;
        public Vector3 first, positionSum, normalSum;
        public Color flux;
        public float area, weight;
        public Patch next;
        public Vector3 Position { get { return positionSum/weight; } }
        public Vector3 Normal { get { return normalSum.normalized; } }
    }
    readonly RoomMeshes scene;
    readonly Shader shader;
    RenderTexture signal, geometry;
    RenderTargetIdentifier[] targets;
    readonly Dictionary<Material,Material> copies=new Dictionary<Material,Material>();
    readonly HashSet<Material> refreshed=new HashSet<Material>();
    readonly List<Slot> slots=new List<Slot>();
    readonly List<int> detailed=new List<int>();
    readonly List<Material> materials=new List<Material>();
    internal readonly List<Patch> patches=new List<Patch>();
    AsyncGPUReadbackRequest readColor, readGeometry;
    int firstFace;
    float radius;
    internal Vector3 Eye {get;private set;}
    internal int EmitterSlots {get;private set;}
    internal void Include(Renderer r){scene.Add(r);}
    internal RoomSamples(Shader s,RoomMeshes renderers){
        scene=renderers;shader=s;
    }
    void EnsureTargets(int width,int height){
        if(signal && signal.width>=width && signal.height>=height)return;
        if(signal){width=Math.Max(width,signal.width);height=Math.Max(height,signal.height);}
        if(signal){Object.Destroy(signal);Object.Destroy(geometry);}
        signal=new RenderTexture(width,height,24,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
        geometry=new RenderTexture(width,height,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
        if(!signal.Create() || !geometry.Create() || signal.format!=RenderTextureFormat.ARGBFloat || geometry.format!=RenderTextureFormat.ARGBFloat)
            throw new InvalidOperationException("Float room sampling targets unavailable");
        targets=new[]{new RenderTargetIdentifier(signal),new RenderTargetIdentifier(geometry)};
    }
    internal bool Sample(Vector3 eye,float distance){
        Eye=eye;slots.Clear();detailed.Clear();refreshed.Clear();patches.Clear();EmitterSlots=0;
        scene.Discover();
        radius=distance;
        foreach(var r in scene.World){
            if(!r || !r.enabled || !r.gameObject.activeInHierarchy || r.gameObject.layer!=0 || r.shadowCastingMode==ShadowCastingMode.ShadowsOnly)continue;
            var bounds=r.bounds;if(bounds.SqrDistance(eye)>radius*radius)continue;
            var delta=bounds.center-eye;
            r.GetSharedMaterials(materials);
            bool overrides=r.HasPropertyBlock();
            for(int i=0;i<materials.Count;i++){
                var m=materials[i];if(!m || !m.shader || !m.shader.isSupported)continue;
                bool emits=m.HasProperty("_EmissionColor") && m.IsKeywordEnabled("_EMISSION") && (overrides || m.GetColor("_EmissionColor").maxColorComponent>0);
                if(!emits)continue;
                Material copy;
                if(!copies.TryGetValue(m,out copy)){copy=new Material(shader);copies.Add(m,copy);}
                if(refreshed.Add(m)){
                    if(m.HasProperty("_MainTex")){
                        copy.mainTexture=m.GetTexture("_MainTex");copy.mainTextureScale=m.GetTextureScale("_MainTex");
                        copy.mainTextureOffset=m.GetTextureOffset("_MainTex");
                    }
                    copy.color=m.HasProperty("_Color")?m.GetColor("_Color"):Color.white;
                    if(m.HasProperty("_EmissionColor"))copy.SetColor("_EmissionColor",m.GetColor("_EmissionColor"));
                    if(m.HasProperty("_EmissionMap"))copy.SetTexture("_EmissionMap",m.GetTexture("_EmissionMap"));
                    if(m.HasProperty("_Cutoff"))copy.SetFloat("_Cutoff",m.GetFloat("_Cutoff"));
                }
                float zoom=0;
                if(bounds.extents.sqrMagnitude<delta.sqrMagnitude*.01f){
                    // A distant fitting gets its own tile before it becomes smaller than a cubemap texel.
                    zoom=Mathf.Max(.000001f,1.02f*bounds.extents.magnitude/Mathf.Sqrt(delta.sqrMagnitude-bounds.extents.sqrMagnitude));
                    detailed.Add(slots.Count);
                }
                slots.Add(new Slot{r=r,original=m,copy=copy,bounds=bounds,index=i,
                    cutout=m.IsKeywordEnabled("_ALPHATEST_ON"),zoom=zoom,axis=zoom>0?delta.normalized:Vector3.zero});
                EmitterSlots++;
            }
        }
        if(EmitterSlots==0)return true;
        firstFace=EmitterSlots==detailed.Count?6:0;
        int width=firstFace==6?Size:Size*6;
        int columns=width/DetailSize;
        int rows=(detailed.Count+columns-1)/columns;
        EnsureTargets(width,Size*(1+(rows*DetailSize+Size-1)/Size));
        var cmd=new CommandBuffer{name="RF room material sampling"};
        try{
            cmd.SetRenderTarget(targets,signal);
            cmd.ClearRenderTarget(true,true,Color.clear);
            for(int face=firstFace;face<6;face++)DrawFace(cmd,face);
            for(int i=0;i<detailed.Count;i++){
                int slot=detailed[i];var s=slots[slot];
                var view=new Rect(i%columns*DetailSize,Size+i/columns*DetailSize,DetailSize,DetailSize);
                Project(cmd,view,Eye,s.axis,s.zoom,radius,0);
                Draw(cmd,s,slot);
            }
            Graphics.ExecuteCommandBuffer(cmd);
        }finally{cmd.Release();}
        readColor=AsyncGPUReadback.Request(signal,0);readGeometry=AsyncGPUReadback.Request(geometry,0);
        // Unity's CPU-side Light components need this frame's samples before camera culling.
        readColor.WaitForCompletion();readGeometry.WaitForCompletion();
        if(readColor.hasError || readGeometry.hasError)return false;
        Consume();return true;
    }
    static void Project(CommandBuffer cmd,Rect view,Vector3 eye,Vector3 dir,float extent,float depth,int face){
        var right=Vector3.Cross(Mathf.Abs(dir.y)>.9f?Vector3.forward:Vector3.up,dir).normalized;
        cmd.SetViewport(view);cmd.SetGlobalVector("_RoomEye",eye);cmd.SetGlobalVector("_RoomForward",dir);
        cmd.SetGlobalVector("_RoomRight",right);cmd.SetGlobalVector("_RoomUp",Vector3.Cross(dir,right));
        cmd.SetGlobalFloat("_RoomFloor",face>=6?1:0);cmd.SetGlobalFloat("_RoomFace",face);
        cmd.SetGlobalFloat("_RoomExtent",extent);cmd.SetGlobalFloat("_RoomDepth",depth);
    }
    static void Draw(CommandBuffer cmd,Slot s,int i){
        cmd.SetGlobalFloat("_RoomID",i+1);cmd.SetGlobalFloat("_RoomCutout",s.cutout?1:0);cmd.DrawRenderer(s.r,s.copy,s.index,0);
    }
    void DrawFace(CommandBuffer cmd,int face){
        var dir=Directions[face];var up=Mathf.Abs(dir.y)>.9f?Vector3.forward:Vector3.up;var right=Vector3.Cross(up,dir);
        Project(cmd,new Rect((face-firstFace)*Size,0,Size,Size),Eye,dir,1,radius,face);
        for(int i=0;i<slots.Count;i++){
            var s=slots[i];if(s.zoom>0)continue;
            var delta=s.bounds.center-Eye;var ext=s.bounds.extents;
            float reach=Vector3.Dot(delta,dir)+Mathf.Abs(Vector3.Dot(ext,dir));
            if(reach<=0 || Mathf.Abs(Vector3.Dot(delta,up))-Mathf.Abs(Vector3.Dot(ext,up))>reach ||
                Mathf.Abs(Vector3.Dot(delta,right))-Mathf.Abs(Vector3.Dot(ext,right))>reach)continue;
            Draw(cmd,s,i);
        }
    }
    static Vector3 Normal(float code){
        int v=Mathf.RoundToInt(code);
        float x=(v%256)/127.5f-1,y=(v/256)/127.5f-1,z=1-Mathf.Abs(x)-Mathf.Abs(y);
        if(z<0){float old=x;x=(1-Mathf.Abs(y))*Mathf.Sign(old);y=(1-Mathf.Abs(old))*Mathf.Sign(y);}
        return new Vector3(x,y,z).normalized;
    }
    void Consume(){
        var values=readColor.GetData<Color>();var positions=readGeometry.GetData<Color>();
        for(int idx=0;idx<values.Length;idx++){
            var c=values[idx];int slot=(int)c.a-1;
            if(slot<0 || slot>=slots.Count)continue;
            c.a=0;var g=positions[idx];int code=Mathf.RoundToInt(g.a),face=code>>16;
            var offset=new Vector3(g.r,g.g,g.b);var n=Normal(code&65535);
            var p=Eye+offset;
            if(offset.sqrMagnitude>radius*radius)continue;
            var s=slots[slot];
            float depth=Vector3.Dot(offset,s.zoom>0?s.axis:Directions[face]);
            float pixel=2*depth*(s.zoom>0?s.zoom/DetailSize:1f/Size);
            float area=pixel*pixel/Mathf.Max(.15f,-Vector3.Dot(n,offset)/Mathf.Max(.05f,depth));
            if(s.zoom==0)area=Mathf.Min(area,.25f);
            float weight=area*Energy(c);
            if(weight<=0)continue;
            Patch hit=null;
            for(var group=s.head;group!=null;group=group.next){
                if((group.first-p).sqrMagnitude<6.25f && Vector3.Dot(group.Normal,n)>.66f){hit=group;break;}
            }
            if(hit==null){hit=new Patch{renderer=s.r,material=s.original,first=p,next=s.head};s.head=hit;slots[slot]=s;patches.Add(hit);}
            hit.positionSum+=p*weight;hit.normalSum+=n*weight;hit.area+=area;hit.flux+=c*area;hit.weight+=weight;
        }
    }
    internal static float Energy(Color c){return .2126f*c.r+.7152f*c.g+.0722f*c.b;}
    public void Dispose(){
        Object.Destroy(signal);Object.Destroy(geometry);
        foreach(var m in copies.Values)Object.Destroy(m);
    }
}
