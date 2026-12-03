using System;
using UnityEngine;

public class RFOptOverlayBehaviour : MonoBehaviour
{
	private static bool visible;

	private bool envShown;

	private static float toastUntil;

	internal static void ToggleOverlay()
	{
		visible = !visible;
	}

	internal static void ShowPresetChange()
	{
		toastUntil = Time.unscaledTime + 2.5f;
	}

	private void Update()
	{
		if (!envShown && Environment.GetEnvironmentVariable("RFOPT_OVERLAY") == "1")
		{
			envShown = true;
			visible = true;
		}
		RFOptFxTest.Tick();
	}

	private void OnGUI()
	{
		if (Time.unscaledTime < toastUntil)
		{
			GUI.Box(new Rect(12f, 210f, 385f, 44f), "RFOpt core preset: " + RFOptGraphics.CurrentPreset + "\nAA, shadows, scene detail, UI, weapon visuals and post FX");
		}
		if (visible)
		{
			Rect val = new Rect(12f, 12f, 430f, 190f);
			GUI.Box(val, "RFOpt Graphics");
			GUILayout.BeginArea(new Rect(val.x + 8f, val.y + 24f, val.width - 16f, val.height - 30f));
			GUILayout.Label("Video > RFOpt Tools", Array.Empty<GUILayoutOption>());
			GUILayout.Label("Core preset controls AA, shadows, detail, UI and effects", Array.Empty<GUILayoutOption>());
			GUILayout.Label("Preset: " + RFOptGraphicsConfig.Preset, Array.Empty<GUILayoutOption>());
			GUILayout.Label("LOD " + QualitySettings.lodBias.ToString("0.00") + "  shadow " + QualitySettings.shadowDistance.ToString("0") + "m  casc " + QualitySettings.shadowCascades + "  res " + ((object)QualitySettings.shadowResolution/*cast due to constrained. prefix*/).ToString(), Array.Empty<GUILayoutOption>());
			GUILayout.Label("Draw " + Options.maxDrawDistance.ToString("0") + "  MSAA " + QualitySettings.antiAliasing + "  TAA " + (RFOptGraphicsConfig.TAA ? "on" : "off"), Array.Empty<GUILayoutOption>());
			GUILayout.Label("AO " + ((RFOptGraphicsConfig.AOQuality >= 0) ? RFOptGraphicsConfig.AOQuality.ToString() : "preset") + "  Bloom " + ((RFOptGraphicsConfig.Bloom >= 0) ? RFOptGraphicsConfig.Bloom.ToString() : "preset") + "  SSR " + (RFOptGraphicsConfig.SSR ? "on" : "off"), Array.Empty<GUILayoutOption>());
			GUILayout.Label("Weapon depth " + (RFOptGraphicsConfig.WeaponDepth ? "shared" : "separate"), Array.Empty<GUILayoutOption>());
			GUILayout.Label("DOF " + (RFOptGraphicsConfig.DOF ? "on" : "off") + "  MB " + RFOptGraphicsConfig.MotionBlurAmount + "%  AA " + RFOptGraphicsConfig.AAMode + "  Vignette " + (RFOptGraphicsConfig.Vignette ? "on" : "off") + "  Grain " + (RFOptGraphicsConfig.Grain ? "on" : "off") + "  CA " + (RFOptGraphicsConfig.CA ? "on" : "off"), Array.Empty<GUILayoutOption>());
			GUILayout.EndArea();
		}
	}
}
