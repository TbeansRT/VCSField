using UnityEngine;

public static class RFOptAimCurve
{
	private static bool enabled = true;

	private static bool modelEnabled = true;

	private static float strength = 1f;

	private static bool initialized;

	public static bool Enabled => enabled;

	public static bool ModelEnabled
	{
		get
		{
			if (enabled)
			{
				return modelEnabled;
			}
			return false;
		}
	}

	public static float Strength => strength;

	public static void Configure(bool on, float value, bool model)
	{
		enabled = on;
		strength = Mathf.Clamp01(value);
		modelEnabled = model;
	}

	public static void Initialize()
	{
		if (initialized)
		{
			return;
		}
		initialized = true;
		try
		{
			GameObject val = new GameObject("RFOptAimModel");
			Object.DontDestroyOnLoad((Object)val);
			val.AddComponent<RFOptAimModelDriver>();
		}
		catch
		{
		}
	}

	public static float Move(float current, float target, float maxDelta)
	{
		if (!enabled || strength <= 0.001f || maxDelta <= 0f)
		{
			return Mathf.MoveTowards(current, target, maxDelta);
		}
		if (target > current)
		{
			float num = Mathf.Lerp(1f + 0.8f * strength, 1f - 0.65f * strength, Mathf.Clamp01(current));
			return Mathf.Min(target, current + maxDelta * num);
		}
		if (target < current)
		{
			float num2 = 4f * current * (1f - current);
			float num3 = 1f - 0.75f * strength + 6.8f * strength * num2;
			return Mathf.Max(target, current - maxDelta * num3);
		}
		return current;
	}

	public static float ModelSpeed(bool opening, float normalized)
	{
		float num = Mathf.Clamp01(normalized);
		float num2 = (opening ? Mathf.Lerp(1.8f, 0.35f, num) : (0.25f + 6.8f * num * (1f - num)));
		return 1f + strength * (num2 - 1f);
	}
}
