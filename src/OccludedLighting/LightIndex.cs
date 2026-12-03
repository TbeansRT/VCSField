using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class LightIndex
{
	private sealed class Page
	{
		internal Bounds bounds;

		internal readonly List<int> ids = new List<int>();
	}

	private sealed class Block
	{
		internal Bounds bounds;

		internal readonly List<Page> pages = new List<Page>();
	}

	private struct Cone
	{
		internal Vector3 at;

		internal Vector3 normal;

		internal float range;
	}

	private sealed class View
	{
		internal Matrix4x4 matrix;

		internal int token;

		internal int generation = -1;

		internal readonly List<int> ids = new List<int>();
	}

	private readonly List<Bounds> volumes = new List<Bounds>();

	private readonly List<Block> blocks = new List<Block>();

	private readonly Dictionary<Vector3Int, Page> pages = new Dictionary<Vector3Int, Page>();

	private readonly Dictionary<Vector3Int, Block> groups = new Dictionary<Vector3Int, Block>();

	private readonly List<Cone> cones = new List<Cone>();

	private float co;

	private float si;

	private readonly Dictionary<Camera, View> views = new Dictionary<Camera, View>();

	private readonly List<Camera> expired = new List<Camera>();

	private int generation;

	internal List<int> visible;

	private bool InFrustum(int id, UnityEngine.Plane[] planes)
	{
		Cone cone = cones[id];
		for (int i = 0; i < planes.Length; i++)
		{
			UnityEngine.Plane plane = planes[i];
			float distanceToPoint = plane.GetDistanceToPoint(cone.at);
			if (!(distanceToPoint >= 0f))
			{
				float num = Mathf.Clamp(Vector3.Dot(plane.normal, cone.normal), -1f, 1f);
				float num2 = ((num >= co) ? 1f : Mathf.Max(0f, num * co + Mathf.Sqrt(1f - num * num) * si));
				if (distanceToPoint + cone.range * num2 < -0.04f)
				{
					return false;
				}
			}
		}
		return true;
	}

	internal void Build(List<FrozenLighting.Choice> items, int count, FixtureLightShape shape)
	{
		blocks.Clear();
		pages.Clear();
		groups.Clear();
		volumes.Clear();
		cones.Clear();
		generation++;
		// A full sphere has support equal to its range along every plane normal.
		float f = (float)shape * 0.5f * Mathf.Deg2Rad;
		co = Mathf.Cos(f);
		si = Mathf.Sin(f);
		for (int i = 0; i < count; i++)
		{
			FrozenLighting.Choice choice = items[i];
			Vector3 vector = choice.p + choice.n * 0.14f;
			float num = 5f + 3f * Mathf.Sqrt(choice.area + RoomSamples.Energy(choice.flux));
			cones.Add(new Cone
			{
				at = vector,
				normal = choice.n,
				range = num
			});
			Vector3 min = vector - Vector3.one * 0.05f;
			Vector3 max = vector + Vector3.one * 0.05f;
			for (int j = 0; j < 3; j++)
			{
				float num2 = choice.n[j];
				float num3 = Mathf.Sqrt(Mathf.Max(0f, 1f - num2 * num2)) * si;
				min[j] -= num * ((0f - num2 >= co) ? 1f : Mathf.Max(0f, (0f - num2) * co + num3));
				max[j] += num * ((num2 >= co) ? 1f : Mathf.Max(0f, num2 * co + num3));
			}
			Bounds bounds = default(Bounds);
			bounds.SetMinMax(min, max);
			volumes.Add(bounds);
			Vector3Int key = Vector3Int.FloorToInt(vector / 12f);
			Page value;
			if (!pages.TryGetValue(key, out value))
			{
				Page page = new Page();
				page.bounds = bounds;
				value = page;
				pages.Add(key, value);
				Vector3Int key2 = Vector3Int.FloorToInt(vector / 48f);
				Block value2;
				if (!groups.TryGetValue(key2, out value2))
				{
					Block block = new Block();
					block.bounds = bounds;
					value2 = block;
					groups.Add(key2, value2);
					blocks.Add(value2);
				}
				value2.pages.Add(value);
			}
			else
			{
				value.bounds.Encapsulate(bounds);
			}
			value.ids.Add(i);
		}
		foreach (Block block2 in blocks)
		{
			foreach (Page page2 in block2.pages)
			{
				block2.bounds.Encapsulate(page2.bounds);
			}
		}
	}

	private bool MayReach(int id, Bounds box, UnityEngine.Plane[] planes, WallVisibility walls, int depth)
	{
		if (walls.Hidden(box))
		{
			return false;
		}
		if (walls.Token == 0 || depth == 0)
		{
			return true;
		}
		Cone cone = cones[id];
		Vector3 vector = box.extents * 0.5f;
		Vector3 center = box.center;
		float num = vector.magnitude + 0.06f;
		for (int i = 0; i < 8; i++)
		{
			Vector3 vector2 = center + new Vector3(((i & 1) == 0) ? (0f - vector.x) : vector.x, ((i & 2) == 0) ? (0f - vector.y) : vector.y, ((i & 4) == 0) ? (0f - vector.z) : vector.z);
			Vector3 lhs = vector2 - cone.at;
			float num2 = Vector3.Dot(lhs, cone.normal);
			float sqrMagnitude = lhs.sqrMagnitude;
			if (!(sqrMagnitude > (cone.range + num) * (cone.range + num)) && !(Mathf.Sqrt(Mathf.Max(0f, sqrMagnitude - num2 * num2)) * co - num2 * si > num))
			{
				Bounds bounds = new Bounds(vector2, vector * 2f);
				if (GeometryUtility.TestPlanesAABB(planes, bounds) && MayReach(id, bounds, planes, walls, depth - 1))
				{
					return true;
				}
			}
		}
		return false;
	}

	internal void Query(Camera camera, UnityEngine.Plane[] planes, WallVisibility walls)
	{
		View value;
		if (!views.TryGetValue(camera, out value))
		{
			expired.Clear();
			foreach (KeyValuePair<Camera, View> view in views)
			{
				if (!view.Key)
				{
					expired.Add(view.Key);
				}
			}
			foreach (Camera item in expired)
			{
				views.Remove(item);
			}
			value = new View();
			views.Add(camera, value);
		}
		Matrix4x4 cullingMatrix = camera.cullingMatrix;
		visible = value.ids;
		if (value.matrix.Equals(cullingMatrix) && value.token == walls.Token && value.generation == generation)
		{
			return;
		}
		value.matrix = cullingMatrix;
		value.token = walls.Token;
		value.generation = generation;
		visible.Clear();
		foreach (Block block in blocks)
		{
			if (!GeometryUtility.TestPlanesAABB(planes, block.bounds) || walls.Hidden(block.bounds))
			{
				continue;
			}
			foreach (Page page in block.pages)
			{
				if (!GeometryUtility.TestPlanesAABB(planes, page.bounds) || walls.Hidden(page.bounds))
				{
					continue;
				}
				foreach (int id in page.ids)
				{
					if (InFrustum(id, planes) && MayReach(id, volumes[id], planes, walls, 2))
					{
						visible.Add(id);
					}
				}
			}
		}
		visible.Sort();
	}
}
