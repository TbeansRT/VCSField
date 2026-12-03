using System.Collections.Generic;
using UnityEngine;

// Static mesh bounds can share a spatial index. Unbatched movable objects keep
// their live bounds, including equipment replaced after a room is sampled.
internal sealed class RoomMeshes {
    const int Width=16;
    readonly Dictionary<Vector3Int,List<int>> cells=new Dictionary<Vector3Int,List<int>>();
    readonly List<int> movingOrLarge=new List<int>(),ids=new List<int>();
    readonly List<Renderer> objects=new List<Renderer>(),result=new List<Renderer>();
    internal readonly List<Renderer> World=new List<Renderer>();
    readonly List<int> seen=new List<int>();
    readonly HashSet<Renderer> registered=new HashSet<Renderer>();
    int stamp;
    public RoomMeshes(Renderer[] renderers){foreach(var r in renderers)Add(r);}
    internal void Discover(){
        foreach(var r in Object.FindObjectsOfType<MeshRenderer>())if(r.gameObject.layer==0)Add(r);
    }
    public void Add(Renderer r){
        if(!r || !registered.Add(r))return;
        if(r is MeshRenderer && r.gameObject.layer==0 && !r.GetComponentInParent<Actor>() && !r.GetComponentInParent<Vehicle>())World.Add(r);
        int id=objects.Count;objects.Add(r);seen.Add(0);
        var b=r.bounds;var min=Vector3Int.FloorToInt(b.min/Width);var max=Vector3Int.FloorToInt(b.max/Width);
        var n=max-min+Vector3Int.one;
        if((!r.isPartOfStaticBatch && !r.gameObject.isStatic) || (long)n.x*n.y*n.z>64){movingOrLarge.Add(id);return;}
        for(int x=min.x;x<=max.x;x++)for(int y=min.y;y<=max.y;y++)for(int z=min.z;z<=max.z;z++){
            var k=new Vector3Int(x,y,z);List<int> bin;
            if(!cells.TryGetValue(k,out bin)){bin=new List<int>();cells.Add(k,bin);}bin.Add(id);
        }
    }
    public List<Renderer> Near(Bounds region){
        stamp++;ids.Clear();result.Clear();
        foreach(int i in movingOrLarge)if(objects[i] && region.Intersects(objects[i].bounds))ids.Add(i);
        var min=Vector3Int.FloorToInt(region.min/Width);var max=Vector3Int.FloorToInt(region.max/Width);
        for(int x=min.x;x<=max.x;x++)for(int y=min.y;y<=max.y;y++)for(int z=min.z;z<=max.z;z++){
            List<int> bin;if(!cells.TryGetValue(new Vector3Int(x,y,z),out bin))continue;
            foreach(int i in bin)if(seen[i]!=stamp){seen[i]=stamp;if(objects[i] && region.Intersects(objects[i].bounds))ids.Add(i);}
        }
        ids.Sort();foreach(int i in ids)result.Add(objects[i]);return result;
    }
}
