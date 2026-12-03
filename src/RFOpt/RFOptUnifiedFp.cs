using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public static class RFOptUnifiedFp
{
	private static Camera fp;

	private static Camera vm;

	private static FpsActorController owner;

	private static bool applied;

	private static int origMask;

	private static float origNear;

	private static bool origVmEnabled;

	private static readonly List<Renderer> renderers = new List<Renderer>();

	private static readonly List<ShadowCastingMode> origCasts = new List<ShadowCastingMode>();

	private static readonly List<bool> origRecv = new List<bool>();

	private static float nextScan;

	public static bool Applied => applied;

	public static void Tick(bool ownsCore, FpsActorController fps)
	{
		try
		{
			if (!ownsCore || (Object)(object)fps == (Object)null || (Object)(object)fps.fpCamera == (Object)null || (Object)(object)fps.fpViewModelCamera == (Object)null)
			{
				Restore();
				return;
			}
			if ((Object)(object)fp != (Object)(object)fps.fpCamera || (Object)(object)vm != (Object)(object)fps.fpViewModelCamera || (Object)(object)owner != (Object)(object)fps)
			{
				Restore();
				fp = fps.fpCamera;
				vm = fps.fpViewModelCamera;
				owner = fps;
			}
			if (fps.firstPerson)
			{
				if (!applied)
				{
					Attach();
				}
				if (Time.unscaledTime >= nextScan)
				{
					nextScan = Time.unscaledTime + 0.5f;
					Scan(fps);
				}
				ApplyFrame();
			}
		}
		catch
		{
		}
	}

	private static void Attach()
	{
		if (!((Object)(object)fp == (Object)null) && !((Object)(object)vm == (Object)null))
		{
			origMask = fp.cullingMask;
			origNear = fp.nearClipPlane;
			origVmEnabled = ((Behaviour)vm).enabled;
			applied = true;
			Debug.Log((object)("[RFOpt] unified fp attached mask=0x" + origMask.ToString("X8") + " near=" + origNear.ToString("0.000") + " vm=" + ((Object)vm).name));
		}
	}

	private static void ApplyFrame()
	{
		int num = origMask | 0x40000;
		if (fp.cullingMask != num)
		{
			fp.cullingMask = num;
		}
		if (fp.nearClipPlane > 0.05f)
		{
			fp.nearClipPlane = 0.05f;
		}
		if (((Behaviour)vm).enabled)
		{
			((Behaviour)vm).enabled = false;
		}
	}

	private static void Scan(FpsActorController fps)
	{
		int count = renderers.Count;
		List<Transform> list = new List<Transform>();
		if ((Object)(object)fps.weaponParent != (Object)null)
		{
			list.Add(fps.weaponParent);
		}
		if ((Object)(object)fps.fpParent != (Object)null)
		{
			list.Add(((Component)fps.fpParent).transform);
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
				if (!((Object)(object)val2 == (Object)null) && ((Component)val2).gameObject.layer == 18 && hashSet.Add(((Object)val2).GetInstanceID()))
				{
					if (renderers.IndexOf(val2) < 0)
					{
						renderers.Add(val2);
						origCasts.Add(val2.shadowCastingMode);
						origRecv.Add(val2.receiveShadows);
					}
					val2.shadowCastingMode = (ShadowCastingMode)0;
					val2.receiveShadows = true;
				}
			}
		}
		if (renderers.Count != count)
		{
			Debug.Log((object)("[RFOpt] unified fp renderers=" + renderers.Count + " cast=Off recv=True"));
		}
	}

	private static void RestoreRenderers()
	{
		int count = renderers.Count;
		for (int i = 0; i < renderers.Count; i++)
		{
			Renderer val = renderers[i];
			if (!((Object)(object)val == (Object)null))
			{
				try
				{
					val.shadowCastingMode = origCasts[i];
					val.receiveShadows = origRecv[i];
				}
				catch
				{
				}
			}
		}
		if (count > 0)
		{
			Debug.Log((object)("[RFOpt] unified fp renderer flags restored " + count));
		}
		renderers.Clear();
		origCasts.Clear();
		origRecv.Clear();
	}

	public static void Restore()
	{
		RestoreRenderers();
		if (!applied)
		{
			fp = null;
			vm = null;
			owner = null;
			return;
		}
		applied = false;
		try
		{
			if ((Object)(object)fp != (Object)null)
			{
				fp.cullingMask = origMask;
				fp.nearClipPlane = origNear;
			}
			if ((Object)(object)vm != (Object)null)
			{
				((Behaviour)vm).enabled = origVmEnabled;
			}
			Debug.Log((object)"[RFOpt] unified fp restored");
		}
		catch
		{
		}
		fp = null;
		vm = null;
		owner = null;
	}
}
