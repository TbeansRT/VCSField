using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

internal static class EquipmentMesh
{
    internal sealed class Input
    {
        internal Vector3[] vertices;
        internal int[][] triangles;
        internal Bounds bounds;
        internal byte[] raw;
        internal int stride;
        internal VertexAttributeDescriptor[] layout;
    }

    internal sealed class Result
    {
        internal Vector3[] vertices;
        internal int[][] triangles;
        internal float displacement;
        internal int removed;
        internal byte[] raw;
        internal VertexAttributeDescriptor[] layout;
    }

    internal static Input Read(Mesh mesh)
    {
        if (!mesh || !mesh.isReadable || mesh.vertexCount < 512 || mesh.vertexCount > 65535 ||
            mesh.blendShapeCount != 0 || mesh.HasVertexAttribute(VertexAttribute.BlendWeight) ||
            mesh.GetVertexAttributeFormat(VertexAttribute.Position) != VertexAttributeFormat.Float32)
            return null;
        var indices = new int[mesh.subMeshCount][];
        long total = 0;
        for (int i = 0; i < indices.Length; i++)
        {
            if (mesh.GetTopology(i) != MeshTopology.Triangles) return null;
            total += mesh.GetIndexCount(i);
        }
        if (total < 3000 || total > 300000) return null;
        for (int i = 0; i < indices.Length; i++) indices[i] = mesh.GetTriangles(i);
        return new Input { vertices = mesh.vertices, triangles = indices, bounds = mesh.bounds };
    }

    // All arrays belong to this job. Unity objects stay on the main thread.
    internal static Result Reduce(Input input)
    {
        float cell = input.bounds.size.magnitude / 96f;
        if (!(cell > 0f) || float.IsInfinity(cell)) return null;
        Vector3 origin = input.bounds.min;
        var vertices = input.vertices;
        var cells = new Vector3Int[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
            cells[i] = Vector3Int.RoundToInt((vertices[i] - origin) / cell);
        var moving = new HashSet<Vector3>();
        foreach (var indices in input.triangles)
        {
            for (int i = 0; i < indices.Length; i += 3)
            {
                for (int k = 0; k < 3; k++)
                {
                    int a = indices[i + k], b = indices[i + (k + 1) % 3];
                    if (cells[a] != cells[b] || vertices[a].Equals(vertices[b])) continue;
                    moving.Add(vertices[a]);
                    moving.Add(vertices[b]);
                }
            }
        }
        if (moving.Count == 0) return null;
        float maxSquared = 0f;
        for (int i = 0; i < vertices.Length; i++)
        {
            if (!moving.Contains(vertices[i])) continue;
            Vector3 position = origin + (Vector3)cells[i] * cell;
            maxSquared = Math.Max(maxSquared, (position - vertices[i]).sqrMagnitude);
            vertices[i] = position;
            if(input.raw!=null)
            {
                int offset=i*input.stride;
                GpuMeshJob.Store(input.raw,offset,position.x);
                GpuMeshJob.Store(input.raw,offset+4,position.y);
                GpuMeshJob.Store(input.raw,offset+8,position.z);
            }
        }
        int removed = 0, total = 0;
        foreach (var indices in input.triangles) total += indices.Length / 3;
        var result = new int[input.triangles.Length][];
        for (int sub = 0; sub < result.Length; sub++)
        {
            var indices = input.triangles[sub];
            int keep = 0;
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i+1], c = indices[i+2];
                if (vertices[a].Equals(vertices[b]) || vertices[b].Equals(vertices[c]) || vertices[c].Equals(vertices[a]))
                {
                    removed++;
                    continue;
                }
                indices[keep++] = a;
                indices[keep++] = b;
                indices[keep++] = c;
            }
            if (indices.Length > 0 && keep == 0) return null;
            Array.Resize(ref indices, keep);
            result[sub] = indices;
        }
        if (removed < 100 || removed < total / 8) return null;
        return new Result { vertices=vertices, triangles=result, displacement=(float)Math.Sqrt(maxSquared), removed=removed, raw=input.raw, layout=input.layout };
    }

    internal static Mesh Make(Mesh source, Result result)
    {
        var mesh = result.raw==null ? UnityEngine.Object.Instantiate(source) : new Mesh();
        try
        {
            mesh.name = source.name + " (RFOpt distant equipment)";
            mesh.hideFlags = HideFlags.HideAndDontSave;
            if(result.raw==null) mesh.vertices=result.vertices;
            else
            {
                mesh.indexFormat=source.indexFormat;
                mesh.SetVertexBufferParams(result.vertices.Length,result.layout);
                mesh.SetVertexBufferData(result.raw,0,0,result.raw.Length,0,MeshUpdateFlags.DontRecalculateBounds);
                mesh.subMeshCount=result.triangles.Length;
            }
            for (int i=0; i<result.triangles.Length; i++)
                mesh.SetTriangles(result.triangles[i], i, false);
            mesh.bounds = source.bounds;
            mesh.UploadMeshData(!source.isReadable);
            return mesh;
        }
        catch
        {
            UnityEngine.Object.Destroy(mesh);
            throw;
        }
    }
}
