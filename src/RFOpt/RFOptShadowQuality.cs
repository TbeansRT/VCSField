using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;

public static class RFOptShadowQuality
{
	public struct Settings
	{
		public bool apply;

		public float distance;

		public int cascades;

		public ShadowResolution resolution;

		public float nearOffset;

		public float cascade2;

		public Vector3 cascade4;

		public bool highDefinition;

		public int customResolution;

		public float bias;

		public float normalBias;
	}

	private static bool captured;

	private static float originalDistance;

	private static int originalCascades;

	private static ShadowResolution originalResolution;

	private static ShadowProjection originalProjection;

	private static ShadowQuality originalShadows;

	private static float originalNearOffset;

	private static float originalCascade2;

	private static Vector3 originalCascade4;

	private static Settings current;

	private static string lastLog;

	private static Light capturedSun;

	private static int sunCustomResolution;

	private static float sunBias;

	private static float sunNormalBias;

	private static float sunNearPlane;

	private static bool sunCaptured;

	public static Settings Current => current;

	public static bool Active => current.apply;

	public static void CaptureOriginal()
	{
		if (captured)
		{
			return;
		}
		captured = true;
		originalDistance = QualitySettings.shadowDistance;
		originalCascades = QualitySettings.shadowCascades;
		originalResolution = QualitySettings.shadowResolution;
		originalProjection = QualitySettings.shadowProjection;
		originalShadows = QualitySettings.shadows;
		originalNearOffset = QualitySettings.shadowNearPlaneOffset;
		originalCascade2 = QualitySettings.shadowCascade2Split;
		originalCascade4 = QualitySettings.shadowCascade4Split;
	}

	public static void ApplyGlobal(string preset)
	{
		if (!RFOptGraphicsConfig.Enabled || RFOptGraphicsConfig.IsGame)
		{
			current = default;
			return;
		}
		CaptureOriginal();
		current = Resolve(preset);
		if (!current.apply)
		{
			return;
		}
		QualitySettings.shadowDistance = current.distance;
		QualitySettings.shadowCascades = current.cascades;
		QualitySettings.shadowResolution = current.resolution;
		QualitySettings.shadowProjection = ShadowProjection.StableFit;
		QualitySettings.shadowNearPlaneOffset = current.nearOffset;
		if (current.cascades == 2)
		{
			QualitySettings.shadowCascade2Split = current.cascade2;
		}
		else if (current.cascades == 4)
		{
			QualitySettings.shadowCascade4Split = current.cascade4;
		}
		QualitySettings.shadows = ShadowQuality.All;
		Log(current, preset);
	}

	public static void ApplySun(Light sun)
	{
		if (!current.apply || !current.highDefinition || sun == null || sun.type != LightType.Directional)
		{
			return;
		}
		if (!sunCaptured || capturedSun != sun)
		{
			if (sunCaptured && capturedSun != null)
			{
				RestoreSun(capturedSun);
			}
			capturedSun = sun;
			sunCustomResolution = sun.shadowCustomResolution;
			sunBias = sun.shadowBias;
			sunNormalBias = sun.shadowNormalBias;
			sunNearPlane = sun.shadowNearPlane;
			sunCaptured = true;
		}
		sun.shadowCustomResolution = current.customResolution;
		sun.shadowBias = current.bias;
		sun.shadowNormalBias = current.normalBias;
	}

	public static void RestoreSun(Light sun)
	{
		if (!sunCaptured || sun == null || sun != capturedSun)
		{
			return;
		}
		sun.shadowCustomResolution = sunCustomResolution;
		sun.shadowBias = sunBias;
		sun.shadowNormalBias = sunNormalBias;
		sun.shadowNearPlane = sunNearPlane;
		sunCaptured = false;
		capturedSun = null;
	}

	public static void RestoreGlobal()
	{
		if (!captured)
		{
			return;
		}
		QualitySettings.shadowDistance = originalDistance;
		QualitySettings.shadowCascades = originalCascades;
		QualitySettings.shadowResolution = originalResolution;
		QualitySettings.shadowProjection = originalProjection;
		QualitySettings.shadows = originalShadows;
		QualitySettings.shadowNearPlaneOffset = originalNearOffset;
		QualitySettings.shadowCascade2Split = originalCascade2;
		QualitySettings.shadowCascade4Split = originalCascade4;
		current = default;
		lastLog = null;
	}

	private static Settings Resolve(string preset)
	{
		string mode = RFOptGraphicsConfig.ShadowQuality;
		Settings result = default;
		if (mode == "performance")
		{
			result = NewSettings(120f, 2, ShadowResolution.High, 2f, 0.3f, default, highDefinition: false, 0, -1f, -1f);
		}
		else if (mode == "sharp")
		{
			result = NewSettings(200f, 4, ShadowResolution.VeryHigh, 1.5f, 0.3f, new Vector3(0.04f, 0.1f, 0.26f), highDefinition: true, 4096, 0.03f, 0.45f);
		}
		else if (mode == "balanced")
		{
			result = NewSettings(250f, 4, ShadowResolution.VeryHigh, 1.5f, 0.3f, new Vector3(0.06f, 0.15f, 0.4f), highDefinition: true, 4096, 0.03f, 0.45f);
		}
		else
		{
			switch (preset)
			{
			case "performance":
				result = NewSettings(60f, 2, ShadowResolution.Low, 2f, 0.3f, default, highDefinition: false, 0, -1f, -1f);
				break;
			case "balanced":
				result = NewSettings(120f, 2, ShadowResolution.Medium, 2f, 0.3f, default, highDefinition: false, 0, -1f, -1f);
				break;
			case "quality":
				result = NewSettings(200f, 4, ShadowResolution.VeryHigh, 1.5f, 0.3f, new Vector3(0.06f, 0.15f, 0.4f), highDefinition: true, 4096, 0.03f, 0.45f);
				break;
			case "extreme":
			case "cinematic":
			case "competitive":
			case "native+":
				result = NewSettings(250f, 4, ShadowResolution.VeryHigh, 1.5f, 0.3f, new Vector3(0.06f, 0.15f, 0.4f), highDefinition: true, 4096, 0.03f, 0.45f);
				break;
			default:
				result = default;
				break;
			}
		}
		if (RFOptGraphicsConfig.ShadowDistanceOverride > 0f)
		{
			result.distance = RFOptGraphicsConfig.ShadowDistanceOverride;
		}
		if (RFOptGraphicsConfig.ShadowResolutionOverride > 0)
		{
			int resolution = RFOptGraphicsConfig.ShadowResolutionOverride >= 4096 ? 4096 : 2048;
			result.resolution = resolution >= 4096 ? ShadowResolution.VeryHigh : ShadowResolution.High;
			result.highDefinition = resolution >= 4096;
			result.customResolution = result.highDefinition ? 4096 : 0;
			if (!result.highDefinition)
			{
				result.bias = -1f;
				result.normalBias = -1f;
			}
		}
		if (result.highDefinition)
		{
			if (RFOptGraphicsConfig.ShadowBiasOverride >= 0f)
			{
				result.bias = RFOptGraphicsConfig.ShadowBiasOverride;
			}
			if (RFOptGraphicsConfig.ShadowNormalBiasOverride >= 0f)
			{
				result.normalBias = RFOptGraphicsConfig.ShadowNormalBiasOverride;
			}
		}
		if (RFOptGraphicsConfig.ShadowNearOffsetOverride >= 0f)
		{
			result.nearOffset = RFOptGraphicsConfig.ShadowNearOffsetOverride;
		}
		return result;
	}

	private static Settings NewSettings(float distance, int cascades, ShadowResolution resolution, float nearOffset, float cascade2, Vector3 cascade4, bool highDefinition, int customResolution, float bias, float normalBias)
	{
		return new Settings
		{
			apply = true,
			distance = distance,
			cascades = cascades,
			resolution = resolution,
			nearOffset = nearOffset,
			cascade2 = cascade2,
			cascade4 = cascade4,
			highDefinition = highDefinition,
			customResolution = customResolution,
			bias = bias,
			normalBias = normalBias
		};
	}

	private static void Log(Settings settings, string preset)
	{
		int pixels = settings.resolution == ShadowResolution.VeryHigh ? 4096 : (settings.resolution == ShadowResolution.High ? 2048 : 1024);
		float firstCascadeMeters = settings.distance * (settings.cascades == 4 ? settings.cascade4.x : settings.cascade2);
		float firstCascadeTexelCm = firstCascadeMeters / (float)pixels * 100f;
		string text = string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2:0}|{3}|{4}|{5:0.00}|{6:0.00}|{7:0.00}|{8:0.00}|{9:0.00}", preset, RFOptGraphicsConfig.ShadowQuality, settings.distance, settings.cascades, settings.resolution, settings.nearOffset, settings.cascade4.x, settings.cascade4.y, settings.cascade4.z, settings.bias, settings.normalBias);
		if (text == lastLog)
		{
			return;
		}
		lastLog = text;
		Debug.Log("[RFOpt] shadow quality preset=" + preset + " mode=" + RFOptGraphicsConfig.ShadowQuality
			+ " dist=" + settings.distance.ToString("0.0", CultureInfo.InvariantCulture)
			+ " casc=" + settings.cascades
			+ " res=" + settings.resolution
			+ " near=" + settings.nearOffset.ToString("0.00", CultureInfo.InvariantCulture)
			+ " c4=" + settings.cascade4.x.ToString("0.00", CultureInfo.InvariantCulture) + "/" + settings.cascade4.y.ToString("0.00", CultureInfo.InvariantCulture) + "/" + settings.cascade4.z.ToString("0.00", CultureInfo.InvariantCulture)
			+ " firstM=" + firstCascadeMeters.ToString("0.00", CultureInfo.InvariantCulture)
			+ " texelCm=" + firstCascadeTexelCm.ToString("0.00", CultureInfo.InvariantCulture)
			+ " custom=" + settings.customResolution
			+ " bias=" + settings.bias.ToString("0.00", CultureInfo.InvariantCulture)
			+ " normal=" + settings.normalBias.ToString("0.00", CultureInfo.InvariantCulture)
			+ " hd=" + (settings.highDefinition ? 1 : 0));
	}
}