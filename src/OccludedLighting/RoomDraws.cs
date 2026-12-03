using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

// Keep the engine's directional/base pass. Only legacy Lambert's unshadowed
// additional spot passes can share an evaluation without changing cast shadows.
internal sealed class RoomDraws : IDisposable {
    readonly Light sky,window;
    readonly List<Light> lamps;
    readonly Shader packed;
    readonly RoomMeshes scene;
    readonly RoomLighting rooms;
    readonly Dictionary<Material,Material> copies=new Dictionary<Material,Material>();
    sealed class Binding { public Renderer r; public Material[] before,after; }
    readonly List<Binding> bound=new List<Binding>();
    readonly UnityEngine.Plane[] planes=new UnityEngine.Plane[6];
    sealed class Scope {public Camera camera;public readonly List<bool> before=new List<bool>();}
    readonly List<Scope> stack=new List<Scope>();
    struct Masked {internal Light light;internal int mask;}
    readonly List<Masked> masked=new List<Masked>();
    int cameraFrame=-1;
    int depth;
    internal bool Enabled=true;
    bool active;
    internal bool ReferenceDrawing=false;
    internal int WorldLights,WorldShadows;
    internal int Rejected,Checked;
    internal int WallRejected;
    readonly Dictionary<Camera,float> retry=new Dictionary<Camera,float>();
    internal int Count {get{return bound.Count;}}
    internal RoomDraws(Shader shader,RoomMeshes renderers,Light outdoor,Light aperture,RoomLighting rooms){
        this.rooms=rooms;packed=shader;scene=renderers;sky=outdoor;window=aperture;lamps=rooms.MaterialSources;
        Camera.onPreCull+=Before;Camera.onPostRender+=After;
    }
    // A separating frustum plane excludes every possible receiver of a finite spotlight,
    // including characters, transparent surfaces and equipment created after scene load.
    bool Outside(Light l){
        if(l.type==LightType.Point)return !GeometryUtility.TestPlanesAABB(planes,InfluenceBounds(l));
        var p=l.transform.position;var axis=l.transform.forward;
        float angle=l.spotAngle*Mathf.Deg2Rad*.5f,co=Mathf.Cos(angle),si=Mathf.Sin(angle);
        foreach(var plane in planes){
            float cosine=Mathf.Clamp(Vector3.Dot(plane.normal,axis),-1,1);
            float extent=cosine>=co?1:Mathf.Max(0,cosine*co+Mathf.Sqrt(1-cosine*cosine)*si);
            if(plane.GetDistanceToPoint(p)+l.range*extent<-.04f)return true;
        }
        return false;
    }
    // If an opaque triangle covers every corner of a convex volume, it covers
    // every possible receiver inside, including newly spawned dynamic objects.
    // A positive sighting can be reused briefly. Hidden results are never reused.
    static bool BehindTriangle(Camera c,Bounds box){
        if(c.orthographic || c.layerCullSpherical || c.stereoEnabled)return false;
        var eye=c.transform.position;var center=box.center;var size=box.extents;
        if(box.Contains(eye))return false;
        MeshCollider face=null;int triangle=-1;
        for(int i=0;i<8;i++){
            var p=center+new Vector3((i&1)==0?-size.x:size.x,(i&2)==0?-size.y:size.y,(i&4)==0?-size.z:size.z);
            var dir=p-eye;float length=dir.magnitude;RaycastHit hit;
            if(length<.15f || !Physics.Raycast(eye,dir/length,out hit,length-.08f,1,QueryTriggerInteraction.Ignore) ||
                Vector3.Dot(hit.point-eye,c.transform.forward)<=c.nearClipPlane+.1f)return false;
            if(i!=0){if(hit.collider!=face || hit.triangleIndex!=triangle)return false;continue;}
            face=hit.collider as MeshCollider;triangle=hit.triangleIndex;
            if(!face || face.convex || triangle<0 || Vector3.Dot(hit.point-eye,c.transform.forward)<=c.nearClipPlane+.1f ||
                Vector3.Dot(hit.normal,dir)>=0 || (c.cullingMask&1)==0)return false;
            var r=face.GetComponent<MeshRenderer>();var f=face.GetComponent<MeshFilter>();
            if(!r || !f || !r.enabled || r.forceRenderingOff || r.shadowCastingMode==ShadowCastingMode.ShadowsOnly || r.isPartOfStaticBatch ||
                r.localToWorldMatrix.determinant<=0 || !f.sharedMesh || f.sharedMesh!=face.sharedMesh || f.sharedMesh.subMeshCount!=1 || r.HasPropertyBlock() ||
                r.GetComponentInParent<LODGroup>() || !r.sharedMaterial || r.sharedMaterial.shader.name!="Legacy Shaders/Diffuse")return false;
            if(c.layerCullDistances[0]>0 || c.useOcclusionCulling && r.allowOcclusionWhenDynamic && !r.gameObject.isStatic)return false;
        }
        return true;
    }
    static Bounds InfluenceBounds(Light l){
        var origin=l.transform.position;float range=l.range;
        if(l.type==LightType.Point)return new Bounds(origin,Vector3.one*(2*range+.1f));
        var dir=l.transform.forward;float half=l.spotAngle*Mathf.Deg2Rad*.5f;
        var co=Mathf.Cos(half);var si=Mathf.Sin(half);
        var min=origin;var max=origin;
        for(int axis=0;axis<3;axis++){
            float dot=dir[axis],side=Mathf.Sqrt(Mathf.Max(0,1-dot*dot))*si;
            min[axis]-=range*(-dot>=co?1:Mathf.Max(0,-dot*co+side));
            max[axis]+=range*(dot>=co?1:Mathf.Max(0,dot*co+side));
        }
        var bounds=new Bounds();bounds.SetMinMax(min,max);bounds.Expand(.1f);return bounds;
    }
    bool Hidden(Camera c,Light l){
        var box=InfluenceBounds(l);
        var step=box.extents;var min=box.min;
        for(int i=0;i<8;i++){
            var p=min+Vector3.Scale(step,new Vector3(.5f+(i&1),.5f+((i>>1)&1),.5f+((i>>2)&1)));
            var cell=new Bounds(p,step+Vector3.one*.025f);
            if(GeometryUtility.TestPlanesAABB(planes,cell) && !BehindTriangle(c,cell))return false;
        }
        return true;
    }
    void Before(Camera c){
        if(rooms.FrozenReady){
            if(c.cullingMask==0)return;
            RestoreNative();
            if(cameraFrame!=Time.frameCount){depth=0;cameraFrame=Time.frameCount;}
            if(depth==stack.Count)stack.Add(new Scope());
            stack[depth++].camera=c;BindFrozen(c,true);return;
        }
        if(!rooms.CullByView || !active || !Enabled || c.cameraType!=CameraType.Game)return;
        if(depth==0 && !lamps.Exists(l=>l.enabled))return;
        GeometryUtility.CalculateFrustumPlanes(c,planes);
        if(depth==stack.Count)stack.Add(new Scope());
        var scope=stack[depth++];scope.camera=c;scope.before.Clear();
        foreach(var l in lamps)scope.before.Add(l.enabled);
        var original=stack[0].before;
        float next;bool probe=!retry.TryGetValue(c,out next) || Time.unscaledTime>=next;
        bool wallHidden=false;
        for(int i=0;i<lamps.Count;i++)if(original[i]){
            bool cut=(c.cullingMask&lamps[i].cullingMask)==0 || Outside(lamps[i]);
            if(!cut && probe && Hidden(c,lamps[i])){cut=true;wallHidden=true;WallRejected++;}
            Checked++;if(cut)Rejected++;lamps[i].enabled=!cut;
        }
        if(probe && !wallHidden)retry[c]=Time.unscaledTime+.2f;
    }
    void RestoreNative(){
        foreach(var v in masked)if(v.light && v.light.cullingMask==0)v.light.cullingMask=v.mask;
        masked.Clear();
    }
    internal void BindFrozen(Camera c,bool rendering=false){
        if(rooms.CullByView)GeometryUtility.CalculateFrustumPlanes(c.cullingMatrix,planes);
        bool native=rooms.CullByView && rendering && active && Enabled && !ReferenceDrawing && !c.stereoEnabled && rooms.NativeFixtures.Count!=0;
        int count=rooms.BindCamera(c,planes,ReferenceDrawing,native);
        if(native){
            foreach(var light in rooms.NativeFixtures){
                if(!light || !light.isActiveAndEnabled || light.flare || (light.type!=LightType.Spot && light.type!=LightType.Point))continue;
                int mask=light.cullingMask;if((mask&c.cullingMask)==0)continue;
                var box=InfluenceBounds(light);
                if(GeometryUtility.TestPlanesAABB(planes,box) && !rooms.walls.Hidden(box))continue;
                // Mask this render only. Scripts keep control of enabled and activeSelf.
                masked.Add(new Masked{light=light,mask=mask});light.cullingMask=0;
            }
        }
        float next;if(rooms.CullByView && ReferenceDrawing && active && Enabled && (!retry.TryGetValue(c,out next) || Time.unscaledTime>=next)){
            bool hidden=false;
            foreach(var l in lamps)if(l.enabled && Hidden(c,l)){hidden=true;l.enabled=false;WallRejected++;count--;}
            if(!hidden)retry[c]=Time.unscaledTime+.2f;
        }
        if(LocalPlayer.controller && c==LocalPlayer.controller.GetActiveCamera()){WorldLights=count;WorldShadows=QualitySettings.shadows==ShadowQuality.Disable?0:count;}
    }
    void After(Camera c){
        if(depth==0 || stack[depth-1].camera!=c)return;
        if(rooms.FrozenReady){RestoreNative();if(--depth>0 && stack[depth-1].camera)BindFrozen(stack[depth-1].camera,true);return;}
        var before=stack[--depth].before;
        for(int j=0;j<before.Count;j++)if(lamps[j])lamps[j].enabled=before[j];
    }
    void Restore(){
        foreach(var s in bound)if(s.r){
            var now=s.r.sharedMaterials;bool changed=false;
            for(int i=0;i<Math.Min(now.Length,s.after.Length);i++)if(now[i]==s.after[i] && s.before[i]!=s.after[i]){now[i]=s.before[i];changed=true;}
            if(changed)s.r.sharedMaterials=now;
        }
        bound.Clear();
    }
    static Vector4 Pos(Light l){var p=l.transform.position;return new Vector4(p.x,p.y,p.z,l.enabled?1:0);}
    void Send(Light l,string pos,string color,string matrix){
        Shader.SetGlobalVector(pos,Pos(l));
        var c=l.color;if(QualitySettings.activeColorSpace==ColorSpace.Linear)c=c.linear;
        c*=l.intensity;c.a=Mathf.Tan(sky.spotAngle*Mathf.Deg2Rad*.5f)/Mathf.Tan(l.spotAngle*Mathf.Deg2Rad*.5f);
        Shader.SetGlobalVector(color,c);
        Shader.SetGlobalMatrix(matrix,sky.transform.localToWorldMatrix*Matrix4x4.Scale(Vector3.one*(sky.range/l.range))*l.transform.worldToLocalMatrix);
    }
    internal void Refresh(bool on){
        Restore();active=on;
        // Per-camera pooled lights use Unity's native material/shadow passes.
        if(rooms.FrozenReady)return;
        if(!on || !Enabled || !packed || !packed.isSupported || !sky.enabled || !window.enabled)return;
        Shader.SetGlobalVector("_RFOwner",Pos(sky));
        Send(window,"_RFLocalA","_RFColorA","_RFToOwnerA");Shader.SetGlobalVector("_RFLocalB",Vector4.zero);
        Shader.SetGlobalVector("_RFColorB",Vector4.zero);
        var origin=sky.transform.position;var dir=sky.transform.forward;float slope=Mathf.Tan(sky.spotAngle*Mathf.Deg2Rad*.5f);
        var region=new Bounds(window.transform.position,Vector3.one*(2*window.range));
        foreach(var r in scene.Near(region)){
            if(!r || !(r is MeshRenderer) || (!r.isPartOfStaticBatch && !r.gameObject.isStatic) ||
                r.gameObject.layer!=0 || !r.enabled || r.shadowCastingMode==ShadowCastingMode.ShadowsOnly)continue;
            Bounds b=r.bounds;
            if(b.SqrDistance(window.transform.position)>window.range*window.range)continue;
            var v=b.center-origin;float radius=b.extents.magnitude,z=Vector3.Dot(v,dir);
            if(v.magnitude+radius>=sky.range || (v-dir*z).magnitude+radius>=(z-radius)*slope)continue;
            if(r.GetComponentInParent<Actor>() || r.GetComponentInParent<Vehicle>() || r.HasPropertyBlock())continue;
            var old=r.sharedMaterials;Material[] set=null;
            for(int i=0;i<old.Length;i++){
                var m=old[i];if(!m || m.shader.name!="Legacy Shaders/Diffuse" || m.renderQueue!=2000)continue;
                Material replacement;
                if(!copies.TryGetValue(m,out replacement)){replacement=new Material(m);replacement.shader=packed;copies.Add(m,replacement);}
                replacement.CopyPropertiesFromMaterial(m);
                if(set==null)set=(Material[])old.Clone();set[i]=replacement;
            }
            if(set!=null){r.sharedMaterials=set;bound.Add(new Binding{r=r,before=old,after=set});}
        }
    }
    public void Dispose(){
        Camera.onPreCull-=Before;Camera.onPostRender-=After;
        RestoreNative();
        if(rooms.FrozenReady)depth=0;
        else while(depth>0)After(stack[depth-1].camera);
        Restore();foreach(var v in copies.Values)Object.Destroy(v);
    }
}
