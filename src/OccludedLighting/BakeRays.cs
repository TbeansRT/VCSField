using System;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

// Unity 2020 PhysX exposes batch filtering through the global trigger setting.
// Each job is completed in the loading callback before any gameplay script resumes.
internal sealed class BakeRays : IDisposable {
    NativeArray<RaycastCommand> rays;
    NativeArray<RaycastHit> hits;
    NativeSlice<int> colliderIds;bool hasIds;
    readonly bool[] clear;readonly Vector3[] ends;readonly int[] reverse;
    internal int Count;
    internal BakeRays(int capacity){
        rays=new NativeArray<RaycastCommand>(capacity,Allocator.Persistent,NativeArrayOptions.UninitializedMemory);
        hits=new NativeArray<RaycastHit>(capacity,Allocator.Persistent);
        clear=new bool[capacity];ends=new Vector3[capacity];reverse=new int[capacity];
        var field=typeof(RaycastHit).GetField("m_Collider",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        if(field!=null && field.FieldType==typeof(int)){
            int offset=Unity.Collections.LowLevel.Unsafe.UnsafeUtility.GetFieldOffset(field);
            colliderIds=new NativeSlice<RaycastHit>(hits).SliceWithStride<int>(offset);hasIds=true;
        }
    }
    internal void Segment(Vector3 a,Vector3 b){
        var d=b-a;float length=d.magnitude;
        rays[Count++]=new RaycastCommand(a,length>0?d/length:Vector3.up,length,1,1);
    }
    internal void Both(Vector3 a,Vector3 b){ends[Count]=b;Segment(a,b);}
    bool HitAny(int i){return hasIds?colliderIds[i]!=0:hits[i].collider!=null;}
    internal void RunOpen(){
        int total=Count;Run();int n=0;
        for(int i=0;i<total;i++){
            clear[i]=!HitAny(i);if(!clear[i])continue;
            var ray=rays[i];reverse[n]=i;rays[n++]=new RaycastCommand(ends[i],-ray.direction,ray.distance,1,1);
        }
        Count=n;Run();
        for(int j=0;j<n;j++)clear[reverse[j]]=!HitAny(j);
        Count=total;
    }
    internal void Run(){
        if(Count==0)return;
        bool triggers=Physics.queriesHitTriggers;
        try{
            if(triggers)Physics.queriesHitTriggers=false;
            RaycastCommand.ScheduleBatch(rays.GetSubArray(0,Count),hits.GetSubArray(0,Count),32,default(JobHandle)).Complete();
        }finally{if(triggers)Physics.queriesHitTriggers=true;}
    }
    internal bool Open(int i){return clear[i];}
    internal RaycastHit Hit(int i){return hits[i];}
    public void Dispose(){if(hits.IsCreated)hits.Dispose();if(rays.IsCreated)rays.Dispose();}
}
