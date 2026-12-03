using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Shallow rays are indexed on planes perpendicular to the incoming sky, so a low
// window keeps its height resolution even when its ray crosses the entire map.
internal sealed partial class WindowSkylight : IDisposable {
    internal const int Count=72;
    internal static readonly float Weight=2*Mathf.Sin(28*Mathf.Deg2Rad)/Count;
    internal readonly Vector3[] directions=new Vector3[Count];
    internal readonly ushort[][] depths;
    readonly Vector3[] across=new Vector3[Count],up=new Vector3[Count];
    readonly Bounds coverage;
    readonly float pitch,reach;
    readonly int width,height;
    readonly int[] indices=new int[4096];
    internal int Casts{get;private set;}

    internal WindowSkylight(Bounds world,List<MapWindow> openings){
        if(openings.Count==0){depths=new ushort[0][];return;}
        var bounds=new Bounds(openings[0].anchor,Vector3.zero);
        // An exit can be on the far side of a mountain. Only receiver sites set
        // the probe spacing. The sky rays still run across the whole map.
        foreach(var w in openings)bounds.Encapsulate(w.anchor);
        bounds.Expand(new Vector3(24,14,24));coverage=bounds;
        float span=new Vector2(bounds.size.x,bounds.size.z).magnitude;
        float rise=bounds.size.y+span*Mathf.Sin(16*Mathf.Deg2Rad);
        pitch=Mathf.Max(.45f,Mathf.Max(span/1500f,rise/500f),Mathf.Sqrt(span*rise/512000f));
        width=Mathf.CeilToInt(span/pitch)+2;height=Mathf.CeilToInt(rise/pitch)+2;
        reach=(world.center-bounds.center).magnitude+world.extents.magnitude+3;
        depths=new ushort[Count][];
        for(int k=0;k<Count;k++){
            float az=(k%24*15+(k/24)*5)*Mathf.Deg2Rad;
            float el=(4+(k/24)*9)*Mathf.Deg2Rad;
            var horizontal=new Vector3(Mathf.Sin(az),0,Mathf.Cos(az));
            directions[k]=horizontal*Mathf.Cos(el)+Vector3.up*Mathf.Sin(el);
            across[k]=new Vector3(horizontal.z,0,-horizontal.x);
            up[k]=Vector3.Cross(directions[k],across[k]);
            depths[k]=new ushort[width*height];
        }
        PlaceProbes(openings);
    }

    internal void Layout(BinaryWriter w){
        w.Write(width);w.Write(height);w.Write(pitch);w.Write(reach);MapLightCache.Vector(w,coverage.center);
    }
    internal bool Matches(BinaryReader r){
        return r.ReadInt32()==width && r.ReadInt32()==height && r.ReadSingle()==pitch && r.ReadSingle()==reach &&
            r.ReadSingle()==coverage.center.x && r.ReadSingle()==coverage.center.y && r.ReadSingle()==coverage.center.z;
    }
    static float Extent(Vector3 axis,Vector3 half){return Mathf.Abs(axis.x)*half.x+Mathf.Abs(axis.y)*half.y+Mathf.Abs(axis.z)*half.z;}
    RectInt Project(int k,Vector3 center,Vector3 half){
        var local=center-coverage.center;
        float x=Vector3.Dot(local,across[k])/pitch+width*.5f,y=Vector3.Dot(local,up[k])/pitch+height*.5f;
        float dx=Extent(across[k],half)/pitch+.5f,dy=Extent(up[k],half)/pitch+.5f;
        int x0=Mathf.Clamp(Mathf.FloorToInt(x-dx),0,width),y0=Mathf.Clamp(Mathf.FloorToInt(y-dy),0,height);
        return new RectInt(x0,y0,Mathf.Clamp(Mathf.CeilToInt(x+dx),0,width)-x0,Mathf.Clamp(Mathf.CeilToInt(y+dy),0,height)-y0);
    }
    void Mark(int[] cover,RectInt rect){
        if(rect.width==0 || rect.height==0)return;
        int stride=width+1,lo=rect.yMin*stride,hi=rect.yMax*stride;
        cover[lo+rect.xMin]++;cover[lo+rect.xMax]--;cover[hi+rect.xMin]--;cover[hi+rect.xMax]++;
    }
    internal void Bake(List<MapWindow> openings,BakeRays batch){
        if(depths.Length==0)return;
        int stride=width+1;var cover=new int[stride*(height+1)];var half=new Vector3(10,6,10);
        for(int k=0;k<Count;k++){
            Array.Clear(cover,0,cover.Length);
            foreach(var w in openings){
                Mark(cover,Project(k,w.anchor,half));
                if(w.outward.sqrMagnitude>.5f)Mark(cover,Project(k,w.position,half));
            }
            for(int y=0;y<height;y++){
                int sum=0;
                for(int x=0;x<width;x++){
                    int idx=y*stride+x;
                    sum+=cover[idx];cover[idx]=sum+(y==0?0:cover[idx-stride]);
                    if(cover[idx]>0)Queue(k,x,y,batch);
                    else depths[k][y*width+x]=ushort.MaxValue;
                }
            }
            Flush(k,batch);
        }
        BakeProbes(batch);
    }
    void Queue(int k,int x,int y,BakeRays batch){
        var center=coverage.center+across[k]*((x+.5f-width*.5f)*pitch)+up[k]*((y+.5f-height*.5f)*pitch);
        indices[batch.Count]=y*width+x;
        batch.Segment(center+directions[k]*reach,center-directions[k]*reach);
        if(batch.Count==indices.Length)Flush(k,batch);
    }
    void Flush(int k,BakeRays batch){
        if(batch.Count==0)return;
        bool previous=Physics.queriesHitBackfaces;
        try{Physics.queriesHitBackfaces=true;batch.Run();}finally{Physics.queriesHitBackfaces=previous;}
        var data=depths[k];
        for(int i=0;i<batch.Count;i++){
            float distance=batch.Hit(i).distance;
            data[indices[i]]=distance<=0?(ushort)0:(ushort)Mathf.Clamp(Mathf.RoundToInt((1-distance/(2*reach))*65535),1,65534);
        }
        Casts+=batch.Count;batch.Count=0;
    }
}
