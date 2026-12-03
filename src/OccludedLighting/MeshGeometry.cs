using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;

// Validate the mesh which supplied an opaque depth proof, including edits to a live Mesh instance.
internal sealed class MeshGeometry : IDisposable {
    sealed class Copy {
        internal NativeArray<byte> position,index;
        internal int version,pass,last,vertexCount;internal IndexFormat format;
        internal readonly List<VertexAttributeDescriptor> layout=new List<VertexAttributeDescriptor>();
        internal void Free(){if(position.IsCreated)position.Dispose();if(index.IsCreated)index.Dispose();}
    }
    readonly List<VertexAttributeDescriptor> layout=new List<VertexAttributeDescriptor>();
    readonly Dictionary<Mesh,Copy> copies=new Dictionary<Mesh,Copy>();
    readonly List<Mesh> expired=new List<Mesh>();
    long bytes;int version,pass,cleaned=-1;
    internal void Begin(){
        pass++;
        if(cleaned==Time.frameCount || Time.frameCount%16!=0)return;cleaned=Time.frameCount;
        expired.Clear();foreach(var v in copies)if(!v.Key || Time.frameCount-v.Value.last>4)expired.Add(v.Key);
        foreach(var k in expired){var c=copies[k];bytes-=c.position.Length+c.index.Length;c.Free();copies.Remove(k);}
    }
    static unsafe bool Equal(NativeArray<byte> a,NativeArray<byte> b){
        return a.IsCreated && a.Length==b.Length && (a.Length==0 || UnsafeUtility.MemCmp(a.GetUnsafeReadOnlyPtr(),b.GetUnsafeReadOnlyPtr(),a.Length)==0);
    }
    internal int Version(Mesh mesh){
        if(!mesh.isReadable)return 0;
        Copy c;if(!copies.TryGetValue(mesh,out c)){c=new Copy();copies.Add(mesh,c);}
        if(c.pass==pass)return c.version;
        c.pass=pass;c.last=Time.frameCount;
        if(!mesh.HasVertexAttribute(VertexAttribute.Position))return c.version=-1;
        using(var read=Mesh.AcquireReadOnlyMeshData(mesh)){
            var d=read[0];mesh.GetVertexAttributes(layout);int stream=0;
            bool same=layout.Count==c.layout.Count && c.format==d.indexFormat && c.vertexCount==d.vertexCount;
            for(int i=0;i<layout.Count;i++){
                if(layout[i].attribute==VertexAttribute.Position)stream=layout[i].stream;
                if(same && !layout[i].Equals(c.layout[i]))same=false;
            }
            var p=d.GetVertexData<byte>(stream);var ix=d.GetIndexData<byte>();
            if(c.version>0 && same && Equal(c.position,p) && Equal(c.index,ix))return c.version;
            if(c.position.IsCreated){bytes-=c.position.Length+c.index.Length;c.Free();}
            // Unverifiable occluders leave their lights visible. Bound CPU scratch on very large workshop meshes.
            if(bytes+p.Length+ix.Length>64L*1024*1024)return c.version=-1;
            c.position=new NativeArray<byte>(p,Allocator.Persistent);c.index=new NativeArray<byte>(ix,Allocator.Persistent);
            bytes+=p.Length+ix.Length;c.layout.Clear();c.layout.AddRange(layout);c.format=d.indexFormat;c.vertexCount=d.vertexCount;c.version=++version;return c.version;
        }
    }
    public void Dispose(){foreach(var c in copies.Values)c.Free();copies.Clear();}
}
