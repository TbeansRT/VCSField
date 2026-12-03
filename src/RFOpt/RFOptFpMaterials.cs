using System.Collections.Generic;
using System.Text;
using UnityEngine;

public static class RFOptFpMaterials
{
	private class Entry
	{
		public Renderer renderer;

		public MaterialPropertyBlock original;

		public MaterialPropertyBlock working;
	}

	private static readonly List<Entry> entries = new List<Entry>();

	private static float nextScan;

	private static int appliedMode = -1;

	private static FpsActorController appliedOwner;

	private static int lastCount = -1;

	public static int Count => entries.Count;

	public static void Tick(FpsActorController fps, int mode)
	{
		try
		{
			if (mode <= 0 || (Object)(object)fps == (Object)null)
			{
				Restore();
				return;
			}
			bool flag = mode != appliedMode || (Object)(object)fps != (Object)(object)appliedOwner;
			if (!(Time.unscaledTime < nextScan) || flag)
			{
				nextScan = Time.unscaledTime + 0.5f;
				Restore();
				Scan(fps);
				Apply(mode);
				appliedMode = mode;
				appliedOwner = fps;
			}
		}
		catch
		{
		}
	}

	public static void Restore()
	{
		for (int i = 0; i < entries.Count; i++)
		{
			Entry entry = entries[i];
			if (entry != null && !((Object)(object)entry.renderer == (Object)null))
			{
				try
				{
					entry.renderer.SetPropertyBlock(entry.original);
				}
				catch
				{
				}
			}
		}
		entries.Clear();
		appliedMode = -1;
		appliedOwner = null;
	}

	private static void Scan(FpsActorController fps)
	{
		List<Transform> list = new List<Transform>();
		if ((Object)(object)fps.fpParent != (Object)null)
		{
			list.Add(((Component)fps.fpParent).transform);
		}
		if ((Object)(object)fps.weaponParent != (Object)null)
		{
			list.Add(fps.weaponParent);
		}
		if ((Object)(object)fps.fpViewModelCamera != (Object)null)
		{
			list.Add(((Component)fps.fpViewModelCamera).transform);
		}
		try
		{
			if ((Object)(object)((ActorController)fps).actor != (Object)null)
			{
				list.Add(((Component)((ActorController)fps).actor).transform);
			}
		}
		catch
		{
		}
		HashSet<int> hashSet = new HashSet<int>();
		for (int i = 0; i < list.Count; i++)
		{
			Transform val = list[i];
			if ((Object)(object)val == (Object)null)
			{
				continue;
			}
			Renderer[] componentsInChildren = ((Component)val).GetComponentsInChildren<Renderer>(true);
			foreach (Renderer val2 in componentsInChildren)
			{
				if (!((Object)(object)val2 == (Object)null) && ((Component)val2).gameObject.layer == 18 && !(val2 is ParticleSystemRenderer) && (val2 is MeshRenderer || val2 is SkinnedMeshRenderer) && IsOpaque(val2))
				{
					int instanceID = ((Object)val2).GetInstanceID();
					if (hashSet.Add(instanceID))
					{
						Entry entry = new Entry();
						entry.renderer = val2;
						entry.original = new MaterialPropertyBlock();
						val2.GetPropertyBlock(entry.original);
						entry.working = new MaterialPropertyBlock();
						entries.Add(entry);
					}
				}
			}
		}
		if (entries.Count != lastCount)
		{
			lastCount = entries.Count;
			Debug.Log((object)("[RFOpt] fp materials scan=" + entries.Count));
			LogMaterials();
		}
	}

	private static void LogMaterials()
	{
		StringBuilder stringBuilder = new StringBuilder("[RFOpt] fp mats");
		int num = 0;
		for (int i = 0; i < entries.Count; i++)
		{
			if (num >= 6)
			{
				break;
			}
			Entry entry = entries[i];
			if (entry == null || (Object)(object)entry.renderer == (Object)null)
			{
				continue;
			}
			Material[] sharedMaterials = entry.renderer.sharedMaterials;
			if (sharedMaterials == null)
			{
				continue;
			}
			for (int j = 0; j < sharedMaterials.Length; j++)
			{
				if (num >= 6)
				{
					break;
				}
				Material val = sharedMaterials[j];
				if (!((Object)(object)val == (Object)null))
				{
					stringBuilder.Append(" | ").Append(((Object)entry.renderer).name);
					stringBuilder.Append(" sh=").Append(((Object)(object)val.shader != (Object)null) ? ((Object)val.shader).name : "-");
					stringBuilder.Append(" g=").Append(Prop(val, "_Glossiness"));
					stringBuilder.Append(" gm=").Append(Prop(val, "_GlossMapScale"));
					stringBuilder.Append(" mt=").Append(Prop(val, "_Metallic"));
					stringBuilder.Append(" sp=").Append(Prop(val, "_SpecularHighlights"));
					stringBuilder.Append(" gr=").Append(Prop(val, "_GlossyReflections"));
					num++;
				}
			}
		}
		Debug.Log((object)stringBuilder.ToString());
	}

	private static string Prop(Material m, string name)
	{
		if ((Object)(object)m == (Object)null || !m.HasProperty(name))
		{
			return "-";
		}
		try
		{
			return m.GetFloat(name).ToString("0.##");
		}
		catch
		{
			return "?";
		}
	}

	private static bool IsOpaque(Renderer r)
	{
		Material[] sharedMaterials = r.sharedMaterials;
		if (sharedMaterials == null || sharedMaterials.Length == 0)
		{
			return false;
		}
		foreach (Material val in sharedMaterials)
		{
			if (!((Object)(object)val == (Object)null) && val.renderQueue < 2500)
			{
				return true;
			}
		}
		return false;
	}

	private static void Apply(int mode)
	{
		bool flag = mode == 2;
		float num = (flag ? 0.15f : 0.3f);
		float num2 = (flag ? 0f : 0.7f);
		for (int i = 0; i < entries.Count; i++)
		{
			Entry entry = entries[i];
			if (entry == null || (Object)(object)entry.renderer == (Object)null)
			{
				continue;
			}
			Renderer renderer = entry.renderer;
			Material[] sharedMaterials = renderer.sharedMaterials;
			try
			{
				renderer.GetPropertyBlock(entry.working);
				bool flag2 = false;
				float num3 = MinProp(sharedMaterials, "_Glossiness", float.MaxValue);
				float num4 = MinProp(sharedMaterials, "_Smoothness", float.MaxValue);
				float num5 = MinProp(sharedMaterials, "_GlossMapScale", float.MaxValue);
				float num6 = MinProp(sharedMaterials, "_Metallic", float.MaxValue);
				if (num3 < float.MaxValue)
				{
					entry.working.SetFloat("_Glossiness", Mathf.Min(num3, num));
					flag2 = true;
				}
				if (num4 < float.MaxValue)
				{
					entry.working.SetFloat("_Smoothness", Mathf.Min(num4, num));
					flag2 = true;
				}
				if (num5 < float.MaxValue)
				{
					entry.working.SetFloat("_GlossMapScale", Mathf.Min(num5, num));
					flag2 = true;
				}
				if (num6 < float.MaxValue)
				{
					entry.working.SetFloat("_Metallic", Mathf.Min(num6, num2));
					flag2 = true;
				}
				if (flag)
				{
					if (HasProp(sharedMaterials, "_GlossyReflections"))
					{
						entry.working.SetFloat("_GlossyReflections", 0f);
						flag2 = true;
					}
					if (HasProp(sharedMaterials, "_EnvironmentReflections"))
					{
						entry.working.SetFloat("_EnvironmentReflections", 0f);
						flag2 = true;
					}
					if (HasProp(sharedMaterials, "_SpecularHighlights"))
					{
						entry.working.SetFloat("_SpecularHighlights", 0f);
						flag2 = true;
					}
				}
				if (flag2)
				{
					renderer.SetPropertyBlock(entry.working);
				}
			}
			catch
			{
			}
		}
	}

	private static bool HasProp(Material[] mats, string name)
	{
		if (mats == null)
		{
			return false;
		}
		foreach (Material val in mats)
		{
			if ((Object)(object)val != (Object)null && val.HasProperty(name))
			{
				return true;
			}
		}
		return false;
	}

	private static float MinProp(Material[] mats, string name, float fallback)
	{
		float num = fallback;
		if (mats == null)
		{
			return num;
		}
		foreach (Material val in mats)
		{
			if (!((Object)(object)val == (Object)null) && val.HasProperty(name))
			{
				try
				{
					num = Mathf.Min(num, val.GetFloat(name));
				}
				catch
				{
				}
			}
		}
		return num;
	}
}
