using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public static class RFOptVideoMenu
{
	private static readonly string[] Presets = new string[7] { "performance", "balanced", "quality", "extreme", "cinematic", "competitive", "game" };

	private static readonly string[] PresetLabels = new string[7] { "Performance", "Balanced", "Quality", "Extreme", "Cinematic", "Competitive", "Game (core graphics)" };

	private static readonly string[] ShadowLabels = new string[4] { "Auto", "Sharp", "Balanced", "Performance" };

	private static readonly string[] ShadowModes = new string[4] { "auto", "sharp", "balanced", "performance" };

	private static readonly string[] AaLabels = new string[10] { "Auto", "Off", "FXAA", "SMAA", "MSAA 2x", "MSAA 4x", "MSAA 8x", "TAA", "TAA High", "MSAA 8 + SMAA" };

	private static readonly string[] AAModes = new string[10] { "auto", "off", "fxaa", "smaa", "msaa2", "msaa4", "msaa8", "taa", "taahigh", "msaa8smaa" };

	private static readonly string[] MotionBlurLabels = new string[11] { "0%", "10%", "20%", "30%", "40%", "50%", "60%", "70%", "80%", "90%", "100%" };

	private static readonly int[] MotionBlurValues = new int[11] { 0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100 };

	private static readonly string[] FxLabels = new string[2] { "Off", "On" };

	private static readonly string[] GlossLabels = new string[3] { "Realistic", "Matte", "Original" };

	private static readonly string[] DisplayLabels = new string[3] { "Windowed", "Borderless", "Exclusive" };

	private static readonly List<string> refreshLabels = new List<string>();

	private static readonly List<int> refreshValues = new List<int>();

	private static readonly string[] UiScaleLabels = new string[5] { "80%", "90%", "100%", "110%", "125%" };

	private static readonly float[] UiScaleValues = new float[5] { 0.8f, 0.9f, 1f, 1.1f, 1.25f };

	private static bool injected;

	private static bool aoBound;

	private static bool aoPending;

	private static bool bloomBound;

	private static bool uiTestOpened;

	private static bool uiTestClosed;

	private static bool uiTestShot;

	private static float uiTestShotAt;

	private static bool prefTestDone;

	private static float aoBindAt;

	private static float nextTick;

	private static float layoutLogTime;

	private static Dropdown presetDropdown;

	private static Dropdown toolsDropdown;

	private static Dropdown shadowDropdown;

	private static Dropdown motionBlurDropdown;

	private static Dropdown aaDropdown;

	private static Dropdown weaponDepthDropdown;

	private static Dropdown fxDropdown;

	private static Dropdown bloomDropdown;

	private static Dropdown displayDropdown;

	private static Dropdown weaponGlossDropdown;

	private static Dropdown refreshDropdown;

	private static Dropdown uiScaleDropdown;

	private static RectTransform presetRow;

	private static RectTransform aaRow;

	private static RectTransform weaponDepthRow;

	private static RectTransform fxRow;

	private static RectTransform displayRow;

	private static RectTransform refreshRow;

	private static RectTransform uiScaleRow;

	private static RectTransform aoRowRect;

	private static Transform contentRoot;

	public static void Tick()
	{
		if (!RFOptGraphicsConfig.Enabled || !Options.IsInitialized() || Time.unscaledTime < nextTick)
		{
			return;
		}
		nextTick = Time.unscaledTime + 2f;
		try
		{
			if (injected && (Object)(object)presetDropdown != (Object)null)
			{
				BindAoIfReady();
				Sync();
				RunUiTest();
				RunPrefTest();
			}
			else
			{
				Inject();
			}
		}
		catch
		{
		}
	}

	private static void Inject()
	{
		Options instance = Options.instance;
		if ((Object)(object)instance == (Object)null || (Object)(object)instance.videoOptions == (Object)null)
		{
			return;
		}
		OptionDropdown[] componentsInChildren = ((Component)instance).GetComponentsInChildren<OptionDropdown>(true);
		OptionDropdown val = null;
		OptionDropdown val2 = null;
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			if (!((Object)(object)componentsInChildren[i] == (Object)null))
			{
				if ((int)componentsInChildren[i].id == 0)
				{
					val = componentsInChildren[i];
				}
				if ((int)componentsInChildren[i].id == 8)
				{
					val2 = componentsInChildren[i];
				}
				if ((int)componentsInChildren[i].id == 7)
				{
					bloomDropdown = ((Component)componentsInChildren[i]).GetComponentInChildren<Dropdown>(true);
				}
			}
		}
		if ((Object)(object)val == (Object)null)
		{
			return;
		}
		contentRoot = ((Component)val).transform.parent;
		if (toolsDropdown == null)
		{
			toolsDropdown = CloneRow(val, "RFOpt Tools", new[] { "Select action", "Cycle core preset", "Toggle graphics overlay", "Capture screenshot", "Compare core graphics" }, 0);
			if (toolsDropdown != null)
			{
				toolsDropdown.onValueChanged = new Dropdown.DropdownEvent();
				toolsDropdown.onValueChanged.AddListener(OnToolSelected);
			}
		}
		if ((Object)(object)presetDropdown == (Object)null)
		{
			presetDropdown = CloneRow(val, "Graphics Preset", PresetLabels, PresetIndex());
			if ((Object)(object)presetDropdown != (Object)null)
			{
				Transform parent = ((Component)presetDropdown).transform.parent;
				presetRow = (RectTransform)(object)((parent is RectTransform) ? parent : null);
				((UnityEvent<int>)(object)presetDropdown.onValueChanged).AddListener((UnityAction<int>)OnPresetChanged);
			}
		}
		if ((Object)(object)shadowDropdown == (Object)null)
		{
			shadowDropdown = CloneRow(val, "Shadow Quality", ShadowLabels, ShadowIndex());
			if ((Object)(object)shadowDropdown != (Object)null)
			{
				((UnityEvent<int>)(object)shadowDropdown.onValueChanged).AddListener((UnityAction<int>)OnShadowChanged);
			}
		}
		if ((Object)(object)motionBlurDropdown == (Object)null)
		{
			motionBlurDropdown = CloneRow(val, "Motion Blur", MotionBlurLabels, MotionBlurIndex());
			if ((Object)(object)motionBlurDropdown != (Object)null)
			{
				((UnityEvent<int>)(object)motionBlurDropdown.onValueChanged).AddListener((UnityAction<int>)OnMotionBlurChanged);
			}
		}
		if ((Object)(object)aaDropdown == (Object)null)
		{
			aaDropdown = CloneRow(val, "Advanced AA", AaLabels, AaIndex());
			if ((Object)(object)aaDropdown != (Object)null)
			{
				Transform parent2 = ((Component)aaDropdown).transform.parent;
				aaRow = (RectTransform)(object)((parent2 is RectTransform) ? parent2 : null);
				((UnityEvent<int>)(object)aaDropdown.onValueChanged).AddListener((UnityAction<int>)OnAaChanged);
			}
		}
		if ((Object)(object)weaponDepthDropdown == (Object)null)
		{
			weaponDepthDropdown = CloneRow(val, "Weapon Depth", FxLabels, WeaponDepthIndex());
			if ((Object)(object)weaponDepthDropdown != (Object)null)
			{
				Transform parent3 = ((Component)weaponDepthDropdown).transform.parent;
				weaponDepthRow = (RectTransform)(object)((parent3 is RectTransform) ? parent3 : null);
				((UnityEvent<int>)(object)weaponDepthDropdown.onValueChanged).AddListener((UnityAction<int>)OnWeaponDepthChanged);
			}
		}
		if ((Object)(object)weaponGlossDropdown == (Object)null)
		{
			weaponGlossDropdown = CloneRow(val, "Weapon Gloss", GlossLabels, GlossIndex());
			if ((Object)(object)weaponGlossDropdown != (Object)null)
			{
				((UnityEvent<int>)(object)weaponGlossDropdown.onValueChanged).AddListener((UnityAction<int>)OnWeaponGlossChanged);
			}
		}
		if ((Object)(object)fxDropdown == (Object)null)
		{
			fxDropdown = CloneRow(val, "Cinematic FX", FxLabels, FxIndex());
			if ((Object)(object)fxDropdown != (Object)null)
			{
				Transform parent4 = ((Component)fxDropdown).transform.parent;
				fxRow = (RectTransform)(object)((parent4 is RectTransform) ? parent4 : null);
				((UnityEvent<int>)(object)fxDropdown.onValueChanged).AddListener((UnityAction<int>)OnFxChanged);
			}
		}
		if ((Object)(object)bloomDropdown != (Object)null && !bloomBound)
		{
			bloomBound = true;
			((UnityEvent<int>)(object)bloomDropdown.onValueChanged).AddListener((UnityAction<int>)OnBloomChanged);
			bloomDropdown.SetValueWithoutNotify(BloomIndex());
			bloomDropdown.RefreshShownValue();
		}
		if ((Object)(object)displayDropdown == (Object)null)
		{
			displayDropdown = CloneRow(val, "Window Mode", DisplayLabels, DisplayIndex());
			if ((Object)(object)displayDropdown != (Object)null)
			{
				Transform parent5 = ((Component)displayDropdown).transform.parent;
				displayRow = (RectTransform)(object)((parent5 is RectTransform) ? parent5 : null);
				((UnityEvent<int>)(object)displayDropdown.onValueChanged).AddListener((UnityAction<int>)OnDisplayChanged);
			}
		}
		if ((Object)(object)refreshDropdown == (Object)null)
		{
			BuildRefreshOptions();
			refreshDropdown = CloneRow(val, "Refresh Rate", refreshLabels.ToArray(), RefreshIndex());
			if ((Object)(object)refreshDropdown != (Object)null)
			{
				Transform parent6 = ((Component)refreshDropdown).transform.parent;
				refreshRow = (RectTransform)(object)((parent6 is RectTransform) ? parent6 : null);
				((UnityEvent<int>)(object)refreshDropdown.onValueChanged).AddListener((UnityAction<int>)OnRefreshChanged);
			}
		}
		if ((Object)(object)uiScaleDropdown == (Object)null)
		{
			uiScaleDropdown = CloneRow(val, "UI Scale", UiScaleLabels, UiScaleIndex());
			if ((Object)(object)uiScaleDropdown != (Object)null)
			{
				Transform parent7 = ((Component)uiScaleDropdown).transform.parent;
				uiScaleRow = (RectTransform)(object)((parent7 is RectTransform) ? parent7 : null);
				((UnityEvent<int>)(object)uiScaleDropdown.onValueChanged).AddListener((UnityAction<int>)OnUiScaleChanged);
			}
		}
		if ((Object)(object)val2 != (Object)null && !aoBound && !aoPending)
		{
			aoPending = true;
			aoBindAt = Time.unscaledTime + 1.5f;
			((Component)val2).gameObject.SetActive(true);
			Transform transform = ((Component)val2).transform;
			aoRowRect = (RectTransform)(object)((transform is RectTransform) ? transform : null);
		}
		injected = true;
		Debug.Log((object)("[RFOpt] video menu injected preset=" + ((Object)(object)presetDropdown != (Object)null) + " shadow=" + ((Object)(object)shadowDropdown != (Object)null) + " mb=" + ((Object)(object)motionBlurDropdown != (Object)null) + " aa=" + ((Object)(object)aaDropdown != (Object)null) + " weaponDepth=" + ((Object)(object)weaponDepthDropdown != (Object)null) + " fx=" + ((Object)(object)fxDropdown != (Object)null) + " gloss=" + ((Object)(object)weaponGlossDropdown != (Object)null) + " bloom=" + ((Object)(object)bloomDropdown != (Object)null) + " ao=" + (aoPending || aoBound)));
		layoutLogTime = Time.unscaledTime + 2f;
	}

	private static void OnToolSelected(int action)
	{
		toolsDropdown.SetValueWithoutNotify(0);
		switch (action)
		{
			case 1: RFOptGraphics.CyclePreset(); break;
			case 2: RFOptOverlayBehaviour.ToggleOverlay(); break;
			case 3: RFOptGraphics.Screenshot(); break;
			case 4: RFOptGraphics.ToggleVanilla(); RFOptOverlayBehaviour.ShowPresetChange(); break;
		}
	}

	private static Dropdown CloneRow(OptionDropdown template, string label, string[] labels, int initial)
	{
		GameObject val = Object.Instantiate<GameObject>(((Component)template).gameObject, ((Component)template).transform.parent);
		((Object)val).name = "RFOpt " + label;
		val.transform.SetSiblingIndex(((Component)template).transform.GetSiblingIndex() + 1);
		val.SetActive(true);
		OptionDropdown component = val.GetComponent<OptionDropdown>();
		if ((Object)(object)component != (Object)null)
		{
			((Behaviour)component).enabled = false;
		}
		Text component2 = val.GetComponent<Text>();
		if ((Object)(object)component2 != (Object)null)
		{
			component2.text = label;
		}
		Dropdown componentInChildren = val.GetComponentInChildren<Dropdown>(true);
		if ((Object)(object)componentInChildren == (Object)null)
		{
			return null;
		}
		componentInChildren.ClearOptions();
		componentInChildren.AddOptions(new List<string>(labels));
		componentInChildren.SetValueWithoutNotify(Mathf.Clamp(initial, 0, labels.Length - 1));
		componentInChildren.RefreshShownValue();
		return componentInChildren;
	}

	private static void BindAoIfReady()
	{
		if (!aoPending || Time.unscaledTime < aoBindAt)
		{
			return;
		}
		aoPending = false;
		aoBound = true;
		Options instance = Options.instance;
		if ((Object)(object)instance == (Object)null)
		{
			return;
		}
		OptionDropdown[] componentsInChildren = ((Component)instance).GetComponentsInChildren<OptionDropdown>(true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			if (!((Object)(object)componentsInChildren[i] == (Object)null) && (int)componentsInChildren[i].id == 8)
			{
				Dropdown componentInChildren = ((Component)componentsInChildren[i]).GetComponentInChildren<Dropdown>(true);
				if (!((Object)(object)componentInChildren == (Object)null))
				{
					((UnityEvent<int>)(object)componentInChildren.onValueChanged).AddListener((UnityAction<int>)OnAoChanged);
					int valueWithoutNotify = DesiredAoQuality(componentInChildren);
					componentInChildren.SetValueWithoutNotify(valueWithoutNotify);
					componentInChildren.RefreshShownValue();
					break;
				}
			}
		}
	}

	private static int DesiredAoQuality(Dropdown dd)
	{
		int num = RFOptGraphicsConfig.AOQuality;
		if (num < 0)
		{
			switch (RFOptGraphicsConfig.Preset)
			{
			case "extreme":
			case "cinematic":
			case "competitive":
			case "native+":
				num = 3;
				break;
			case "quality":
				num = 3;
				break;
			case "balanced":
				num = 1;
				break;
			case "performance":
				num = 0;
				break;
			default:
				num = dd.value;
				break;
			}
		}
		return Mathf.Clamp(num, 0, dd.options.Count - 1);
	}

	private static void RunUiTest()
	{
		if (Environment.GetEnvironmentVariable("RFOPT_UITEST") != "1")
		{
			return;
		}
		if (!uiTestOpened && Time.unscaledTime > 5f)
		{
			uiTestOpened = true;
			uiTestShotAt = Time.unscaledTime + 2f;
			try
			{
				Options.Show();
				if ((Object)(object)Options.instance != (Object)null)
				{
					Options.instance.OpenTab(2);
				}
				Debug.Log((object)"[RFOpt] uitest video opened");
				return;
			}
			catch (Exception ex)
			{
				try
				{
					Debug.LogException(ex);
					return;
				}
				catch
				{
					return;
				}
			}
		}
		if (uiTestOpened && !uiTestShot && Time.unscaledTime > uiTestShotAt)
		{
			uiTestShot = true;
			try
			{
				RFOptGraphics.Screenshot("uitest_video");
				Debug.Log((object)"[RFOpt] uitest video shot");
				return;
			}
			catch
			{
				return;
			}
		}
		if (!uiTestOpened || uiTestClosed || !(Time.unscaledTime > 12f))
		{
			return;
		}
		uiTestClosed = true;
		try
		{
			if (Environment.GetEnvironmentVariable("RFOPT_UINOSAVE") == "1")
			{
				Debug.Log((object)"[RFOpt] uitest video left open (nosave)");
				return;
			}
			Options.SaveAndClose();
			Debug.Log((object)"[RFOpt] uitest video saved/closed");
		}
		catch (Exception ex2)
		{
			try
			{
				Debug.LogException(ex2);
			}
			catch
			{
			}
		}
	}

	private static void RunPrefTest()
	{
		string environmentVariable = Environment.GetEnvironmentVariable("RFOPT_PREFTEST");
		if (string.IsNullOrEmpty(environmentVariable) || prefTestDone)
		{
			return;
		}
		prefTestDone = true;
		if (environmentVariable == "write")
		{
			OnAaChanged(2);
			OnFxChanged(1);
			OnBloomChanged(1);
			OnAoChanged(4);
			OnUiScaleChanged(3);
			RFOptGraphics.SetPreset("quality");
			try
			{
				PlayerPrefs.Save();
			}
			catch
			{
			}
			Debug.Log((object)("[RFOpt] preftest wrote " + RFOptGraphicsConfig.Describe()));
		}
		else if (environmentVariable == "check")
		{
			Debug.Log((object)("[RFOpt] preftest loaded " + RFOptGraphicsConfig.Describe()));
		}
	}

	private static void Sync()
	{
		if (Time.unscaledTime >= layoutLogTime && contentRoot is RectTransform)
		{
			layoutLogTime = Time.unscaledTime + 60f;
			Transform val = contentRoot;
			RectTransform val2 = (RectTransform)(object)((val is RectTransform) ? val : null);
			Debug.Log((object)("[RFOpt] video layout content=" + ((object)val2.sizeDelta/*cast due to constrained. prefix*/).ToString() + " preset=" + (((Object)(object)presetRow != (Object)null) ? (((object)presetRow.anchoredPosition/*cast due to constrained. prefix*/).ToString() + "/" + ((object)presetRow.sizeDelta/*cast due to constrained. prefix*/).ToString()) : "-") + " aa=" + (((Object)(object)aaRow != (Object)null) ? (((object)aaRow.anchoredPosition/*cast due to constrained. prefix*/).ToString() + "/" + ((object)aaRow.sizeDelta/*cast due to constrained. prefix*/).ToString()) : "-") + " weaponDepth=" + (((Object)(object)weaponDepthRow != (Object)null) ? (((object)weaponDepthRow.anchoredPosition/*cast due to constrained. prefix*/).ToString() + "/" + ((object)weaponDepthRow.sizeDelta/*cast due to constrained. prefix*/).ToString()) : "-") + " gloss=" + (((Object)(object)weaponGlossDropdown != (Object)null) ? (((object)((RectTransform)((Component)weaponGlossDropdown).transform.parent).anchoredPosition/*cast due to constrained. prefix*/).ToString() + "/" + ((object)((RectTransform)((Component)weaponGlossDropdown).transform.parent).sizeDelta/*cast due to constrained. prefix*/).ToString()) : "-") + " fx=" + (((Object)(object)fxRow != (Object)null) ? (((object)fxRow.anchoredPosition/*cast due to constrained. prefix*/).ToString() + "/" + ((object)fxRow.sizeDelta/*cast due to constrained. prefix*/).ToString()) : "-") + " display=" + (((Object)(object)displayRow != (Object)null) ? (((object)displayRow.anchoredPosition/*cast due to constrained. prefix*/).ToString() + "/" + ((object)displayRow.sizeDelta/*cast due to constrained. prefix*/).ToString()) : "-") + " refresh=" + (((Object)(object)refreshRow != (Object)null) ? (((object)refreshRow.anchoredPosition/*cast due to constrained. prefix*/).ToString() + "/" + ((object)refreshRow.sizeDelta/*cast due to constrained. prefix*/).ToString()) : "-") + " uiscale=" + (((Object)(object)uiScaleRow != (Object)null) ? (((object)uiScaleRow.anchoredPosition/*cast due to constrained. prefix*/).ToString() + "/" + ((object)uiScaleRow.sizeDelta/*cast due to constrained. prefix*/).ToString()) : "-") + " ao=" + (((Object)(object)aoRowRect != (Object)null && ((Component)aoRowRect).gameObject.activeSelf) ? (((object)aoRowRect.anchoredPosition/*cast due to constrained. prefix*/).ToString() + "/" + ((object)aoRowRect.sizeDelta/*cast due to constrained. prefix*/).ToString()) : "hidden")));
		}
		if ((Object)(object)presetDropdown != (Object)null)
		{
			int num = PresetIndex();
			if (presetDropdown.value != num)
			{
				presetDropdown.SetValueWithoutNotify(num);
				presetDropdown.RefreshShownValue();
			}
		}
		if ((Object)(object)shadowDropdown != (Object)null)
		{
			int shadowIndex = ShadowIndex();
			if (shadowDropdown.value != shadowIndex)
			{
				shadowDropdown.SetValueWithoutNotify(shadowIndex);
				shadowDropdown.RefreshShownValue();
			}
		}
		if ((Object)(object)motionBlurDropdown != (Object)null)
		{
			int motionBlurIndex = MotionBlurIndex();
			SetCapabilityLabel(motionBlurDropdown, RFOptGpu.MotionVectors || motionBlurIndex == 0
				? "Motion Blur" : "Motion Blur (active: off, no vectors)");
			if (motionBlurDropdown.value != motionBlurIndex)
			{
				motionBlurDropdown.SetValueWithoutNotify(motionBlurIndex);
				motionBlurDropdown.RefreshShownValue();
			}
		}
		if ((Object)(object)aaDropdown != (Object)null)
		{
			int num2 = AaIndex();
			string aaLabel = "Advanced AA";
			if (RFOptGraphicsConfig.TAA && !RFOptGpu.TemporalAA)
				aaLabel = "Advanced AA (TAA unavailable)";
			else if (!RFOptGraphicsConfig.TAA && RFOptGraphicsConfig.MSAA > RFOptGpu.EffectiveMSAA())
				aaLabel = "Advanced AA (active MSAA: " + RFOptGpu.EffectiveMSAA() + "x)";
			SetCapabilityLabel(aaDropdown, aaLabel);
			if (aaDropdown.value != num2)
			{
				aaDropdown.SetValueWithoutNotify(num2);
				aaDropdown.RefreshShownValue();
			}
		}
		if ((Object)(object)weaponDepthDropdown != (Object)null)
		{
			int num3 = WeaponDepthIndex();
			if (weaponDepthDropdown.value != num3)
			{
				weaponDepthDropdown.SetValueWithoutNotify(num3);
				weaponDepthDropdown.RefreshShownValue();
			}
		}
		if ((Object)(object)fxDropdown != (Object)null)
		{
			int num4 = FxIndex();
			if (fxDropdown.value != num4)
			{
				fxDropdown.SetValueWithoutNotify(num4);
				fxDropdown.RefreshShownValue();
			}
		}
		if ((Object)(object)weaponGlossDropdown != (Object)null)
		{
			int num5 = GlossIndex();
			if (weaponGlossDropdown.value != num5)
			{
				weaponGlossDropdown.SetValueWithoutNotify(num5);
				weaponGlossDropdown.RefreshShownValue();
			}
		}
		if ((Object)(object)bloomDropdown != (Object)null)
		{
			int num6 = BloomIndex();
			if (bloomDropdown.value != num6)
			{
				bloomDropdown.SetValueWithoutNotify(num6);
				bloomDropdown.RefreshShownValue();
			}
		}
		if ((Object)(object)displayDropdown != (Object)null)
		{
			int num7 = DisplayIndex();
			if (displayDropdown.value != num7)
			{
				displayDropdown.SetValueWithoutNotify(num7);
				displayDropdown.RefreshShownValue();
			}
		}
		if ((Object)(object)refreshDropdown != (Object)null)
		{
			int num8 = RefreshIndex();
			if (refreshDropdown.value != num8)
			{
				refreshDropdown.SetValueWithoutNotify(num8);
				refreshDropdown.RefreshShownValue();
			}
		}
		if ((Object)(object)uiScaleDropdown != (Object)null)
		{
			int num9 = UiScaleIndex();
			if (uiScaleDropdown.value != num9)
			{
				uiScaleDropdown.SetValueWithoutNotify(num9);
				uiScaleDropdown.RefreshShownValue();
			}
		}
		if (!aoBound)
		{
			return;
		}
		Options instance = Options.instance;
		if (!((Object)(object)instance != (Object)null))
		{
			return;
		}
		OptionDropdown[] componentsInChildren = ((Component)instance).GetComponentsInChildren<OptionDropdown>(true);
		for (int i = 0; i < componentsInChildren.Length; i++)
		{
			if ((Object)(object)componentsInChildren[i] == (Object)null || (int)componentsInChildren[i].id != 8)
			{
				continue;
			}
			Dropdown componentInChildren = ((Component)componentsInChildren[i]).GetComponentInChildren<Dropdown>(true);
			if (!((Object)(object)componentInChildren == (Object)null))
			{
				int num10 = DesiredAoQuality(componentInChildren);
				if (componentInChildren.value != num10)
				{
					componentInChildren.SetValueWithoutNotify(num10);
					componentInChildren.RefreshShownValue();
				}
			}
		}
	}

	private static int PresetIndex()
	{
		int num = Array.IndexOf(Presets, RFOptGraphicsConfig.Preset);
		if (num >= 0)
		{
			return num;
		}
		return Presets.Length - 1;
	}

	private static int ShadowIndex()
	{
		int num = Array.IndexOf(ShadowModes, RFOptGraphicsConfig.ShadowQuality);
		return num >= 0 ? num : 0;
	}

	private static int AaIndex()
	{
		int num = Array.IndexOf(AAModes, RFOptGraphicsConfig.AAMode);
		return num >= 0 ? num : 0;
	}

	private static void SetCapabilityLabel(Dropdown row, string value)
	{
		Text label = row.transform.parent.GetComponent<Text>();
		if (label && label.text != value) label.text = value;
	}

	private static int MotionBlurIndex()
	{
		int amount = Mathf.Clamp(RFOptGraphicsConfig.MotionBlurAmount, 0, 100);
		return Mathf.Clamp(Mathf.RoundToInt(amount / 10f), 0, MotionBlurValues.Length - 1);
	}

	private static int WeaponDepthIndex()
	{
		return RFOptGraphicsConfig.WeaponDepth ? 1 : 0;
	}

	private static int BloomIndex()
	{
		if (RFOptGraphicsConfig.Bloom >= 0)
		{
			return Mathf.Clamp(RFOptGraphicsConfig.Bloom, 0, 2);
		}
		string preset = RFOptGraphicsConfig.Preset;
		if (preset == "performance")
		{
			return 0;
		}
		if (preset == "balanced")
		{
			return 1;
		}
		return 2;
	}

	private static int GlossIndex()
	{
		if (RFOptGraphicsConfig.WeaponGloss == 2)
		{
			return 1;
		}
		if (RFOptGraphicsConfig.WeaponGloss == 0)
		{
			return 2;
		}
		return 0;
	}

	private static int FxIndex()
	{
		if (RFOptGraphicsConfig.CinematicFx >= 0)
		{
			return (RFOptGraphicsConfig.CinematicFx > 0) ? 1 : 0;
		}
		return (RFOptGraphicsConfig.Preset == "cinematic") ? 1 : 0;
	}

	private static int UiScaleIndex()
	{
		float uiScale = RFOptGraphicsConfig.UiScale;
		int result = 2;
		float num = float.MaxValue;
		for (int i = 0; i < UiScaleValues.Length; i++)
		{
			float num2 = Mathf.Abs(UiScaleValues[i] - uiScale);
			if (num2 < num)
			{
				num = num2;
				result = i;
			}
		}
		return result;
	}

	private static int DisplayIndex()
	{
		if (RFOptGraphicsConfig.DisplayMode >= 0)
		{
			return Mathf.Clamp(RFOptGraphicsConfig.DisplayMode, 0, 2);
		}
		if ((int)Screen.fullScreenMode == 0)
		{
			return 2;
		}
		if ((int)Screen.fullScreenMode == 1)
		{
			return 1;
		}
		return 0;
	}

	private static int RefreshIndex()
	{
		if (RFOptGraphicsConfig.RefreshRate > 0)
		{
			int num = refreshValues.IndexOf(RFOptGraphicsConfig.RefreshRate);
			if (num >= 0)
			{
				return num;
			}
		}
		return 0;
	}

	private static void BuildRefreshOptions()
	{
		refreshLabels.Clear();
		refreshValues.Clear();
		refreshLabels.Add("Current");
		refreshValues.Add(-1);
		List<int> list = new List<int>();
		Resolution[] resolutions = Screen.resolutions;
		for (int i = 0; i < resolutions.Length; i++)
		{
			int refreshRate = resolutions[i].refreshRate;
			if (refreshRate > 0 && !list.Contains(refreshRate))
			{
				list.Add(refreshRate);
			}
		}
		list.Sort();
		for (int j = 0; j < list.Count; j++)
		{
			refreshValues.Add(list[j]);
			refreshLabels.Add(list[j] + " Hz");
		}
	}

	private static void OnPresetChanged(int index)
	{
		if (index >= 0 && index < Presets.Length)
		{
			RFOptGraphics.SetPreset(Presets[index]);
		}
	}

	private static void OnShadowChanged(int index)
	{
		if (index >= 0 && index < ShadowModes.Length)
		{
			RFOptGraphicsConfig.SetShadowQuality(ShadowModes[index]);
			Debug.Log("[RFOpt] shadow menu -> " + ShadowModes[index]);
		}
	}

	private static void OnAaChanged(int index)
	{
		if (index >= 0 && index < AAModes.Length)
		{
			RFOptGraphicsConfig.SetAAMode(AAModes[index]);
			Debug.Log("[RFOpt] AA menu -> " + AAModes[index]);
		}
	}

	private static void OnMotionBlurChanged(int index)
	{
		if (index >= 0 && index < MotionBlurValues.Length)
		{
			RFOptGraphicsConfig.SetMotionBlurAmount(MotionBlurValues[index]);
			Debug.Log("[RFOpt] motion blur menu -> " + MotionBlurValues[index] + "%");
		}
	}

	private static void OnWeaponDepthChanged(int index)
	{
		RFOptWeaponDepth.SetEnabled(index == 1);
		RFOptWeaponDepth.LogState();
		RFOptGraphics.RequestApply();
	}

	private static void OnBloomChanged(int index)
	{
		RFOptGraphicsConfig.SetBloom(index);
		RFOptGraphics.RequestApply();
	}

	private static void OnWeaponGlossChanged(int index)
	{
		RFOptGraphicsConfig.SetWeaponGloss((index == 1) ? 2 : ((index != 2) ? 1 : 0));
		RFOptGraphics.RequestApply();
	}

	private static void OnFxChanged(int index)
	{
		RFOptGraphicsConfig.SetCinematicFx(index);
		if (index == 0)
		{
			RFOptGraphicsConfig.DOF = false;
			RFOptGraphicsConfig.Vignette = false;
			RFOptGraphicsConfig.Grain = false;
			RFOptGraphicsConfig.CA = false;
		}
		RFOptGraphics.RequestApply();
	}

	private static void OnDisplayChanged(int index)
	{
		RFOptGraphicsConfig.SetDisplayMode(index);
		RFOptGraphics.RequestApply();
	}

	private static void OnUiScaleChanged(int index)
	{
		if (index >= 0 && index < UiScaleValues.Length)
		{
			RFOptGraphicsConfig.SetUiScale(UiScaleValues[index]);
			RFOptGraphics.RequestApply();
		}
	}

	private static void OnRefreshChanged(int index)
	{
		if (index >= 0 && index < refreshValues.Count)
		{
			RFOptGraphicsConfig.SetRefreshRate(refreshValues[index]);
			RFOptGraphics.RequestApply();
		}
	}

	private static void OnAoChanged(int index)
	{
		RFOptGraphicsConfig.SetAOQuality(index);
		RFOptGraphics.RequestApply();
	}
}
