using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Fit the outside dimensions of the highest-detail assembly. Holes, duplicate
// vertices and a non-emitting casing are all common in workshop meshes.
internal sealed class ModelLampShape : IDisposable {
    const int Triangles=128, Width=Triangles*3;
    readonly Material reader;
    readonly RenderTexture target;
    readonly Texture2D pixels;
    readonly Dictionary<Mesh,Dictionary<int,Vector3[]>> copies=new Dictionary<Mesh,Dictionary<int,Vector3[]>>();
    readonly Dictionary<Mesh,Dictionary<Vector3,int>> singleMeshLimits=new Dictionary<Mesh,Dictionary<Vector3,int>>();
    readonly List<Vector3> points=new List<Vector3>();
    readonly List<KeyValuePair<Vector3,float>> planes=new List<KeyValuePair<Vector3,float>>();
    static readonly Vector3[] directions=Directions();
    readonly float[] widths=new float[directions.Length];
    static Vector3[] Directions(){
        var list=new List<Vector3>();
        for(int x=-2;x<=2;x++)for(int y=-2;y<=2;y++)for(int z=0;z<=2;z++){
            if(Math.Max(Math.Max(Math.Abs(x),Math.Abs(y)),z)!=2 || (z==0 && (y<0 || (y==0 && x<0))))continue;
            list.Add(new Vector3(x,y,z).normalized);
        }
        return list.ToArray();
    }
    internal ModelLampShape(Shader shader){
        if(!shader || !shader.isSupported)return;
        reader=new Material(shader);
        target=RenderTexture.GetTemporary(Width,1,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
        pixels=new Texture2D(Width,1,TextureFormat.RGBAFloat,false,true);
    }
    Vector3[] Read(Mesh mesh,int sub){
        Dictionary<int,Vector3[]> subs;
        if(!copies.TryGetValue(mesh,out subs)){subs=new Dictionary<int,Vector3[]>();copies.Add(mesh,subs);}
        Vector3[] saved;if(subs.TryGetValue(sub,out saved))return saved;
        var old=RenderTexture.active;var cb=new CommandBuffer();
        try{
            int faces=(int)(mesh.GetIndexCount(sub)/3);
            reader.SetInt("_RFShapeStride",Math.Max(1,(faces+Triangles-1)/Triangles));
            cb.SetRenderTarget(target);cb.ClearRenderTarget(false,true,Color.clear);cb.DrawMesh(mesh,Matrix4x4.identity,reader,sub,0);
            Graphics.ExecuteCommandBuffer(cb);RenderTexture.active=target;
            pixels.ReadPixels(new Rect(0,0,Width,1),0,0,false);
            var colors=pixels.GetRawTextureData<Color>();int count=0;
            while(count<Width && colors[count].a>.5f)count++;
            saved=new Vector3[count];for(int i=0;i<count;i++)saved[i]=new Vector3(colors[i].r,colors[i].g,colors[i].b);
            subs.Add(sub,saved);return saved;
        }finally{RenderTexture.active=old;cb.Release();}
    }
    internal int Limit(Transform owner,Func<Renderer,Transform> modelOf){
        if(!reader)return 1;
        var lower=new HashSet<Renderer>();var primary=new HashSet<Renderer>();
        foreach(var lod in owner.GetComponentsInChildren<LODGroup>(true)){
            bool first=true;foreach(var level in lod.GetLODs()){
                var set=first?primary:lower;
                foreach(var r in level.renderers)if(r){set.Add(r);first=false;}
            }
        }
        lower.ExceptWith(primary);points.Clear();planes.Clear();
        var local=Matrix4x4.Rotate(Quaternion.Inverse(owner.rotation))*Matrix4x4.Translate(-owner.position);
        var parts=Array.FindAll(owner.GetComponentsInChildren<MeshRenderer>(true),r=>!lower.Contains(r) && modelOf(r)==owner);
        Dictionary<Vector3,int> shared=null;var scales=Vector3.zero;
        if(parts.Length==1 && !parts[0].isPartOfStaticBatch){
            var f=parts[0].GetComponent<MeshFilter>();var m=parts[0].localToWorldMatrix;
            Vector3 x=m.GetColumn(0),y=m.GetColumn(1),z=m.GetColumn(2);
            if(f && f.sharedMesh && Mathf.Abs(Vector3.Dot(x.normalized,y.normalized))+Mathf.Abs(Vector3.Dot(y.normalized,z.normalized))+Mathf.Abs(Vector3.Dot(z.normalized,x.normalized))<.0001f){
                scales=new Vector3(x.magnitude,y.magnitude,z.magnitude);
                if(!singleMeshLimits.TryGetValue(f.sharedMesh,out shared)){shared=new Dictionary<Vector3,int>();singleMeshLimits.Add(f.sharedMesh,shared);}
                int cap;if(shared.TryGetValue(scales,out cap))return cap;
            }
        }
        foreach(var r in parts){
            var f=r.GetComponent<MeshFilter>();if(!f || !f.sharedMesh)continue;
            var mesh=f.sharedMesh;int start=r.isPartOfStaticBatch?r.subMeshStartIndex:0;
            int end=r.isPartOfStaticBatch?Math.Min(mesh.subMeshCount,start+r.sharedMaterials.Length):mesh.subMeshCount;
            var transform=local*r.localToWorldMatrix;
            for(int sub=start;sub<end;sub++){
                if(mesh.GetTopology(sub)!=MeshTopology.Triangles || mesh.GetIndexCount(sub)==0)continue;
                var vertices=Read(mesh,sub);if(vertices.Length==0 || vertices.Length%3!=0)return 1;
                int begin=points.Count;
                foreach(var p in vertices)points.Add(transform.MultiplyPoint3x4(p));
                for(int j=begin;j<points.Count;j+=3){
                    var n=Vector3.Cross(points[j+1]-points[j],points[j+2]-points[j]);float area=n.magnitude;
                    if(area>1e-10f)planes.Add(new KeyValuePair<Vector3,float>(n/area,area));
                }
            }
        }
        int limit=Classify();if(shared!=null)shared[scales]=limit;return limit;
    }
    int Classify(){
        if(planes.Count==0)return 1;
        for(int i=0;i<widths.Length;i++)widths[i]=HalfWidth(directions[i]);
        float lo=Mathf.Min(widths),hi=Mathf.Max(widths);
        if(lo>=hi*.92f)return 1; // Sphere, including low-poly spheres.
        var axes=new List<Vector3>{Vector3.right,Vector3.up,Vector3.forward};
        planes.Sort((a,b)=>b.Value.CompareTo(a.Value));
        foreach(var plane in planes){
            if(axes.Count==15)break;
            bool found=false;foreach(var a in axes)if(Mathf.Abs(Vector3.Dot(a,plane.Key))>.999f){found=true;break;}
            if(!found)axes.Add(plane.Key);
        }
        foreach(var axis in axes)if(Cylinder(axis))return 1;
        // An open tube can supply side normals without a cap normal.
        for(int i=3;i<axes.Count;i++)for(int j=3;j<i;j++){
            var cross=Vector3.Cross(axes[i],axes[j]);if(cross.sqrMagnitude>.04f && Cylinder(cross.normalized))return 1;
        }
        return 2;
    }
    float HalfWidth(Vector3 d){
        float lo=float.PositiveInfinity,hi=float.NegativeInfinity;
        foreach(var p in points){float v=Vector3.Dot(p,d);if(v<lo)lo=v;if(v>hi)hi=v;}
        return (hi-lo)*.5f;
    }
    bool Cylinder(Vector3 axis){
        var u=Vector3.Cross(axis,Mathf.Abs(axis.y)<.8f?Vector3.up:Vector3.right).normalized;
        var v=Vector3.Cross(axis,u);
        float r=HalfWidth(u),h=HalfWidth(axis);if(r<=.00001f)return false;
        for(int i=1;i<8;i++){
            float a=i*Mathf.PI/8f;
            if(Mathf.Abs(HalfWidth(Mathf.Cos(a)*u+Mathf.Sin(a)*v)-r)>.085f*r)return false;
        }
        for(int i=0;i<widths.Length;i++){
            float c=Mathf.Clamp01(Mathf.Abs(Vector3.Dot(axis,directions[i])));
            float w=h*c+r*Mathf.Sqrt(1-c*c);
            if(Mathf.Abs(widths[i]-w)>.085f*w)return false;
        }
        return true;
    }
    internal static int SecondFacePriority(Vector3 a,Vector3 na,float areaA,Vector3 b,Vector3 nb,float areaB){
        var delta=a-b;
        float radii=(Mathf.Sqrt(areaA)+Mathf.Sqrt(areaB))*.5642f;
        // Opposing patches of a thin diffuser can overlap when seen from the front.
        if(Vector3.Dot(na,nb)<-.85f && delta.sqrMagnitude<=radii*radii &&
            Vector3.Dot(delta,na)>=-.02f && Vector3.Dot(delta,nb)<=.02f)return 2;
        float separate=Mathf.Max(.10f,radii*.5f);
        return delta.sqrMagnitude>separate*separate?1:0;
    }
    public void Dispose(){
        if(target)RenderTexture.ReleaseTemporary(target);
        if(pixels)UnityEngine.Object.Destroy(pixels);
        if(reader)UnityEngine.Object.Destroy(reader);
    }
}
