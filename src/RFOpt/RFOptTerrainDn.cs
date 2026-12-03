using System;
using UnityEngine;
using UnityEngine.Rendering;

public static class RFOptTerrainDn
{
	private static Mesh[] meshes;

	private static Material material;

	private static Terrain cachedTerrain;

	private static int cachedCount;

	private static bool failed;

	public static CommandBuffer CreateBuffer()
	{
		if (failed)
		{
			return null;
		}
		try
		{
			if (!Ensure())
			{
				return null;
			}
			CommandBuffer val = new CommandBuffer
			{
				name = "RFOptTerrainDepthNormals"
			};
			for (int i = 0; i < meshes.Length; i++)
			{
				if ((Object)(object)meshes[i] != (Object)null)
				{
					val.DrawMesh(meshes[i], Matrix4x4.identity, material, 0, 0);
				}
			}
			return val;
		}
		catch (Exception ex)
		{
			failed = true;
			Debug.Log((object)("[RFOpt] terrain dn error " + ex.Message));
			return null;
		}
	}

	private static bool Ensure()
	{
		Terrain[] activeTerrains = Terrain.activeTerrains;
		Terrain activeTerrain = Terrain.activeTerrain;
		if ((Object)(object)activeTerrain == (Object)null || activeTerrains == null || activeTerrains.Length == 0)
		{
			return false;
		}
		if ((Object)(object)material == (Object)null)
		{
			Shader val = Shader.Find("Hidden/Internal-DepthNormalsTexture");
			if ((Object)(object)val == (Object)null || !val.isSupported)
			{
				failed = true;
				Debug.Log((object)"[RFOpt] terrain dn no-go: internal depthnormals shader missing");
				return false;
			}
			material = new Material(val);
			((Object)material).hideFlags = (HideFlags)61;
		}
		if (meshes == null || (Object)(object)cachedTerrain != (Object)(object)activeTerrain || cachedCount != activeTerrains.Length)
		{
			meshes = new Mesh[activeTerrains.Length];
			for (int i = 0; i < activeTerrains.Length; i++)
			{
				meshes[i] = BuildMesh(activeTerrains[i]);
			}
			cachedTerrain = activeTerrain;
			cachedCount = activeTerrains.Length;
			int num = ((meshes.Length != 0 && (Object)(object)meshes[0] != (Object)null) ? meshes[0].vertexCount : 0);
			Debug.Log((object)("[RFOpt] terrain dn mesh built terrains=" + activeTerrains.Length + " verts=" + num));
		}
		return true;
	}

	private static Mesh BuildMesh(Terrain terrain)
	{
		TerrainData terrainData = terrain.terrainData;
		int heightmapResolution = terrainData.heightmapResolution;
		int num = Mathf.Clamp(Mathf.Min(385, heightmapResolution), 33, 513);
		float[,] heights = terrainData.GetHeights(0, 0, heightmapResolution, heightmapResolution);
		float[] array = new float[num * num];
		for (int i = 0; i < num; i++)
		{
			int num2 = Mathf.RoundToInt((float)i / (float)(num - 1) * (float)(heightmapResolution - 1));
			for (int j = 0; j < num; j++)
			{
				int num3 = Mathf.RoundToInt((float)j / (float)(num - 1) * (float)(heightmapResolution - 1));
				array[i * num + j] = heights[num2, num3];
			}
		}
		Vector3 size = terrainData.size;
		Matrix4x4 localToWorldMatrix = ((Component)terrain).transform.localToWorldMatrix;
		Vector3[] array2 = new Vector3[num * num];
		Vector3[] array3 = new Vector3[num * num];
		float num4 = size.x / (float)(num - 1);
		float num5 = size.z / (float)(num - 1);
		for (int k = 0; k < num; k++)
		{
			float num6 = (float)k / (float)(num - 1);
			for (int l = 0; l < num; l++)
			{
				int num7 = k * num + l;
				float num8 = (float)l / (float)(num - 1);
				array2[num7] = localToWorldMatrix.MultiplyPoint3x4(new Vector3(num8 * size.x, array[num7] * size.y, num6 * size.z));
				float num9 = array[k * num + Mathf.Max(0, l - 1)];
				float num10 = array[k * num + Mathf.Min(num - 1, l + 1)];
				float num11 = array[Mathf.Max(0, k - 1) * num + l];
				float num12 = array[Mathf.Min(num - 1, k + 1) * num + l];
				Vector3 val = new Vector3((0f - (num10 - num9)) * size.y / (2f * num4), 1f, (0f - (num12 - num11)) * size.y / (2f * num5));
				Vector3 val2 = localToWorldMatrix.MultiplyVector(val);
				array3[num7] = val2.normalized;
			}
		}
		int[] array4 = new int[(num - 1) * (num - 1) * 6];
		int num13 = 0;
		for (int m = 0; m < num - 1; m++)
		{
			for (int n = 0; n < num - 1; n++)
			{
				int num14 = m * num + n;
				array4[num13++] = num14;
				array4[num13++] = num14 + num;
				array4[num13++] = num14 + 1;
				array4[num13++] = num14 + 1;
				array4[num13++] = num14 + num;
				array4[num13++] = num14 + num + 1;
			}
		}
		Mesh val3 = new Mesh
		{
			hideFlags = (HideFlags)61,
			indexFormat = (IndexFormat)1,
			vertices = array2,
			normals = array3,
			triangles = array4
		};
		val3.RecalculateBounds();
		return val3;
	}
}
