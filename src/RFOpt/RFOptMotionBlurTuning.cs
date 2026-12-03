using UnityEngine;

public static class RFOptMotionBlurTuning
{
	public static float RadiusPercent()
	{
		return Mathf.Clamp(RFOptGraphicsConfig.MotionBlurRadius, 5, 20);
	}
}