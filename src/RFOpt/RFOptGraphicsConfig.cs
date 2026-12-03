using System;
using System.Globalization;
using System.IO;
using UnityEngine;

public static class RFOptGraphicsConfig
{
	public static bool Enabled = true;

	public static string Preset = "game";

	public static string ShadowQuality = "auto";

	public static float ShadowDistanceOverride;

	public static int ShadowResolutionOverride;

	public static float ShadowBiasOverride = -1f;

	public static float ShadowNormalBiasOverride = -1f;

	public static float ShadowNearOffsetOverride = -1f;

	public static bool Loaded;

	public static bool Diag;

	public static int MSAA;

	public static bool TAA;

	public static int AO = -1;

	public static int AOQuality = -1;

	public static float AOIntensity = -1f;

	public static float AORadius = -1f;

	public static int Bloom = -1;

	public static int CinematicFx = -1;

	public static bool SSR;

	public static bool DOF;

	public static bool MotionBlur;

	public static int MotionBlurAmount;

	public static int MotionBlurRadius = 10;

	public static string AAMode = "auto";

	public static string PostAA = "auto";

	public static bool TAAHigh;

	public static bool Vignette;

	public static bool Grain;

	public static bool CA;

	public static float RenderScale = 1f;

	public static int DisplayMode = -1;

	public static int RefreshRate = -1;

	public static float UiScale = 1f;

	public static bool WeaponDepth;

	public static int WeaponGloss = 1;

	public static bool WeaponBalance = true;

	public static bool IsGame => Preset == "game";

	public static void Load()
	{
		if (Loaded)
		{
			return;
		}
		Loaded = true;
		Enabled = true;
		Preset = "game";
		ShadowQuality = "auto";
		ShadowDistanceOverride = 0f;
		ShadowResolutionOverride = 0;
		ShadowBiasOverride = -1f;
		ShadowNormalBiasOverride = -1f;
		ShadowNearOffsetOverride = -1f;
		Diag = false;
		MSAA = 0;
		TAA = false;
		AOQuality = -1;
		AO = -1;
		AOIntensity = -1f;
		AORadius = -1f;
		Bloom = -1;
		CinematicFx = -1;
		SSR = false;
		DOF = false;
		MotionBlur = false;
		MotionBlurAmount = 0;
		MotionBlurRadius = 10;
		AAMode = "auto";
		PostAA = "auto";
		TAAHigh = false;
		Vignette = false;
		Grain = false;
		CA = false;
		RenderScale = 1f;
		DisplayMode = -1;
		RefreshRate = -1;
		UiScale = 1f;
		WeaponDepth = false;
		WeaponGloss = 1;
		WeaponBalance = true;
		try
		{
			string text = ConfigPath();
			if (text != null && File.Exists(text))
			{
				string[] array = File.ReadAllLines(text);
				for (int i = 0; i < array.Length; i++)
				{
					string text2 = array[i].Trim();
					if (text2.Length == 0 || text2[0] == '#' || text2[0] == ';')
					{
						continue;
					}
					int num = text2.IndexOf('=');
					if (num > 0)
					{
						string text3 = text2.Substring(0, num).Trim().ToLowerInvariant();
						string text4 = text2.Substring(num + 1).Trim();
						switch (text3)
						{
						case "graphicsenabled":
							Enabled = ParseBool(text4, Enabled);
							break;
						case "graphicspreset":
							Preset = NormalizePreset(text4);
							break;
						case "graphicsshadowquality":
							ShadowQuality = NormalizeShadowQuality(text4);
							break;
						case "graphicsshadowdistance":
							ShadowDistanceOverride = ParseFloat(text4, ShadowDistanceOverride);
							break;
						case "graphicsshadowresolution":
							ShadowResolutionOverride = ParseInt(text4, ShadowResolutionOverride);
							break;
						case "graphicsshadowbias":
							ShadowBiasOverride = ParseFloat(text4, ShadowBiasOverride);
							break;
						case "graphicsshadownormalbias":
							ShadowNormalBiasOverride = ParseFloat(text4, ShadowNormalBiasOverride);
							break;
						case "graphicsshadownearoffset":
							ShadowNearOffsetOverride = ParseFloat(text4, ShadowNearOffsetOverride);
							break;
						case "graphicsdiag":
							Diag = ParseBool(text4, Diag);
							break;
						case "graphicsmsaa":
							MSAA = ParseInt(text4, MSAA);
							break;
						case "graphicstaa":
							TAA = ParseBool(text4, TAA);
							break;
						case "graphicsaoquality":
							AOQuality = ParseInt(text4, AOQuality);
							break;
						case "graphicsao":
							AO = ParseInt(text4, AO);
							break;
						case "graphicsaointensity":
							AOIntensity = ParseFloat(text4, AOIntensity);
							break;
						case "graphicsaoradius":
							AORadius = ParseFloat(text4, AORadius);
							break;
						case "graphicsbloom":
							Bloom = ParseInt(text4, Bloom);
							break;
						case "graphicscinematicfx":
							CinematicFx = ParseInt(text4, CinematicFx);
							break;
						case "graphicsssr":
							SSR = ParseBool(text4, SSR);
							break;
						case "graphicsdof":
							DOF = ParseBool(text4, DOF);
							break;
						case "graphicsmotionblur":
							MotionBlur = ParseBool(text4, MotionBlur);
							break;
						case "graphicsmotionbluramount":
							MotionBlurAmount = Mathf.Clamp(ParseInt(text4, MotionBlurAmount), 0, 100);
							break;
						case "graphicsmotionblurradius":
							MotionBlurRadius = Mathf.Clamp(ParseInt(text4, MotionBlurRadius), 5, 20);
							break;
						case "graphicsaa":
							AAMode = NormalizeAA(text4);
							break;
						case "graphicsvignette":
							Vignette = ParseBool(text4, Vignette);
							break;
						case "graphicsgrain":
							Grain = ParseBool(text4, Grain);
							break;
						case "graphicsca":
							CA = ParseBool(text4, CA);
							break;
						case "graphicsrenderscale":
							RenderScale = ParseFloat(text4, RenderScale);
							break;
						case "graphicsdisplaymode":
							DisplayMode = ParseInt(text4, DisplayMode);
							break;
						case "graphicsrefreshrate":
							RefreshRate = ParseInt(text4, RefreshRate);
							break;
						case "graphicsuiscale":
							UiScale = ParseFloat(text4, UiScale);
							break;
						case "graphicsweapondepth":
							WeaponDepth = ParseBool(text4, WeaponDepth);
							break;
						case "graphicsweapongloss":
							WeaponGloss = ParseInt(text4, WeaponGloss);
							break;
						case "weaponbalance":
							WeaponBalance = ParseBool(text4, WeaponBalance);
							break;
						}
					}
				}
			}
		}
		catch
		{
		}
		string environmentVariable = Environment.GetEnvironmentVariable("RFOPT_GRAPHICS");
		if (environmentVariable != null)
		{
			Preset = NormalizePreset(environmentVariable);
		}
		else
		{
			try
			{
				if (PlayerPrefs.HasKey("rfopt.graphicsPreset"))
				{
					Preset = NormalizePreset(PlayerPrefs.GetString("rfopt.graphicsPreset"));
				}
				if (PlayerPrefs.HasKey("rfopt.shadowQuality"))
				{
					ShadowQuality = NormalizeShadowQuality(PlayerPrefs.GetString("rfopt.shadowQuality"));
				}
				if (PlayerPrefs.HasKey("rfopt.shadowDistance"))
				{
					ShadowDistanceOverride = PlayerPrefs.GetFloat("rfopt.shadowDistance");
				}
				if (PlayerPrefs.HasKey("rfopt.shadowResolution"))
				{
					ShadowResolutionOverride = PlayerPrefs.GetInt("rfopt.shadowResolution");
				}
				if (PlayerPrefs.HasKey("rfopt.shadowBias"))
				{
					ShadowBiasOverride = PlayerPrefs.GetFloat("rfopt.shadowBias");
				}
				if (PlayerPrefs.HasKey("rfopt.shadowNormalBias"))
				{
					ShadowNormalBiasOverride = PlayerPrefs.GetFloat("rfopt.shadowNormalBias");
				}
				if (PlayerPrefs.HasKey("rfopt.shadowNearOffset"))
				{
					ShadowNearOffsetOverride = PlayerPrefs.GetFloat("rfopt.shadowNearOffset");
				}
				if (PlayerPrefs.HasKey("rfopt.msaa"))
				{
					MSAA = PlayerPrefs.GetInt("rfopt.msaa");
				}
				if (PlayerPrefs.HasKey("rfopt.taa"))
				{
					TAA = PlayerPrefs.GetInt("rfopt.taa") == 1;
				}
				if (PlayerPrefs.HasKey("rfopt.aa"))
				{
					AAMode = NormalizeAA(PlayerPrefs.GetString("rfopt.aa"));
				}
				if (PlayerPrefs.HasKey("rfopt.motionBlurAmount"))
				{
					MotionBlurAmount = Mathf.Clamp(PlayerPrefs.GetInt("rfopt.motionBlurAmount"), 0, 100);
				}
				if (PlayerPrefs.HasKey("rfopt.motionBlurRadius"))
				{
					MotionBlurRadius = Mathf.Clamp(PlayerPrefs.GetInt("rfopt.motionBlurRadius"), 5, 20);
				}
				if (PlayerPrefs.HasKey("rfopt.weaponDepth"))
				{
					WeaponDepth = PlayerPrefs.GetInt("rfopt.weaponDepth") == 1;
				}
				if (PlayerPrefs.HasKey("rfopt.aoQuality"))
				{
					AOQuality = PlayerPrefs.GetInt("rfopt.aoQuality");
				}
				if (PlayerPrefs.HasKey("rfopt.ao"))
				{
					AO = PlayerPrefs.GetInt("rfopt.ao");
				}
				if (PlayerPrefs.HasKey("rfopt.aoIntensity"))
				{
					AOIntensity = PlayerPrefs.GetFloat("rfopt.aoIntensity");
				}
				if (PlayerPrefs.HasKey("rfopt.aoRadius"))
				{
					AORadius = PlayerPrefs.GetFloat("rfopt.aoRadius");
				}
				if (PlayerPrefs.HasKey("rfopt.bloom"))
				{
					Bloom = PlayerPrefs.GetInt("rfopt.bloom");
				}
				if (PlayerPrefs.HasKey("rfopt.cinematicfx"))
				{
					CinematicFx = PlayerPrefs.GetInt("rfopt.cinematicfx");
				}
				if (PlayerPrefs.HasKey("rfopt.displayMode"))
				{
					DisplayMode = PlayerPrefs.GetInt("rfopt.displayMode");
				}
				if (PlayerPrefs.HasKey("rfopt.refreshRate"))
				{
					RefreshRate = PlayerPrefs.GetInt("rfopt.refreshRate");
				}
				if (PlayerPrefs.HasKey("rfopt.uiScale"))
				{
					UiScale = PlayerPrefs.GetFloat("rfopt.uiScale");
				}
				if (PlayerPrefs.HasKey("rfopt.weaponGloss"))
				{
					WeaponGloss = PlayerPrefs.GetInt("rfopt.weaponGloss");
				}
			}
			catch
			{
			}
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SHADOWQUALITY");
		if (environmentVariable != null)
		{
			ShadowQuality = NormalizeShadowQuality(environmentVariable);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SHADOWDISTANCE");
		if (environmentVariable != null)
		{
			ShadowDistanceOverride = ParseFloat(environmentVariable, ShadowDistanceOverride);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SHADOWRESOLUTION");
		if (environmentVariable != null)
		{
			ShadowResolutionOverride = ParseInt(environmentVariable, ShadowResolutionOverride);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SHADOWBIAS");
		if (environmentVariable != null)
		{
			ShadowBiasOverride = ParseFloat(environmentVariable, ShadowBiasOverride);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SHADOWNORMALBIAS");
		if (environmentVariable != null)
		{
			ShadowNormalBiasOverride = ParseFloat(environmentVariable, ShadowNormalBiasOverride);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SHADOWNEAROFFSET");
		if (environmentVariable != null)
		{
			ShadowNearOffsetOverride = ParseFloat(environmentVariable, ShadowNearOffsetOverride);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_GRAPHICSENABLED");
		if (environmentVariable != null)
		{
			Enabled = ParseBool(environmentVariable, Enabled);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_GFXDIAG");
		if (environmentVariable != null)
		{
			Diag = ParseBool(environmentVariable, Diag);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_MSAA");
		if (environmentVariable != null)
		{
			MSAA = ParseInt(environmentVariable, MSAA);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_TAA");
		if (environmentVariable != null)
		{
			TAA = ParseBool(environmentVariable, TAA);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AOQUALITY");
		if (environmentVariable != null)
		{
			AOQuality = ParseInt(environmentVariable, AOQuality);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AO");
		if (environmentVariable != null)
		{
			AO = ParseInt(environmentVariable, AO);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AOINTENSITY");
		if (environmentVariable != null)
		{
			AOIntensity = ParseFloat(environmentVariable, AOIntensity);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AORADIUS");
		if (environmentVariable != null)
		{
			AORadius = ParseFloat(environmentVariable, AORadius);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_BLOOM");
		if (environmentVariable != null)
		{
			Bloom = ParseInt(environmentVariable, Bloom);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_CINEMATICFX");
		if (environmentVariable != null)
		{
			CinematicFx = ParseInt(environmentVariable, CinematicFx);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SSR");
		if (environmentVariable != null)
		{
			SSR = ParseBool(environmentVariable, SSR);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_DOF");
		if (environmentVariable != null)
		{
			DOF = ParseBool(environmentVariable, DOF);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_MOTIONBLUR");
		if (environmentVariable != null)
		{
			MotionBlur = ParseBool(environmentVariable, MotionBlur);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_MOTIONBLURAMOUNT");
		if (environmentVariable != null)
		{
			MotionBlurAmount = Mathf.Clamp(ParseInt(environmentVariable, MotionBlurAmount), 0, 100);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_MOTIONBLURRADIUS");
		if (environmentVariable != null)
		{
			MotionBlurRadius = Mathf.Clamp(ParseInt(environmentVariable, MotionBlurRadius), 5, 20);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AA");
		if (environmentVariable != null)
		{
			AAMode = NormalizeAA(environmentVariable);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_VIGNETTE");
		if (environmentVariable != null)
		{
			Vignette = ParseBool(environmentVariable, Vignette);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_GRAIN");
		if (environmentVariable != null)
		{
			Grain = ParseBool(environmentVariable, Grain);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_CA");
		if (environmentVariable != null)
		{
			CA = ParseBool(environmentVariable, CA);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_RENDERSCALE");
		if (environmentVariable != null)
		{
			RenderScale = ParseFloat(environmentVariable, RenderScale);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_DISPLAYMODE");
		if (environmentVariable != null)
		{
			DisplayMode = ParseInt(environmentVariable, DisplayMode);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_REFRESHRATE");
		if (environmentVariable != null)
		{
			RefreshRate = ParseInt(environmentVariable, RefreshRate);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_UISCALE");
		if (environmentVariable != null)
		{
			UiScale = ParseFloat(environmentVariable, UiScale);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_WEAPONDEPTH");
		if (environmentVariable != null)
		{
			WeaponDepth = ParseBool(environmentVariable, WeaponDepth);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_WPNGLOSS");
		if (environmentVariable != null)
		{
			WeaponGloss = ParseInt(environmentVariable, WeaponGloss);
		}
		if (MotionBlurAmount == 0 && MotionBlur)
		{
			MotionBlurAmount = 50;
		}
		ApplyAAModeFields();
	}

	public static void SetPreset(string value, bool persist = true)
	{
		Preset = NormalizePreset(value);
		if (!persist)
		{
			return;
		}
		try
		{
			PlayerPrefs.SetString("rfopt.graphicsPreset", Preset);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetShadowQuality(string value, bool persist = true)
	{
		ShadowQuality = NormalizeShadowQuality(value);
		try
		{
			RFOptShadowQuality.ApplyGlobal(RFOptGraphicsConfig.Preset);
			RFOptLegacyLighting.ApplyShadowQuality();
		}
		catch
		{
		}
		RFOptGraphics.RequestApply();
		if (!persist)
		{
			return;
		}
		try
		{
			PlayerPrefs.SetString("rfopt.shadowQuality", ShadowQuality);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetMotionBlurAmount(int value)
	{
		MotionBlurAmount = Mathf.Clamp(value, 0, 100);
		MotionBlur = MotionBlurAmount > 0;
		try
		{
			RFOptGraphics.ApplyNow();
		}
		catch
		{
		}
		RFOptGraphics.RequestApply();
		try
		{
			PlayerPrefs.SetInt("rfopt.motionBlurAmount", MotionBlurAmount);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetAAMode(string value, bool persist = true)
	{
		AAMode = NormalizeAA(value);
		ApplyAAModeFields();
		try
		{
			RFOptGraphics.ApplyNow();
		}
		catch
		{
		}
		RFOptGraphics.RequestApply();
		if (!persist)
		{
			return;
		}
		try
		{
			PlayerPrefs.SetString("rfopt.aa", AAMode);
			PlayerPrefs.SetInt("rfopt.msaa", MSAA);
			PlayerPrefs.SetInt("rfopt.taa", TAA ? 1 : 0);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	private static void ApplyAAModeFields()
	{
		switch (AAMode)
		{
		case "off":
			MSAA = 0;
			TAA = false;
			PostAA = "none";
			TAAHigh = false;
			break;
		case "fxaa":
			MSAA = 0;
			TAA = false;
			PostAA = "fxaa";
			TAAHigh = false;
			break;
		case "smaa":
			MSAA = 0;
			TAA = false;
			PostAA = "smaa";
			TAAHigh = false;
			break;
		case "msaa2":
			MSAA = 2;
			TAA = false;
			PostAA = "none";
			TAAHigh = false;
			break;
		case "msaa4":
			MSAA = 4;
			TAA = false;
			PostAA = "none";
			TAAHigh = false;
			break;
		case "msaa8":
			MSAA = 8;
			TAA = false;
			PostAA = "none";
			TAAHigh = false;
			break;
		case "taa":
			MSAA = 0;
			TAA = true;
			PostAA = "none";
			TAAHigh = false;
			break;
		case "taahigh":
			MSAA = 0;
			TAA = true;
			PostAA = "none";
			TAAHigh = true;
			break;
		case "msaa8smaa":
			MSAA = 8;
			TAA = false;
			PostAA = "smaa";
			TAAHigh = false;
			break;
		default:
			PostAA = "auto";
			TAAHigh = false;
			break;
		}
	}

	public static string NormalizeAA(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return "auto";
		}
		switch (value.Trim().ToLowerInvariant())
		{
		case "auto":
		case "off":
		case "fxaa":
		case "smaa":
		case "msaa2":
		case "msaa4":
		case "msaa8":
		case "taa":
		case "taahigh":
		case "msaa8smaa":
			return value.Trim().ToLowerInvariant();
		default:
			return "auto";
		}
	}

	public static void SetAO(int value)
	{
		AO = Math.Max(0, Math.Min(1, value));
		try
		{
			PlayerPrefs.SetInt("rfopt.ao", AO);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetAOQuality(int value)
	{
		AOQuality = Math.Max(0, Math.Min(4, value));
		try
		{
			PlayerPrefs.SetInt("rfopt.aoQuality", AOQuality);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetAOIntensity(float value)
	{
		AOIntensity = Math.Max(0.5f, Math.Min(4f, value));
		try
		{
			PlayerPrefs.SetFloat("rfopt.aoIntensity", AOIntensity);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetAORadius(float value)
	{
		AORadius = Math.Max(0.05f, Math.Min(1f, value));
		try
		{
			PlayerPrefs.SetFloat("rfopt.aoRadius", AORadius);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetBloom(int value)
	{
		Bloom = Math.Max(0, Math.Min(2, value));
		try
		{
			PlayerPrefs.SetInt("rfopt.bloom", Bloom);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetCinematicFx(int value)
	{
		CinematicFx = Math.Max(0, Math.Min(1, value));
		try
		{
			PlayerPrefs.SetInt("rfopt.cinematicfx", CinematicFx);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetDisplayMode(int value)
	{
		DisplayMode = Math.Max(-1, Math.Min(2, value));
		try
		{
			PlayerPrefs.SetInt("rfopt.displayMode", DisplayMode);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetRefreshRate(int value)
	{
		RefreshRate = value;
		try
		{
			PlayerPrefs.SetInt("rfopt.refreshRate", RefreshRate);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetWeaponDepth(bool value)
	{
		WeaponDepth = value;
		try
		{
			PlayerPrefs.SetInt("rfopt.weaponDepth", value ? 1 : 0);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetUiScale(float value)
	{
		UiScale = Math.Max(0.5f, Math.Min(2f, value));
		try
		{
			PlayerPrefs.SetFloat("rfopt.uiScale", UiScale);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static void SetWeaponGloss(int value)
	{
		WeaponGloss = Math.Max(0, Math.Min(2, value));
		try
		{
			PlayerPrefs.SetInt("rfopt.weaponGloss", WeaponGloss);
			PlayerPrefs.Save();
		}
		catch
		{
		}
	}

	public static string Describe()
	{
		return "preset=" + Preset + " shadow=" + ShadowQuality + " aa=" + AAMode + " msaa=" + MSAA + " taa=" + (int)(TAA ? 1 : 0) + " mb=" + MotionBlurAmount + " ao=" + AOQuality + " aoOn=" + AO + " aoI=" + AOIntensity.ToString("0.##", CultureInfo.InvariantCulture) + " aoR=" + AORadius.ToString("0.##", CultureInfo.InvariantCulture) + " bloom=" + Bloom + " cinefx=" + CinematicFx + " display=" + DisplayMode + " refresh=" + RefreshRate + " uiscale=" + UiScale.ToString("0.##", CultureInfo.InvariantCulture) + " weapondepth=" + (int)(WeaponDepth ? 1 : 0) + " wpngloss=" + WeaponGloss;
	}

	public static string NormalizePreset(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return "game";
		}
		string text = value.Trim().ToLowerInvariant();
		switch (text)
		{
		case "performance":
		case "balanced":
		case "quality":
		case "extreme":
		case "game":
		case "cinematic":
		case "competitive":
		case "native+":
			return text;
		default:
			return "game";
		}
	}

	public static string NormalizeShadowQuality(string value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return "auto";
		}
		string text = value.Trim().ToLowerInvariant();
		switch (text)
		{
		case "auto":
		case "sharp":
		case "balanced":
		case "performance":
			return text;
		default:
			return "auto";
		}
	}

	private static string ConfigPath()
	{
		try
		{
			return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "RFOpt.cfg"));
		}
		catch
		{
			return null;
		}
	}

	private static bool ParseBool(string v, bool fallback)
	{
		if (string.IsNullOrEmpty(v))
		{
			return fallback;
		}
		v = v.Trim().ToLowerInvariant();
		switch (v)
		{
		case "1":
		case "true":
		case "on":
		case "yes":
			return true;
		case "0":
		case "false":
		case "off":
		case "no":
			return false;
		default:
			return fallback;
		}
	}

	private static int ParseInt(string v, int fallback)
	{
		if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return fallback;
		}
		return result;
	}

	private static float ParseFloat(string v, float fallback)
	{
		if (!float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return fallback;
		}
		return result;
	}
}
