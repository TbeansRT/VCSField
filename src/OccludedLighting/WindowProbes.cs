using System;
using System.Collections.Generic;
using UnityEngine;

// Integrate diffuse radiance during loading. Neighbouring samples may blend only
// while the path to the receiver stays on their side of nearby walls and floors.
internal sealed partial class WindowSkylight {
    internal struct Sample {
        internal Vector4 side;internal float top;
        internal bool Empty{get{return side==Vector4.zero && top==0;}}
        internal float At(Vector3 n){
            return n.x*n.x*(n.x>=0?side.x:side.y)+n.z*n.z*(n.z>=0?side.z:side.w)+Mathf.Max(0,n.y)*Mathf.Max(0,n.y)*top;
        }
        internal void Intersect(Sample other){
            side=Vector4.Min(side,other.side);top=Mathf.Min(top,other.top);
        }
    }
    internal readonly byte[][] volume=new byte[3][];
    readonly Texture3D[] textures=new Texture3D[3];
    readonly List<int> active=new List<int>();
    static readonly Vector3[] axes={Vector3.right,Vector3.up,Vector3.forward,Vector3.left,Vector3.down,Vector3.back};
    readonly int[] probeIds=new int[680];
    const int UpperSamples=40, ApertureSamples=12;
    static readonly float minUpperY=Mathf.Sin(28*Mathf.Deg2Rad);
    readonly Vector3[,] upperDirs=new Vector3[8,UpperSamples];
    readonly Vector3[] upperRay=new Vector3[4096];
    readonly float[] upperWeight=new float[4096];
    readonly int[] upperOwner=new int[4096];
    readonly Sample[] sums=new Sample[72];
    List<MapWindow> portals;int[] hints;
    Vector3 origin;Vector3Int grid;float spacing;
    internal int ProbeCount{get{return active.Count;}}
    int Index(int x,int y,int z){return (z*grid.y+y)*grid.x+x;}
    Vector3 Position(int i){return origin+new Vector3(i%grid.x,(i/grid.x)%grid.y,i/(grid.x*grid.y))*spacing;}
    void PlaceProbes(List<MapWindow> openings){
        var size=coverage.size;
        spacing=Mathf.Max(1.35f,Mathf.Pow(size.x*size.y*size.z/640000f,1f/3f),Mathf.Max(size.x,Mathf.Max(size.y,size.z))/240f);
        grid=Vector3Int.CeilToInt(size/spacing)+Vector3Int.one*3;
        origin=coverage.min-Vector3.one*spacing;
        int count=grid.x*grid.y*grid.z;for(int k=0;k<3;k++)volume[k]=new byte[count*4];
        portals=openings;hints=new int[count];var scores=new float[count];
        for(int j=0;j<openings.Count;j++){
            var w=openings[j];MarkProbes(w.anchor,j,scores);
            if(w.outward.sqrMagnitude>.5f && coverage.Contains(w.position))MarkProbes(w.position,j,scores);
        }
        for(int phase=0;phase<8;phase++)for(int j=0;j<UpperSamples;j++){
            float h=minUpperY+(1-minUpperY)*(j+.5f)/UpperSamples;
            float az=j*2.39996323f+phase*.785398f,r=Mathf.Sqrt(1-h*h);
            upperDirs[phase,j]=new Vector3(r*Mathf.Cos(az),h,r*Mathf.Sin(az));
        }
    }
    void MarkProbes(Vector3 point,int hint,float[] scores){
        var half=new Vector3(8,5,8);
        var lo=Vector3Int.Max(Vector3Int.zero,Vector3Int.FloorToInt((point-half-origin)/spacing));
        var hi=Vector3Int.Min(grid-Vector3Int.one,Vector3Int.CeilToInt((point+half-origin)/spacing));
        for(int z=lo.z;z<=hi.z;z++)for(int y=lo.y;y<=hi.y;y++)for(int x=lo.x;x<=hi.x;x++){
            int i=Index(x,y,z);
            if(volume[2][i*4+3]==0){active.Add(i);volume[2][i*4+3]=255;}
            var w=portals[hint];
            if(w.outward.sqrMagnitude>.5f){
                float score=(Position(i)-w.position).sqrMagnitude;
                if(hints[i]==0 || score<scores[i]){scores[i]=score;hints[i]=hint+1;}
            }
        }
    }
    static byte Encode(float a){return (byte)Mathf.RoundToInt(255*Mathf.Sqrt(Mathf.Clamp01(a)));}
    static float Decode(byte a){return a*a*(1f/(255*255));}
    Sample LowerSky(int i){
        var local=Position(i)-coverage.center;
        var coeff=new Vector4();float sky=0;
        for(int k=0;k<Count;k++){
            float x=Vector3.Dot(local,across[k])/pitch+width*.5f-.5f,y=Vector3.Dot(local,up[k])/pitch+height*.5f-.5f;
            int ix=(int)x,iy=(int)y;if(ix<0 || iy<0 || ix>=width-1 || iy>=height-1)continue;
            int j=iy*width+ix;var a=depths[k];var dir=directions[k];
            float threshold=(.5f+Vector3.Dot(local,dir)*.5f/reach)*65535;
            float bx=x-ix,by=y-iy;
            float visible=Mathf.Lerp(Mathf.Lerp(a[j]<=threshold?1:0,a[j+1]<=threshold?1:0,bx),
                Mathf.Lerp(a[j+width]<=threshold?1:0,a[j+width+1]<=threshold?1:0,bx),by);
            if(visible<=0)continue;
            coeff.x+=Mathf.Max(0,dir.x)*visible;coeff.y+=Mathf.Max(0,-dir.x)*visible;
            coeff.z+=Mathf.Max(0,dir.z)*visible;coeff.w+=Mathf.Max(0,-dir.z)*visible;
            sky+=dir.y*visible;
        }
        return new Sample{side=coeff*Weight,top=sky*Weight};
    }
    void Solve(BakeRays batch){
        int count=0;
        foreach(int i in active){
            var p=Position(i);int phase=(i^(i>>7)^(i>>13))&7;probeIds[count]=i;sums[count]=LowerSky(i);
            Vector3 axis=Vector3.up,tangent=Vector3.right,bitangent=Vector3.forward;float cos=1;
            if(hints[i]!=0){
                var to=portals[hints[i]-1].position-p;float distance=to.magnitude;
                if(distance>.12f){
                    axis=to/distance;cos=distance/Mathf.Sqrt(distance*distance+2.25f);
                    if(axis.y+Mathf.Sqrt(1-cos*cos)<=minUpperY || cos>.9998f)cos=1;
                    else{tangent=Vector3.Cross(axis,Mathf.Abs(axis.y)>.95f?Vector3.right:Vector3.up).normalized;bitangent=Vector3.Cross(axis,tangent);}
                }
            }
            int cone=cos<1?ApertureSamples:0;
            for(int j=0;j<UpperSamples+cone;j++){
                Vector3 d;
                if(j<UpperSamples)d=upperDirs[phase,j];
                else{
                    int sample=j-UpperSamples;float z=1-(1-cos)*(sample+.5f)/cone,r=Mathf.Sqrt(1-z*z),angle=sample*2.39996323f+phase*.785398f;
                    d=axis*z+(tangent*Mathf.Cos(angle)+bitangent*Mathf.Sin(angle))*r;if(d.y<minUpperY)continue;
                }
                int id=batch.Count;upperOwner[id]=count;upperRay[id]=d;
                float density=UpperSamples/(1-minUpperY);
                if(cone>0 && Vector3.Dot(axis,d)>=cos-.000001f)density+=cone/(1-cos);
                upperWeight[id]=2/density;batch.Both(p,p+d*(2*reach));
            }
            if(++count==sums.Length){FinishSolve(count,batch);count=0;}
        }
        if(count!=0)FinishSolve(count,batch);
    }
    void FinishSolve(int count,BakeRays batch){
        bool back=Physics.queriesHitBackfaces;
        try{Physics.queriesHitBackfaces=true;batch.RunOpen();}finally{Physics.queriesHitBackfaces=back;}
        for(int j=0;j<batch.Count;j++)if(batch.Open(j)){
            int q=upperOwner[j];var d=upperRay[j]*upperWeight[j];
            sums[q].side+=new Vector4(Mathf.Max(0,d.x),Mathf.Max(0,-d.x),Mathf.Max(0,d.z),Mathf.Max(0,-d.z));sums[q].top+=d.y;
        }
        for(int q=0;q<count;q++){
            int idx=probeIds[q]*4;var energy=sums[q];
            for(int k=0;k<4;k++)volume[0][idx+k]=Encode(energy.side[k]);
            volume[1][idx+3]=Encode(energy.top);
        }
        batch.Count=0;
    }
    void BakeProbes(BakeRays batch){
        Solve(batch);
        int count=0;
        foreach(int i in active){
            var p=Position(i);probeIds[count++]=i;
            for(int a=0;a<6;a++)batch.Segment(p,p+axes[a]*(3*spacing));
            if(count==probeIds.Length){ReadClearance(batch,count);count=0;}
        }
        if(count>0)ReadClearance(batch,count);
    }
    void ReadClearance(BakeRays batch,int count){
        bool back=Physics.queriesHitBackfaces;
        try{Physics.queriesHitBackfaces=true;batch.Run();}finally{Physics.queriesHitBackfaces=back;}
        for(int i=0;i<count;i++)for(int a=0;a<6;a++){
            float dist=batch.Hit(i*6+a).distance;
            byte val=dist<=0?(byte)255:(byte)Mathf.Clamp(Mathf.RoundToInt(dist/(3*spacing)*255),1,254);
            volume[1+a/3][probeIds[i]*4+a%3]=val;
        }
        batch.Count=0;
    }
    internal void Upload(){
        // Cache I/O and the bake have finished. Runtime sampling needs only the final volume.
        Array.Clear(depths,0,depths.Length);
        portals=null;hints=null;
        Shader.SetGlobalVector("_RFWindowOrigin",Vector4.zero);
        if(ProbeCount!=0){
            if(!SystemInfo.supports3DTextures || Mathf.Max(grid.x,Mathf.Max(grid.y,grid.z))>SystemInfo.maxTexture3DSize ||
               !SystemInfo.IsFormatSupported(UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm,
                                            UnityEngine.Experimental.Rendering.FormatUsage.Sample))
                throw new NotSupportedException("Window skylight volume unavailable");
            string[] names={"_RFWindowSides","_RFWindowPositive","_RFWindowNegative"};
            for(int i=0;i<3;i++){
                textures[i]=new Texture3D(grid.x,grid.y,grid.z,UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm,UnityEngine.Experimental.Rendering.TextureCreationFlags.None){name=names[i],filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                textures[i].SetPixelData(volume[i],0);textures[i].Apply(false,true);
                Shader.SetGlobalTexture(names[i],textures[i]);
            }
            Vector4 v=origin;v.w=1/spacing;Shader.SetGlobalVector("_RFWindowOrigin",v);
            Shader.SetGlobalVector("_RFWindowGrid",new Vector4(grid.x,grid.y,grid.z,0));
        }
    }
    internal Sample At(Vector3 p,Vector3 normal){
        var result=new Sample();if(active.Count==0)return result;
        var g=(p-origin)/spacing;var cell=Vector3Int.FloorToInt(g);
        if(cell.x<0 || cell.y<0 || cell.z<0 || cell.x>=grid.x-1 || cell.y>=grid.y-1 || cell.z>=grid.z-1)return result;
        var f=g-(Vector3)cell;float total=0;
        for(int k=0;k<8;k++){
            int x=k&1,y=(k>>1)&1,z=k>>2;int j=4*Index(cell.x+x,cell.y+y,cell.z+z);
            if(volume[2][j+3]==0)continue;
            var delta=f-new Vector3(x,y,z);
            float crossing=0;
            for(int a=0;a<3;a++){
                byte clear=volume[delta[a]>=0?1:2][j+a];
                if(clear<255)crossing+=Mathf.Abs(delta[a])*85/Mathf.Max(1,(int)clear);
            }
            float w=(x==0?1-f.x:f.x)*(y==0?1-f.y:f.y)*(z==0?1-f.z:f.z)*
                Mathf.Clamp01((1.04f-crossing)*12)*Mathf.Clamp01(1-4*Vector3.Dot(normal,delta));
            total+=w;for(int a=0;a<4;a++)result.side[a]+=w*Decode(volume[0][j+a]);
            result.top+=w*Decode(volume[1][j+3]);
        }
        if(total>.0001f){result.side/=total;result.top/=total;}return result;
    }
    public void Dispose(){foreach(var t in textures)if(t)UnityEngine.Object.Destroy(t);Shader.SetGlobalVector("_RFWindowOrigin",Vector4.zero);}
}
