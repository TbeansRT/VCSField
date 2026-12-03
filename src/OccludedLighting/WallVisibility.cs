using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class WallVisibility : IDisposable {
    // A cell stores an upper bound on depth only when an opaque triangle fills the entire cell.
    // An uncertain edge, a doorway or a clear pixel stays at infinity.
    const int Width=128;
    const float Clear=1000000;
    readonly RoomMeshes meshes;
    readonly MeshGeometry geometry=new MeshGeometry();
    Shader shader;ComputeShader reduce;
    Material proof;
    RenderTexture target,samples;int width,height,sampleCount;
    readonly CommandBuffer commands=new CommandBuffer{name="RF opaque receiver visibility"};
    readonly List<Material> materials=new List<Material>();
    readonly Dictionary<Material,bool> opaque=new Dictionary<Material,bool>();
    struct Entry {internal Renderer renderer;internal MeshFilter filter;internal Mesh mesh;internal Material material;internal Bounds bounds;internal int slot,version,indexStart,indexCount,baseVertex;internal Matrix4x4 pose;}
    sealed class View {
        internal readonly List<Entry> entries=new List<Entry>();
        internal readonly float[][] depths=new float[8][];
        internal Matrix4x4 vp,view;internal float near;internal bool valid;internal int width,height,count,serial;internal bool pending;internal int outputW,outputH,msaa;internal Rect viewport;
        internal View(){for(int i=0;i<8;i++)depths[i]=new float[(Width>>i)*(Width>>i)];}
    }
    readonly Dictionary<Camera,View> views=new Dictionary<Camera,View>();
    readonly List<Entry> now=new List<Entry>();
    readonly Dictionary<Renderer,MeshFilter> filters=new Dictionary<Renderer,MeshFilter>();
    View current;readonly List<Camera> expired=new List<Camera>();

    internal int Certified,Reads,Rejected;int inFlight;bool disposed;
    internal int Token{get{return current==null?0:current.serial;}}
    internal WallVisibility(RoomMeshes world){meshes=world;}
    internal void Use(Shader value,ComputeShader resolve){
        var format=UnityEngine.Experimental.Rendering.GraphicsFormat.R32_SFloat;
        if(!value || !value.isSupported || !resolve || !SystemInfo.supportsComputeShaders ||
           !resolve.HasKernel("Single") || !resolve.HasKernel("Multi") ||
           !SystemInfo.IsFormatSupported(format,UnityEngine.Experimental.Rendering.FormatUsage.Render) ||
           !SystemInfo.IsFormatSupported(format,UnityEngine.Experimental.Rendering.FormatUsage.LoadStore) ||
           !SystemInfo.IsFormatSupported(format,UnityEngine.Experimental.Rendering.FormatUsage.ReadPixels)){
            shader=null;reduce=null;current=null;
            Debug.Log("[VCSField] Wall occlusion unavailable; keeping potentially visible lights");
            return;
        }
        shader=value;reduce=resolve;
    }
    readonly HashSet<Vector3Int> unsupportedSamples=new HashSet<Vector3Int>();
    bool MatchSamples(int w,int h,int n){
        if(!reduce || !SystemInfo.supportsComputeShaders || w<Width || h<Width || w>4096 || h>4096 || n<1 || n>8)return false;
        if(samples && width==w && height==h && sampleCount==n)return true;
        var d=new RenderTextureDescriptor(w,h,RenderTextureFormat.RFloat,0){msaaSamples=n,bindMS=n>1,sRGB=false};
        var key=new Vector3Int(w,h,n);
        if(unsupportedSamples.Contains(key))return false;
        if(SystemInfo.GetRenderTextureSupportedMSAASampleCount(d)!=n){unsupportedSamples.Add(key);return false;}
        if(samples)UnityEngine.Object.Destroy(samples);
        samples=new RenderTexture(d);if(!samples.Create()){UnityEngine.Object.Destroy(samples);samples=null;unsupportedSamples.Add(key);return false;}
        width=w;height=h;sampleCount=n;return true;
    }
    bool Solid(Material m){
        if(!m)return false;bool valid;
        if(!opaque.TryGetValue(m,out valid)){
            string name=m.shader?m.shader.name:"";
            valid=(name=="Standard" || name=="Standard (Specular setup)" || name=="Legacy Shaders/Diffuse" || name=="Standard_Culloff" ||
                name=="RFOpt/WorldStandard" || name=="RFOpt/WorldSpecular" || name=="RFOpt/WorldLambert") &&
                m.renderQueue<=2450 && m.GetTag("RenderType",false,"")=="Opaque" && !m.IsKeywordEnabled("_ALPHATEST_ON") &&
                (!m.HasProperty("_ZWrite") || m.GetFloat("_ZWrite")==1) &&
                (!m.HasProperty("_SrcBlend") || m.GetFloat("_SrcBlend")==1) && (!m.HasProperty("_DstBlend") || m.GetFloat("_DstBlend")==0) &&
                !m.IsKeywordEnabled("_ALPHABLEND_ON") && !m.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON") && (!m.HasProperty("_Mode") || m.GetFloat("_Mode")==0);
            opaque.Add(m,valid);
        }
        return valid;
    }
    // A newly arrived wall can only hide more lights. An existing proof stays valid
    // while every surface that actually contributed to it still draws the same triangles.
    bool StillCovered(View view){
        Renderer last=null;int start=0;
        foreach(var e in view.entries){
            var r=e.renderer;
            if(!r)return false;
            if(r!=last){
                if(!r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy || r.gameObject.layer!=0 ||
                    r.shadowCastingMode==ShadowCastingMode.ShadowsOnly || r.HasPropertyBlock() || !e.filter || e.filter.sharedMesh!=e.mesh ||
                    !r.localToWorldMatrix.Equals(e.pose) || !r.bounds.Equals(e.bounds) || geometry.Version(e.mesh)!=e.version)return false;
                r.GetSharedMaterials(materials);last=r;start=r.isPartOfStaticBatch?((MeshRenderer)r).subMeshStartIndex:0;
            }
            if(e.slot>=materials.Count || materials[e.slot]!=e.material || !Solid(e.material) || start+e.slot>=e.mesh.subMeshCount)return false;
            var sub=e.mesh.GetSubMesh(start+e.slot);
            if(sub.topology!=MeshTopology.Triangles || sub.indexStart!=e.indexStart || sub.indexCount!=e.indexCount || sub.baseVertex!=e.baseVertex)return false;
        }
        return true;
    }
    internal void Prepare(Camera c,UnityEngine.Plane[] planes){
        current=null;Certified=0;Rejected=0;
        if(!shader)return;
        try{PrepareDepth(c,planes);}
        catch(Exception e){current=null;shader=null;Debug.LogWarning("[VCSField] Wall occlusion disabled: "+e.Message);}
    }
    void PrepareDepth(Camera c,UnityEngine.Plane[] planes){
        if(!c || c.cameraType!=CameraType.Game || c.orthographic || c.stereoEnabled || (c.cullingMask&1)==0 ||
            c.layerCullDistances[0]>0)return;
        opaque.Clear();
        var eye=c.cameraToWorldMatrix.MultiplyPoint3x4(Vector3.zero);var view=c.worldToCameraMatrix;var vp=c.projectionMatrix*view;
        // The certificate relies on ordinary perspective w = positive view depth.
        var proj=c.projectionMatrix;if(Mathf.Abs(proj.m32+1)>.00001f || Mathf.Abs(proj.m33)+Mathf.Abs(proj.m30)+Mathf.Abs(proj.m31)>.00001f)return;
        if(c.cullingMatrix!=vp || GL.invertCulling || !SystemInfo.supportsAsyncGPUReadback)return;
        View v;if(!views.TryGetValue(c,out v)){
            expired.Clear();foreach(var item in views)if(!item.Key)expired.Add(item.Key);foreach(var key in expired)views.Remove(key);
            v=new View();views.Add(c,v);
        }
        geometry.Begin();
        var dst=c.targetTexture;
        int w=dst?dst.width:c.pixelWidth,h=dst?dst.height:c.pixelHeight,n=dst?dst.antiAliasing:c.allowMSAA?Mathf.Max(1,QualitySettings.antiAliasing):1;
        if(v.pending)return;
        bool full=(w*h<=512*512 || (v.vp.Equals(vp) && v.view.Equals(view))) && c.rect==new Rect(0,0,1,1) && !c.allowDynamicResolution && MatchSamples(w,h,n);
        if(v.valid && v.outputW==w && v.outputH==h && v.msaa==n && v.viewport==c.rect && v.width==(full?w:0) && v.height==(full?h:0) && v.count==(full?n:0) && v.vp.Equals(vp) && v.view.Equals(view) &&
            v.near==c.nearClipPlane && StillCovered(v)){current=v;Certified=v.entries.Count;return;}
        now.Clear();
        foreach(var r in meshes.Near(new Bounds(eye,Vector3.one*192))){
            if(!r || r.gameObject.layer!=0 || !r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff || r.shadowCastingMode==ShadowCastingMode.ShadowsOnly ||
                !(r is MeshRenderer) || r.HasPropertyBlock() || r.bounds.size.sqrMagnitude<9 || !GeometryUtility.TestPlanesAABB(planes,r.bounds))continue;
            MeshFilter f;if(!filters.TryGetValue(r,out f)){
                f=r.GetComponentInParent<LODGroup>()?null:r.GetComponent<MeshFilter>();filters.Add(r,f);
            }
            if(!f || !f.sharedMesh)continue;
            var pose=r.localToWorldMatrix;if(pose.determinant<=0)continue;
            r.GetSharedMaterials(materials);
            var mesh=f.sharedMesh;
            for(int i=0;i<materials.Count;i++)if(Solid(materials[i])){
                int sub=(r.isPartOfStaticBatch?((MeshRenderer)r).subMeshStartIndex:0)+i;if(sub>=mesh.subMeshCount)continue;
                var info=mesh.GetSubMesh(sub);if(info.topology!=MeshTopology.Triangles)continue;
                int version=geometry.Version(mesh);if(version<0)continue;
                now.Add(new Entry{renderer=r,filter=f,mesh=mesh,bounds=r.bounds,material=materials[i],slot=i,pose=pose,version=version,indexStart=info.indexStart,
                    indexCount=info.indexCount,baseVertex=info.baseVertex});
            }
        }
        Certified=now.Count;if(Certified==0){v.valid=false;return;}
        v.valid=false;
        if(!proof){proof=new Material(shader);target=new RenderTexture(Width,Width,0,RenderTextureFormat.RFloat,RenderTextureReadWrite.Linear);
            target.enableRandomWrite=true;if(!target.Create()){shader=null;Debug.LogWarning("[VCSField] Wall visibility target unavailable; keeping lights");return;}}
        commands.Clear();commands.SetRenderTarget(full?samples:target);commands.SetViewport(new Rect(0,0,full?w:Width,full?h:Width));
        commands.SetGlobalFloat("_RFProofSamples",full?1:0);
        commands.ClearRenderTarget(false,true,new Color(Clear,Clear,Clear,Clear));
        commands.SetGlobalVector("_RFProofEye",eye);commands.SetGlobalMatrix("_RFProofVP",vp);commands.SetGlobalMatrix("_RFProofView",view);
        commands.SetGlobalFloat("_RFProofNear",c.nearClipPlane+.04f);
        foreach(var e in now)commands.DrawRenderer(e.renderer,proof,e.slot,0);
        if(full){
            int kernel=reduce.FindKernel(n==1?"Single":"Multi");
            commands.SetComputeTextureParam(reduce,kernel,n==1?"_RFSingle":"_RFMulti",samples);
            commands.SetComputeTextureParam(reduce,kernel,"_RFCoarse",target);
            commands.SetComputeIntParams(reduce,"_RFSize",w,h);commands.SetComputeIntParam(reduce,"_RFSamples",n);
            commands.DispatchCompute(reduce,kernel,Width,Width,1);
        }
        v.entries.Clear();v.entries.AddRange(now);
        v.width=full?w:0;v.height=full?h:0;v.count=full?n:0;v.outputW=w;v.outputH=h;v.msaa=n;v.viewport=c.rect;
        v.vp=vp;v.view=view;v.near=c.nearClipPlane;
        if(!SystemInfo.supportsAsyncGPUReadback)return;
        Graphics.ExecuteCommandBuffer(commands);

        v.pending=true;inFlight++;
        try{AsyncGPUReadback.Request(target,0,request=>{
            v.pending=false;inFlight--;
            if(disposed){if(inFlight==0 && target)UnityEngine.Object.Destroy(target);return;}
            if(request.hasError){if(shader)Debug.LogWarning("[VCSField] Wall visibility readback failed; keeping lights");shader=null;current=null;return;}
            request.GetData<float>().CopyTo(v.depths[0]);
            BuildPyramid(v);v.serial=++Reads;v.valid=true;
        });}catch{v.pending=false;inFlight--;throw;}
    }
    static void BuildPyramid(View v){
        for(int level=1;level<8;level++){
            var raw=v.depths[level-1];var next=v.depths[level];int size=Width>>level,stride=size*2;
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){int i=2*(y*stride+x);
                next[y*size+x]=Mathf.Max(Mathf.Max(raw[i],raw[i+1]),Mathf.Max(raw[i+stride],raw[i+stride+1]));}
        }
    }
    static bool Covered(float[][] depths,int level,int x,int y,int x0,int x1,int y0,int y1,float z){
        int size=1<<level;
        if(x>x1 || y>y1 || x+size<=x0 || y+size<=y0)return true;
        if(depths[level][(y>>level)*(Width>>level)+(x>>level)]<z)return true;
        if(level==0 || (x>=x0 && y>=y0 && x+size-1<=x1 && y+size-1<=y1))return false;
        int half=size>>1;return Covered(depths,level-1,x,y,x0,x1,y0,y1,z) && Covered(depths,level-1,x+half,y,x0,x1,y0,y1,z) &&
            Covered(depths,level-1,x,y+half,x0,x1,y0,y1,z) && Covered(depths,level-1,x+half,y+half,x0,x1,y0,y1,z);
    }
    public bool Hidden(Bounds b){
        var v=current;if(v==null)return false;var p=b.center;var e=b.extents;var m=v.vp;
        var clip=m*new Vector4(p.x,p.y,p.z,1);
        float dz=Mathf.Abs(m.m30)*e.x+Mathf.Abs(m.m31)*e.y+Mathf.Abs(m.m32)*e.z;
        float near=clip.w-dz,far=clip.w+dz;if(near<=v.near+.1f)return false;
        float dx=Mathf.Abs(m.m00)*e.x+Mathf.Abs(m.m01)*e.y+Mathf.Abs(m.m02)*e.z;
        float dy=Mathf.Abs(m.m10)*e.x+Mathf.Abs(m.m11)*e.y+Mathf.Abs(m.m12)*e.z;
        float l=clip.x-dx,r=clip.x+dx,lo=clip.y-dy,hi=clip.y+dy;
        int x0=Mathf.Clamp(Mathf.FloorToInt((1+l/(l<0?near:far))*(Width/2)-.005f),0,Width-1);
        int x1=Mathf.Clamp(Mathf.FloorToInt((1+r/(r>0?near:far))*(Width/2)+.005f),0,Width-1);
        int y0=Mathf.Clamp(Mathf.FloorToInt((1-hi/(hi>0?near:far))*(Width/2)-.005f),0,Width-1);
        int y1=Mathf.Clamp(Mathf.FloorToInt((1-lo/(lo<0?near:far))*(Width/2)+.005f),0,Width-1);
        if(!Covered(v.depths,7,0,0,x0,x1,y0,y1,near-.075f))return false;
        Rejected++;return true;
    }
    public void Dispose(){disposed=true;geometry.Dispose();commands.Release();if(samples)UnityEngine.Object.Destroy(samples);if(inFlight==0 && target)UnityEngine.Object.Destroy(target);if(proof)UnityEngine.Object.Destroy(proof);}
}
