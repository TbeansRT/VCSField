using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

internal sealed class GpuMeshJob
{
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] private static extern IntPtr LoadLibraryW(string name);
    [DllImport("kernel32.dll", CharSet=CharSet.Ansi, ExactSpelling=true)] private static extern IntPtr GetProcAddress(IntPtr lib,string name);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int StartRead(IntPtr vertices,IntPtr indices,int vertexBytes,int indexBytes);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int ReadStatus();
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] private delegate int Finish([Out] byte[] vertices,int vertexSize,[Out] byte[] indices,int indexSize);
    private static StartRead begin;
    private static ReadStatus status;
    private static Finish finish;
    private static IntPtr renderEvent;
    internal static bool Available { get { return begin != null; } }

    internal static void Initialize(string path)
    {
        if (Available || SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11 || !File.Exists(path)) return;
        var lib=LoadLibraryW(path);
        if (lib==IntPtr.Zero) return;
        var entry=GetProcAddress(lib,"BeginRead"); var state=GetProcAddress(lib,"Status");
        var end=GetProcAddress(lib,"FinishRead"); renderEvent=GetProcAddress(lib,"RenderEvent");
        if (entry==IntPtr.Zero || state==IntPtr.Zero || end==IntPtr.Zero || renderEvent==IntPtr.Zero) return;
        status=(ReadStatus)Marshal.GetDelegateForFunctionPointer(state,typeof(ReadStatus));
        finish=(Finish)Marshal.GetDelegateForFunctionPointer(end,typeof(Finish));
        begin=(StartRead)Marshal.GetDelegateForFunctionPointer(entry,typeof(StartRead));
    }

    private byte[] vertexBytes,indexBytes;
    private int stride,vertexCount,indexSize;
    private VertexAttributeDescriptor[] attributes;
    private Bounds bounds;
    private int[] starts,counts,bases;

    private static int Size(VertexAttributeFormat f)
    {
        switch(f)
        {
            case VertexAttributeFormat.Float32:case VertexAttributeFormat.SInt32:case VertexAttributeFormat.UInt32:return 4;
            case VertexAttributeFormat.Float16:case VertexAttributeFormat.UNorm16:case VertexAttributeFormat.SNorm16:
            case VertexAttributeFormat.UInt16:case VertexAttributeFormat.SInt16:return 2;
            case VertexAttributeFormat.UNorm8:case VertexAttributeFormat.SNorm8:
            case VertexAttributeFormat.UInt8:case VertexAttributeFormat.SInt8:return 1;
            default:return 0;
        }
    }

    internal static GpuMeshJob Start(Mesh mesh)
    {
        if (!Available || status()!=0 || mesh.vertexBufferCount!=1 || mesh.vertexCount<512 || mesh.vertexCount>65535 ||
            mesh.blendShapeCount!=0 || mesh.HasVertexAttribute(VertexAttribute.BlendWeight)) return null;
        var layout=mesh.GetVertexAttributes();
        if (layout.Length==0 || layout[0].attribute!=VertexAttribute.Position ||
            layout[0].format!=VertexAttributeFormat.Float32 || layout[0].dimension!=3) return null;
        int stride=0;
        foreach(var attribute in layout)
        {
            int size=Size(attribute.format)*attribute.dimension;
            if (attribute.stream!=0 || size<=0 || size%4!=0) return null;
            stride+=size;
        }
        var job=new GpuMeshJob {stride=stride,vertexCount=mesh.vertexCount,indexSize=mesh.indexFormat==IndexFormat.UInt16?2:4,
            attributes=layout,bounds=mesh.bounds,starts=new int[mesh.subMeshCount],counts=new int[mesh.subMeshCount],bases=new int[mesh.subMeshCount]};
        int extent=0,total=0;
        for(int i=0;i<job.starts.Length;i++)
        {
            if (mesh.GetTopology(i)!=MeshTopology.Triangles) return null;
            int start=checked((int)mesh.GetIndexStart(i)), count=checked((int)mesh.GetIndexCount(i));
            if(count%3!=0) return null;
            job.starts[i]=start;job.counts[i]=count;job.bases[i]=checked((int)mesh.GetBaseVertex(i));
            total=checked(total+count);extent=Math.Max(extent,checked(start+count));
        }
        if(total<3000 || total>300000 || extent>500000) return null;
        int vb=checked(stride*mesh.vertexCount),ib=checked(extent*job.indexSize);
        if(vb>8*1024*1024 || ib>2*1024*1024) return null;
        job.vertexBytes=new byte[vb];job.indexBytes=new byte[ib];
        if(begin(mesh.GetNativeVertexBufferPtr(0),mesh.GetNativeIndexBufferPtr(),vb,ib)==0)return null;
        GL.IssuePluginEvent(renderEvent,0);
        return job;
    }

    internal bool Poll(out bool success)
    {
        int state=status();
        if(state==1 || state==2){GL.IssuePluginEvent(renderEvent,0);success=false;return false;}
        success=finish(vertexBytes,vertexBytes.Length,indexBytes,indexBytes.Length)!=0;
        return true;
    }

    internal static void Cancel(){if(Available && status()!=0) GL.IssuePluginEvent(renderEvent,-1);}

    internal EquipmentMesh.Input Decode()
    {
        var v=new Vector3[vertexCount];
        var valid=bounds;valid.Expand(Math.Max(.0001f,bounds.size.magnitude*.002f));
        for(int i=0;i<v.Length;i++)
        {
            int o=i*stride;
            var p=new Vector3(BitConverter.ToSingle(vertexBytes,o),BitConverter.ToSingle(vertexBytes,o+4),BitConverter.ToSingle(vertexBytes,o+8));
            if (float.IsNaN(p.x)||float.IsNaN(p.y)||float.IsNaN(p.z)||!valid.Contains(p)) return null;
            v[i]=p;
        }
        var submeshes=new int[starts.Length][];
        for(int s=0;s<starts.Length;s++)
        {
            var indices=new int[counts[s]];
            for(int j=0;j<indices.Length;j++)
            {
                int pos=(starts[s]+j)*indexSize;
                long vIndex=(indexSize==2?(long)BitConverter.ToUInt16(indexBytes,pos):BitConverter.ToUInt32(indexBytes,pos))+bases[s];
                if(vIndex<0 || vIndex>=v.Length) return null;
                indices[j]=(int)vIndex;
            }
            submeshes[s]=indices;
        }
        return new EquipmentMesh.Input {vertices=v,triangles=submeshes,bounds=bounds,raw=vertexBytes,stride=stride,layout=attributes};
    }

    [StructLayout(LayoutKind.Explicit)] private struct FloatBits
    {
        [FieldOffset(0)] internal float value;
        [FieldOffset(0)] internal uint bits;
    }
    internal static void Store(byte[] bytes,int offset,float value)
    {
        uint bits=new FloatBits{value=value}.bits;
        bytes[offset]=(byte)bits;bytes[offset+1]=(byte)(bits>>8);
        bytes[offset+2]=(byte)(bits>>16);bytes[offset+3]=(byte)(bits>>24);
    }
}
