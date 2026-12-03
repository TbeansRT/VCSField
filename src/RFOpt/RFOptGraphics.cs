using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class RFOptGraphics
{
	private class UiScaleState
	{
		public CanvasScaler scaler;

		public CanvasScaler.ScaleMode mode;

		public Vector2 reference;

		public float scaleFactor;

		public float match;
	}

	private struct TerrainState
	{
		public Terrain terrain;

		public float basemap;

		public float pixelError;

		public bool drawInstanced;

		public float detailDensity;

		public float detailDistance;

		public float treeDistance;

		public float treeBillboard;

		public float treeFade;

		public int treeFullLod;
	}

	private static bool initialized;

	private static bool masterEnabled;

	private static float nextApply;

	private static float rapidUntil;

	private static float lastLogTime;

	private static string lastLogKey;

	private static bool loggedError;

	private static bool testGameSwitch;

	private static float sceneLoadedTime;

	private static int lastDisplayMode = -99;

	private static int lastRefreshRate = -99;

	private static bool uiScaleApplied;

	private static float nextWatchdog;

	private static float lastReassertLog;

	private static bool optionsOpenLast;

	private static string storedPreset;

	private static readonly Dictionary<Camera, float> cameraBaseFar = new Dictionary<Camera, float>();

	private static readonly Dictionary<Camera, RFOptSSAO> ssaoCameras = new Dictionary<Camera, RFOptSSAO>();

	private static RFOptSSAO viewmodelSsao;

	private static string lastAoKey;

	private static bool aoProbeLogged;

	private static readonly List<TerrainState> terrainBase = new List<TerrainState>();

	private static readonly List<UiScaleState> uiScaleBase = new List<UiScaleState>();

	private static string lastFxKey;
	private static string lastTaaState;
	private static string lastAaKey;
	private static string lastMbKey;

	private static readonly Dictionary<Renderer, ShadowCastingMode> fpCastCache = new Dictionary<Renderer, ShadowCastingMode>();

	private static readonly Dictionary<Renderer, bool> fpEnabledCache = new Dictionary<Renderer, bool>();

	private static readonly HashSet<Renderer> fpBodyCastSet = new HashSet<Renderer>();

	private static readonly List<Renderer> fpCastList = new List<Renderer>();

	private static Actor fpCastActor;

	private static float nextFpCastScan;

	private static bool fpCastHidden;

	private static float nextAoGate;

	private static bool lastAoFpActive = true;

	private static Actor bodyOwner;

	private static Renderer[] bodyCache;

	private static float nextBodyScan;

	private static float nextAoSweep;

	public static bool OwnsCoreQuality
	{
		get
		{
			if (initialized && masterEnabled && RFOptGraphicsConfig.Enabled)
			{
				return !RFOptGraphicsConfig.IsGame;
			}
			return false;
		}
	}

	public static string CurrentPreset => RFOptGraphicsConfig.Preset;

	public static bool VanillaMode => RFOptGraphicsConfig.IsGame;

	public static void Initialize(bool master)
	{
		if (!initialized)
		{
			initialized = true;
			masterEnabled = master;
			RFOptGraphicsConfig.Load();
			RFOptShadowQuality.CaptureOriginal();
			SceneManager.sceneLoaded -= OnSceneLoaded;
			SceneManager.sceneLoaded += OnSceneLoaded;
			try
			{
				GameObject val = new GameObject("RFOptOverlay");
				Object.DontDestroyOnLoad((Object)val);
				val.AddComponent<RFOptOverlayBehaviour>();
			}
			catch
			{
			}
			try
			{
				RFOptLegacyLighting.Initialize();
			}
			catch
			{
			}
			try
			{
				RFOptBullets.Initialize();
			}
			catch
			{
			}
			try
			{
				RFOptAimCurve.Initialize();
			}
			catch
			{
			}
			try
			{
				RFOptBullets.SetMasterEnabled(!RFOptGraphicsConfig.IsGame);
			}
			catch
			{
			}
			Debug.Log((object)("[RFOpt] gfx preset=" + RFOptGraphicsConfig.Preset + " enabled=" + (int)(RFOptGraphicsConfig.Enabled ? 1 : 0) + " master=" + (int)(masterEnabled ? 1 : 0)));
			Debug.Log((object)("[RFOpt] gfx config " + RFOptGraphicsConfig.Describe()));
		}
	}

	public static void RequestApply()
	{
		nextApply = 0f;
	}

	public static void ApplyNow()
	{
		try
		{
			if (!initialized)
			{
				return;
			}
			nextApply = 0f;
			Apply();
			LogApplied();
		}
		catch
		{
		}
	}

	public static void SetPreset(string preset, bool persist = true)
	{
		string preset2 = RFOptGraphicsConfig.Preset;
		RFOptGraphicsConfig.SetPreset(preset, persist);
		bool num = RFOptGraphicsConfig.Preset == "game" && preset2 != "game";
		nextApply = 0f;
		rapidUntil = Time.unscaledTime + 3f;
		if (num)
		{
			RestoreGame();
		}
		try
		{
			RFOptBullets.SetMasterEnabled(!RFOptGraphicsConfig.IsGame);
		}
		catch
		{
		}
		Debug.Log((object)("[RFOpt] gfx preset switched to " + RFOptGraphicsConfig.Preset));
	}

	public static void ToggleVanilla()
	{
		if (VanillaMode)
		{
			string preset = ((string.IsNullOrEmpty(storedPreset) || storedPreset == "game") ? "extreme" : storedPreset);
			storedPreset = null;
			SetPreset(preset, persist: false);
		}
		else
		{
			storedPreset = RFOptGraphicsConfig.Preset;
			SetPreset("game", persist: false);
		}
		Debug.Log((object)("[RFOpt] core graphics comparison (AA, shadows, scene detail, UI, weapon visuals and post FX) preset=" + RFOptGraphicsConfig.Preset + " bullets=" + (int)(RFOptBullets.MasterEnabled ? 1 : 0)));
	}

	private static void RestoreGame()
	{
		try
		{
			QualitySettings.lodBias = 2f;
			RFOptShadowQuality.RestoreGlobal();
			QualitySettings.pixelLightCount = 4;
			QualitySettings.masterTextureLimit = 0;
			QualitySettings.anisotropicFiltering = (AnisotropicFiltering)2;
			QualitySettings.skinWeights = (SkinWeights)4;
			QualitySettings.softParticles = true;
			QualitySettings.softVegetation = true;
			QualitySettings.particleRaycastBudget = 4096;
			QualitySettings.realtimeReflectionProbes = true;
			QualitySettings.antiAliasing = 0;
			try
			{
				PostProcessingManager ppm = PostProcessingManager.instance;
				if (ppm != null)
				{
					if (ppm.finalLayer != null) ppm.finalLayer.antialiasingMode = (PostProcessLayer.Antialiasing)0;
					Camera[] cameras = Camera.allCameras;
					for (int i = 0; i < cameras.Length; i++)
					{
						if (cameras[i] == null) continue;
						PostProcessLayer ppl = ((Component)cameras[i]).GetComponent<PostProcessLayer>();
						if (ppl != null) ppl.antialiasingMode = (PostProcessLayer.Antialiasing)0;
					}
					DisableEffect<MotionBlur>(ppm.aoProfile);
					DisableEffect<MotionBlur>(ppm.ingameProfile);
					DisableEffect<MotionBlur>(ppm.menuProfile);
					DisableEffect<MotionBlur>(ppm.nightVisionProfile);
					if (ppm.aoVolume != null && ppm.aoVolume.profile != null) DisableEffect<MotionBlur>(ppm.aoVolume.profile);
				}
			}
			catch
			{
			}
			if (Options.IsInitialized())
			{
				Options.maxDrawDistance = ((Options.GetDropdown((OptionDropdown.Id)6) == 0) ? 2000f : 4000f);
			}
			int count = cameraBaseFar.Count;
			foreach (KeyValuePair<Camera, float> item in cameraBaseFar)
			{
				if ((Object)(object)item.Key != (Object)null)
				{
					item.Key.farClipPlane = item.Value;
				}
			}
			cameraBaseFar.Clear();
			for (int i = 0; i < terrainBase.Count; i++)
			{
				TerrainState terrainState = terrainBase[i];
				if (!((Object)(object)terrainState.terrain == (Object)null))
				{
					terrainState.terrain.basemapDistance = terrainState.basemap;
					terrainState.terrain.heightmapPixelError = terrainState.pixelError;
					terrainState.terrain.drawInstanced = terrainState.drawInstanced;
					terrainState.terrain.detailObjectDensity = terrainState.detailDensity;
					terrainState.terrain.detailObjectDistance = terrainState.detailDistance;
					terrainState.terrain.treeDistance = terrainState.treeDistance;
					terrainState.terrain.treeBillboardDistance = terrainState.treeBillboard;
					terrainState.terrain.treeCrossFadeLength = terrainState.treeFade;
					terrainState.terrain.treeMaximumFullLODCount = terrainState.treeFullLod;
				}
			}
			int count2 = terrainBase.Count;
			terrainBase.Clear();
			RFOptWeaponDepth.Tick(allowed: false);
			RFOptFpMaterials.Restore();
			RemoveAllSSAO();
			lastAoKey = null;
			RestoreUiScale();
			PostProcessingManager instance = PostProcessingManager.instance;
			if ((Object)(object)instance != (Object)null)
			{
				PostProcessingManager.OnOptionsApplied();
				DisableEffect<ScreenSpaceReflections>(instance.aoProfile);
				DisableEffect<DepthOfField>(instance.aoProfile);
				DisableEffect<MotionBlur>(instance.aoProfile);
				DisableEffect<Vignette>(instance.ingameProfile);
				DisableEffect<Grain>(instance.ingameProfile);
				DisableEffect<ChromaticAberration>(instance.ingameProfile);
				Camera[] allCameras = Camera.allCameras;
				for (int j = 0; j < allCameras.Length; j++)
				{
					if (!((Object)(object)allCameras[j] == (Object)null))
					{
						PostProcessLayer component = ((Component)allCameras[j]).GetComponent<PostProcessLayer>();
						if ((Object)(object)component != (Object)null && (Object)(object)component != (Object)(object)instance.finalLayer)
						{
							component.antialiasingMode = (PostProcessLayer.Antialiasing)0;
						}
					}
				}
			}
			QualitySwitcher[] array = Object.FindObjectsOfType<QualitySwitcher>();
			int num = (Options.IsInitialized() ? Options.GetDropdown((OptionDropdown.Id)0) : 5);
			foreach (QualitySwitcher val in array)
			{
				if (!((Object)(object)val == (Object)null))
				{
					bool flag = num >= val.hqLevel;
					if ((Object)(object)val.hqObject != (Object)null)
					{
						val.hqObject.SetActive(flag);
					}
					if ((Object)(object)val.lqObject != (Object)null)
					{
						val.lqObject.SetActive(!flag);
					}
					val.activeObject = (flag ? val.hqObject : val.lqObject);
				}
			}
			Debug.Log((object)("[RFOpt] gfx game restored lod=" + QualitySettings.lodBias.ToString("0.00") + " shadow=" + QualitySettings.shadowDistance.ToString("0") + " casc=" + QualitySettings.shadowCascades + " draw=" + Options.maxDrawDistance.ToString("0") + " terrainBase=" + count2 + " cameraBase=" + count + "; reload level to fully restore map defaults"));
		}
		catch (Exception ex)
		{
			try
			{
				Debug.LogException(ex);
			}
			catch
			{
			}
		}
	}

	private static void DisableGameAo()
	{
		try
		{
			PostProcessingManager instance = PostProcessingManager.instance;
			if ((Object)(object)instance == (Object)null)
			{
				return;
			}
			DisableAoOn(instance.aoProfile);
			DisableAoOn(instance.ingameProfile);
			DisableAoOn(instance.menuProfile);
			if (!((Object)(object)instance.aoVolume != (Object)null))
			{
				return;
			}
			try
			{
				DisableAoOn(instance.aoVolume.sharedProfile);
			}
			catch
			{
			}
			try
			{
				DisableAoOn(instance.aoVolume.profile);
			}
			catch
			{
			}
		}
		catch
		{
		}
	}

	private static void DisableAoOn(PostProcessProfile profile)
	{
		if ((Object)(object)profile == (Object)null)
		{
			return;
		}
		AmbientOcclusion setting = profile.GetSetting<AmbientOcclusion>();
		if (!((Object)(object)setting == (Object)null))
		{
			if (((PostProcessEffectSettings)setting).active)
			{
				((PostProcessEffectSettings)setting).active = false;
			}
			if (((ParameterOverride<bool>)(object)((PostProcessEffectSettings)setting).enabled).value || !((ParameterOverride)((PostProcessEffectSettings)setting).enabled).overrideState)
			{
				BoolParameter val = new BoolParameter();
				((ParameterOverride<bool>)val).value = false;
				((ParameterOverride)val).overrideState = true;
				((PostProcessEffectSettings)setting).enabled = val;
			}
		}
	}

	private static bool AnyGameAoActive()
	{
		try
		{
			PostProcessingManager instance = PostProcessingManager.instance;
			if ((Object)(object)instance == (Object)null)
			{
				return false;
			}
			if (AoActiveOn(instance.aoProfile))
			{
				return true;
			}
			if (AoActiveOn(instance.ingameProfile))
			{
				return true;
			}
			if (AoActiveOn(instance.menuProfile))
			{
				return true;
			}
			if ((Object)(object)instance.aoVolume != (Object)null)
			{
				bool flag = false;
				try
				{
					flag |= AoActiveOn(instance.aoVolume.sharedProfile);
				}
				catch
				{
				}
				try
				{
					flag |= AoActiveOn(instance.aoVolume.profile);
				}
				catch
				{
				}
				if (flag)
				{
					return true;
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private static bool AoActiveOn(PostProcessProfile profile)
	{
		if ((Object)(object)profile == (Object)null)
		{
			return false;
		}
		AmbientOcclusion setting = profile.GetSetting<AmbientOcclusion>();
		if ((Object)(object)setting != (Object)null)
		{
			if (!((PostProcessEffectSettings)setting).active)
			{
				return ((ParameterOverride<bool>)(object)((PostProcessEffectSettings)setting).enabled).value;
			}
			return true;
		}
		return false;
	}

	private static void DisableEffect<T>(PostProcessProfile profile) where T : PostProcessEffectSettings
	{
		if (!((Object)(object)profile == (Object)null))
		{
			T setting = profile.GetSetting<T>();
			if ((Object)(object)setting != (Object)null)
			{
				((PostProcessEffectSettings)setting).active = false;
			}
		}
	}

	public static void CyclePreset()
	{
		string[] array = new string[7] { "performance", "balanced", "quality", "extreme", "cinematic", "competitive", "game" };
		int num = Array.IndexOf(array, RFOptGraphicsConfig.Preset);
		SetPreset(array[(num + 1 + array.Length) % array.Length]);
	}

	public static void Screenshot(string tag = null)
	{
		try
		{
			string text = Path.Combine(Path.GetTempPath(), "rfopt", "gfx");
			Directory.CreateDirectory(text);
			string path = "shot_" + (string.IsNullOrEmpty(tag) ? "" : (tag + "_")) + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png";
			string text2 = Path.Combine(text, path);
			ScreenCapture.CaptureScreenshot(text2);
			Debug.Log((object)("[RFOpt] gfx screenshot " + text2));
		}
		catch (Exception ex)
		{
			try
			{
				Debug.LogException(ex);
			}
			catch
			{
			}
		}
	}

	public static void Tick()
	{
		try
		{
			RFOptLegacyLighting.Tick(OwnsCoreQuality);
		}
		catch
		{
		}
		try
		{
			RFOptUnifiedFp.Tick(OwnsCoreQuality, LocalPlayer.controller);
		}
		catch
		{
		}
		try
		{
			RFOptWeaponBalance.Tick();
		}
		catch
		{
		}
		try
		{
			RFOptWeaponDepth.Tick(allowed: false);
		}
		catch
		{
		}
		try
		{
			TickAoFirstPersonGate();
		}
		catch
		{
		}
		if (!testGameSwitch && Environment.GetEnvironmentVariable("RFOPT_TEST_GAME") == "1")
		{
			Scene activeScene = SceneManager.GetActiveScene();
			if (activeScene.name.StartsWith("Island", StringComparison.OrdinalIgnoreCase) && Time.unscaledTime - sceneLoadedTime > 8f)
			{
				testGameSwitch = true;
				SetPreset("game", persist: false);
			}
		}
		if (!OwnsCoreQuality)
		{
			return;
		}
		FpsActorController controller = LocalPlayer.controller;
		try
		{
			RFOptFpMaterials.Tick(controller, RFOptGraphicsConfig.WeaponGloss);
		}
		catch
		{
		}
		bool flag = Options.IsInitialized() && Options.IsOpen();
		if (optionsOpenLast && !flag)
		{
			nextApply = 0f;
		}
		optionsOpenLast = flag;
		Watchdog();
		if (Time.unscaledTime < nextApply)
		{
			return;
		}
		nextApply = Time.unscaledTime + ((Time.unscaledTime < rapidUntil) ? 1f : 5f);
		if (flag)
		{
			return;
		}
		try
		{
			Apply();
			LogApplied();
		}
		catch (Exception ex)
		{
			if (!loggedError)
			{
				loggedError = true;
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
	}

	private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
	{
		try
		{
			RFOptLegacyLighting.OnSceneLoaded(scene, mode);
		}
		catch
		{
		}
		nextApply = 0f;
		rapidUntil = Time.unscaledTime + 10f;
		sceneLoadedTime = Time.unscaledTime;
		lastDisplayMode = -99;
		lastRefreshRate = -99;
		cameraBaseFar.Clear();
		terrainBase.Clear();
		RFOptFpMaterials.Restore();
		RemoveAllSSAO();
		lastAoKey = null;
	}

	private static void LogApplied()
	{
		string text = RFOptGraphicsConfig.Preset + "|" + QualitySettings.lodBias + "|" + QualitySettings.shadowDistance + "|" + QualitySettings.shadowCascades + "|" + Options.maxDrawDistance;
		float unscaledTime = Time.unscaledTime;
		if (text == lastLogKey && unscaledTime - lastLogTime < 30f)
		{
			return;
		}
		lastLogKey = text;
		lastLogTime = unscaledTime;
		float num = -1f;
		Camera[] allCameras = Camera.allCameras;
		foreach (Camera val in allCameras)
		{
			if ((Object)(object)val != (Object)null && ((Object)val).name.IndexOf("Spectator", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				num = val.farClipPlane;
			}
		}
		Debug.Log((object)("[RFOpt] gfx applied preset=" + RFOptGraphicsConfig.Preset + " lod=" + QualitySettings.lodBias.ToString("0.00") + " shadow=" + QualitySettings.shadowDistance.ToString("0") + " casc=" + QualitySettings.shadowCascades + " shadowRes=" + ((object)QualitySettings.shadowResolution/*cast due to constrained. prefix*/).ToString() + " draw=" + Options.maxDrawDistance.ToString("0") + " spectatorFar=" + num.ToString("0")));
	}

	private static void Apply()
	{
		string preset = RFOptGraphicsConfig.Preset;
		bool flag = preset == "performance";
		bool flag2 = preset == "balanced";
		bool flag3 = preset == "quality";
		int num;
		switch (preset)
		{
		default:
			num = ((preset == "native+") ? 1 : 0);
			break;
		case "extreme":
		case "cinematic":
		case "competitive":
			num = 1;
			break;
		}
		bool flag4 = (byte)num != 0;
		int baseLevel;
		if (flag)
		{
			baseLevel = 2;
		}
		else if (flag2)
		{
			baseLevel = 3;
		}
		else
		{
			baseLevel = (flag3 ? 4 : 5);
		}
		float lodBias;
		if (flag)
		{
			lodBias = 0.8f;
		}
		else if (flag2)
		{
			lodBias = 1.2f;
		}
		else
		{
			lodBias = (flag3 ? 1.8f : 2f);
		}
		int pixelLightCount = (flag ? 1 : (flag2 ? 2 : 4));
		int masterTextureLimit = (flag ? 2 : 0);
		AnisotropicFiltering anisotropicFiltering = (AnisotropicFiltering)((!flag) ? (flag2 ? 1 : 2) : 0);
		int num2 = ((flag3 | flag4) ? 4 : 2);
		int particleRaycastBudget;
		if (flag)
		{
			particleRaycastBudget = 64;
		}
		else if (flag2)
		{
			particleRaycastBudget = 256;
		}
		else
		{
			particleRaycastBudget = (flag3 ? 1024 : 4096);
		}
		float num3;
		if (flag)
		{
			num3 = 2000f;
		}
		else if (flag2)
		{
			num3 = 3000f;
		}
		else
		{
			num3 = (flag3 ? 4000f : 4500f);
		}
		QualitySettings.lodBias = lodBias;
		RFOptShadowQuality.ApplyGlobal(preset);
		QualitySettings.pixelLightCount = pixelLightCount;
		QualitySettings.masterTextureLimit = masterTextureLimit;
		QualitySettings.anisotropicFiltering = anisotropicFiltering;
		QualitySettings.skinWeights = (SkinWeights)num2;
		QualitySettings.softParticles = ((!flag && !flag2) ? true : false);
		QualitySettings.softVegetation = ((!flag && !flag2) ? true : false);
		QualitySettings.particleRaycastBudget = particleRaycastBudget;
		QualitySettings.realtimeReflectionProbes = !flag;
		QualitySettings.antiAliasing = 0;
		Options.maxDrawDistance = num3;
		bool flag5 = preset == "cinematic";
		bool competitive = preset == "competitive";
		bool flag6 = ((RFOptGraphicsConfig.CinematicFx >= 0) ? (RFOptGraphicsConfig.CinematicFx == 1) : flag5);
		int motionBlurAmount = RFOptGpu.Blur;
		bool tAA = RFOptGraphicsConfig.TAA && RFOptGpu.TemporalAA;
		int num4 = RFOptGpu.EffectiveMSAA();
		bool sSR = RFOptGraphicsConfig.SSR;
		bool flag7 = RFOptGraphicsConfig.DOF | flag6;
		bool motionBlur = motionBlurAmount > 0;
		bool vignette = RFOptGraphicsConfig.Vignette | flag6;
		bool grain = RFOptGraphicsConfig.Grain | flag6;
		bool ca = RFOptGraphicsConfig.CA | flag6;
		QualitySettings.antiAliasing = num4;
		ApplySwitchers(baseLevel);
		ApplyCameras(num3, num4 > 0, tAA | flag7 | motionBlur | sSR, tAA | motionBlur);
		ApplyTerrain(flag, flag2, flag3, flag4);
		ApplyPost(preset, flag, flag2, flag3, flag4, competitive, tAA, num4, RFOptGraphicsConfig.PostAA, sSR, flag7, motionBlurAmount, vignette, grain, ca);
		ApplySSAO(preset, flag, flag2, flag3, competitive);
		ApplyDisplay();
		ApplyUiScale();
		LogFxState(num4, flag7, motionBlurAmount, vignette, grain, ca);
	}

	private static void LogFxState(int msaa, bool dof, int motionBlurAmount, bool vignette, bool grain, bool ca)
	{
		try
		{
			string text = msaa + "|" + dof + "|" + motionBlurAmount + "|" + RFOptGraphicsConfig.AAMode + "|" + vignette + "|" + grain + "|" + ca;
			if (!(text == lastFxKey))
			{
				lastFxKey = text;
				RFOptGpu.Log.LogInfo("Selected AA=" + RFOptGraphicsConfig.AAMode + ", active MSAA=" + msaa +
					", active TAA=" + (RFOptGraphicsConfig.TAA && RFOptGpu.TemporalAA) +
					", motion blur=" + motionBlurAmount + "% (selected " + RFOptGraphicsConfig.MotionBlurAmount + "%)");
				string mb = motionBlurAmount > 0 ? ("on(" + motionBlurAmount + "%)") : "off";
				Debug.Log((object)("[RFOpt] gfx fx msaa=" + msaa + " dof=" + dof + " mb=" + mb + " aa=" + RFOptGraphicsConfig.AAMode + " vignette=" + vignette + " grain=" + grain + " ca=" + ca));
			}
		}
		catch
		{
		}
	}

	private static void ApplySwitchers(int baseLevel)
	{
		try
		{
			QualitySwitcher[] array = Object.FindObjectsOfType<QualitySwitcher>();
			foreach (QualitySwitcher val in array)
			{
				if (!((Object)(object)val == (Object)null))
				{
					bool flag = baseLevel >= val.hqLevel;
					if ((Object)(object)val.hqObject != (Object)null)
					{
						val.hqObject.SetActive(flag);
					}
					if ((Object)(object)val.lqObject != (Object)null)
					{
						val.lqObject.SetActive(!flag);
					}
					val.activeObject = (flag ? val.hqObject : val.lqObject);
				}
			}
		}
		catch
		{
		}
	}

	private static void ApplyCameras(float draw, bool msaa, bool depthEffects, bool motionVectors)
	{
		try
		{
			Camera[] allCameras = Camera.allCameras;
			foreach (Camera val in allCameras)
			{
				if ((Object)(object)val == (Object)null || val.orthographic || (Object)(object)val.targetTexture != (Object)null || ((Object)val).name == "Global Post-processing" || PathHas(((Component)val).transform, "Global Post-processing"))
				{
					continue;
				}
				PostProcessLayer component = ((Component)val).GetComponent<PostProcessLayer>();
				if ((Object)(object)component == (Object)null)
				{
					continue;
				}
				if (!cameraBaseFar.ContainsKey(val))
				{
					cameraBaseFar[val] = val.farClipPlane;
				}
				val.farClipPlane = draw;
				val.allowHDR = true;
				val.allowMSAA = msaa;
				if (depthEffects)
				{
					try
					{
						val.depthTextureMode = (DepthTextureMode)((int)val.depthTextureMode | 1);
					}
					catch
					{
					}
				}
				if (motionVectors)
				{
					try
					{
						val.depthTextureMode = (DepthTextureMode)((int)val.depthTextureMode | 4);
					}
					catch
					{
					}
				}
				else
				{
					try
					{
						val.depthTextureMode = (DepthTextureMode)((int)val.depthTextureMode & -5);
					}
					catch
					{
					}
				}
				if (RFOptGraphicsConfig.TAA && RFOptGpu.TemporalAA)
				{
					component.antialiasingMode = (PostProcessLayer.Antialiasing)3;
				}
			}
			PostProcessingManager instance = PostProcessingManager.instance;
			if ((Object)(object)instance != (Object)null)
			{
				Camera component2 = ((Component)instance).GetComponent<Camera>();
				if ((Object)(object)component2 != (Object)null)
				{
					component2.allowHDR = true;
					component2.allowMSAA = false;
				}
			}
		}
		catch
		{
		}
	}

	private static bool PathHas(Transform t, string value)
	{
		int num = 0;
		while ((Object)(object)t != (Object)null && num++ < 8)
		{
			if (((Object)t).name == value)
			{
				return true;
			}
			t = t.parent;
		}
		return false;
	}

	private static void ApplyDisplay()
	{
		if ((RFOptGraphicsConfig.DisplayMode < 0 && RFOptGraphicsConfig.RefreshRate < 0) || (lastDisplayMode == RFOptGraphicsConfig.DisplayMode && lastRefreshRate == RFOptGraphicsConfig.RefreshRate))
		{
			return;
		}
		lastDisplayMode = RFOptGraphicsConfig.DisplayMode;
		lastRefreshRate = RFOptGraphicsConfig.RefreshRate;
		try
		{
			FullScreenMode val = (FullScreenMode)((RFOptGraphicsConfig.DisplayMode == 0) ? 3 : ((RFOptGraphicsConfig.DisplayMode == 1) ? 1 : ((RFOptGraphicsConfig.DisplayMode != 2) ? ((int)Screen.fullScreenMode) : 0)));
			int num = ((RFOptGraphicsConfig.RefreshRate > 0) ? RFOptGraphicsConfig.RefreshRate : 0);
			if (num > 0)
			{
				Screen.SetResolution(Screen.width, Screen.height, val, num);
			}
			else if (RFOptGraphicsConfig.DisplayMode >= 0)
			{
				Screen.SetResolution(Screen.width, Screen.height, val);
			}
			Debug.Log((object)("[RFOpt] gfx display mode=" + ((object)val/*cast due to constrained. prefix*/).ToString() + " rate=" + num));
		}
		catch (Exception ex)
		{
			try
			{
				Debug.LogException(ex);
			}
			catch
			{
			}
		}
	}

	private static void ApplyUiScale()
	{
		float num = Mathf.Clamp(RFOptGraphicsConfig.UiScale, 0.5f, 2f);
		if (Mathf.Abs(num - 1f) < 0.001f && !uiScaleApplied)
		{
			return;
		}
		try
		{
			CanvasScaler[] array = Object.FindObjectsOfType<CanvasScaler>();
			foreach (CanvasScaler val in array)
			{
				if ((Object)(object)val == (Object)null)
				{
					continue;
				}
				UiScaleState uiScaleState = null;
				for (int j = 0; j < uiScaleBase.Count; j++)
				{
					if ((Object)(object)uiScaleBase[j].scaler == (Object)(object)val)
					{
						uiScaleState = uiScaleBase[j];
						break;
					}
				}
				if (uiScaleState == null)
				{
					uiScaleState = new UiScaleState
					{
						scaler = val,
						mode = val.uiScaleMode,
						reference = val.referenceResolution,
						scaleFactor = val.scaleFactor,
						match = val.matchWidthOrHeight
					};
					uiScaleBase.Add(uiScaleState);
				}
				if ((int)uiScaleState.mode == 1)
				{
					val.referenceResolution = new Vector2(Mathf.Clamp(uiScaleState.reference.x / num, 320f, 4096f), Mathf.Clamp(uiScaleState.reference.y / num, 240f, 4096f));
				}
				else if ((int)uiScaleState.mode == 0)
				{
					val.scaleFactor = Mathf.Clamp(uiScaleState.scaleFactor * num, 0.5f, 4f);
				}
			}
			uiScaleApplied = Mathf.Abs(num - 1f) >= 0.001f;
		}
		catch (Exception ex)
		{
			try
			{
				Debug.LogException(ex);
			}
			catch
			{
			}
		}
	}

	private static void RestoreUiScale()
	{
		for (int i = 0; i < uiScaleBase.Count; i++)
		{
			UiScaleState uiScaleState = uiScaleBase[i];
			if (!((Object)(object)uiScaleState.scaler == (Object)null))
			{
				uiScaleState.scaler.uiScaleMode = uiScaleState.mode;
				uiScaleState.scaler.referenceResolution = uiScaleState.reference;
				uiScaleState.scaler.scaleFactor = uiScaleState.scaleFactor;
				uiScaleState.scaler.matchWidthOrHeight = uiScaleState.match;
			}
		}
		uiScaleBase.Clear();
		uiScaleApplied = false;
	}

	private static void ApplyTerrain(bool perf, bool balanced, bool quality, bool extreme)
	{
		try
		{
			Terrain[] array = Object.FindObjectsOfType<Terrain>();
			foreach (Terrain val in array)
			{
				if (!((Object)(object)val == (Object)null))
				{
					if (!HasTerrainBase(val))
					{
						terrainBase.Add(new TerrainState
						{
							terrain = val,
							basemap = val.basemapDistance,
							pixelError = val.heightmapPixelError,
							drawInstanced = val.drawInstanced,
							detailDensity = val.detailObjectDensity,
							detailDistance = val.detailObjectDistance,
							treeDistance = val.treeDistance,
							treeBillboard = val.treeBillboardDistance,
							treeFade = val.treeCrossFadeLength,
							treeFullLod = val.treeMaximumFullLODCount
						});
					}
					Terrain val2 = val;
					float basemapDistance;
					if (quality | extreme)
					{
						basemapDistance = 999999f;
					}
					else
					{
						basemapDistance = (perf ? 1000f : 2500f);
					}
					((Terrain)val2).basemapDistance = basemapDistance;
					Terrain val3 = val;
					float heightmapPixelError;
					if (perf)
					{
						heightmapPixelError = 20f;
					}
					else if (balanced)
					{
						heightmapPixelError = 10f;
					}
					else
					{
						heightmapPixelError = (quality ? 5f : 3f);
					}
					((Terrain)val3).heightmapPixelError = heightmapPixelError;
					val.drawInstanced = true;
					Terrain val4 = val;
					float detailObjectDensity;
					if (perf)
					{
						detailObjectDensity = 0f;
					}
					else
					{
						detailObjectDensity = (balanced ? 0.5f : 1f);
					}
					((Terrain)val4).detailObjectDensity = detailObjectDensity;
					Terrain val5 = val;
					float detailObjectDistance;
					if (perf)
					{
						detailObjectDistance = 0f;
					}
					else if (balanced)
					{
						detailObjectDistance = 80f;
					}
					else
					{
						detailObjectDistance = (quality ? 200f : 300f);
					}
					((Terrain)val5).detailObjectDistance = detailObjectDistance;
					Terrain val6 = val;
					float treeDistance;
					if (perf)
					{
						treeDistance = 500f;
					}
					else if (balanced)
					{
						treeDistance = 1500f;
					}
					else
					{
						treeDistance = (quality ? 3000f : 5000f);
					}
					((Terrain)val6).treeDistance = treeDistance;
					Terrain val7 = val;
					float treeBillboardDistance;
					if (perf)
					{
						treeBillboardDistance = 100f;
					}
					else if (balanced)
					{
						treeBillboardDistance = 200f;
					}
					else
					{
						treeBillboardDistance = (quality ? 400f : 800f);
					}
					((Terrain)val7).treeBillboardDistance = treeBillboardDistance;
					Terrain val8 = val;
					float treeCrossFadeLength;
					if (perf)
					{
						treeCrossFadeLength = 5f;
					}
					else if (balanced)
					{
						treeCrossFadeLength = 10f;
					}
					else
					{
						treeCrossFadeLength = (quality ? 20f : 30f);
					}
					((Terrain)val8).treeCrossFadeLength = treeCrossFadeLength;
					Terrain val9 = val;
					int treeMaximumFullLODCount;
					if (perf)
					{
						treeMaximumFullLODCount = 50;
					}
					else if (balanced)
					{
						treeMaximumFullLODCount = 150;
					}
					else
					{
						treeMaximumFullLODCount = (quality ? 500 : 1000);
					}
					((Terrain)val9).treeMaximumFullLODCount = treeMaximumFullLODCount;
				}
			}
		}
		catch
		{
		}
	}

	private static bool HasTerrainBase(Terrain terrain)
	{
		for (int i = 0; i < terrainBase.Count; i++)
		{
			if ((Object)(object)terrainBase[i].terrain == (Object)(object)terrain)
			{
				return true;
			}
		}
		return false;
	}

	private static void ApplyPost(string p, bool perf, bool balanced, bool quality, bool extreme, bool competitive, bool taa, int msaa, string postAA, bool ssr, bool dof, int motionBlurAmount, bool vignette, bool grain, bool ca)
	{
		PostProcessingManager instance = PostProcessingManager.instance;
		if ((Object)(object)instance == (Object)null)
		{
			return;
		}
		try
		{
			PostProcessLayer finalLayer = instance.finalLayer;
			if ((Object)(object)finalLayer != (Object)null)
			{
				if (taa)
				{
					finalLayer.antialiasingMode = (PostProcessLayer.Antialiasing)0;
				}
				else if (postAA != "auto")
				{
					if (postAA == "fxaa")
					{
						finalLayer.antialiasingMode = (PostProcessLayer.Antialiasing)1;
					}
					else if (postAA == "smaa")
					{
						finalLayer.antialiasingMode = (PostProcessLayer.Antialiasing)2;
						finalLayer.subpixelMorphologicalAntialiasing.quality = (SubpixelMorphologicalAntialiasing.Quality)2;
					}
					else
					{
						finalLayer.antialiasingMode = (PostProcessLayer.Antialiasing)0;
					}
				}
				else if (perf)
				{
					finalLayer.antialiasingMode = (PostProcessLayer.Antialiasing)0;
				}
				else if (balanced)
				{
					finalLayer.antialiasingMode = (PostProcessLayer.Antialiasing)1;
				}
				else if (msaa > 0)
				{
					finalLayer.antialiasingMode = (PostProcessLayer.Antialiasing)0;
				}
				else
				{
					finalLayer.antialiasingMode = (PostProcessLayer.Antialiasing)2;
					finalLayer.subpixelMorphologicalAntialiasing.quality = (SubpixelMorphologicalAntialiasing.Quality)2;
				}
			}
			string aaKey = RFOptGraphicsConfig.AAMode + "|" + postAA + "|" + taa + "|" + msaa + "|" + (finalLayer != null ? finalLayer.antialiasingMode.ToString() : "none");
			if (aaKey != lastAaKey)
			{
				lastAaKey = aaKey;
				Debug.Log("[RFOpt] aa applied mode=" + RFOptGraphicsConfig.AAMode + " post=" + postAA
					+ " taa=" + (taa ? 1 : 0) + " msaa=" + msaa
					+ " final=" + (finalLayer != null ? finalLayer.antialiasingMode.ToString() : "none"));
			}
			DisableGameAo();
			try
			{
				RFOptLegacyLighting.SuppressGamePp();
			}
			catch
			{
			}
			int mode = ((!competitive) ? ((RFOptGraphicsConfig.Bloom >= 0) ? RFOptGraphicsConfig.Bloom : ((!perf) ? (balanced ? 1 : 2) : 0)) : 0);
			ApplyBloom(instance.ingameProfile, mode);
			ApplyBloom(instance.menuProfile, mode);
			if (taa)
			{
				ApplyTaa(instance, on: true);
			}
			else
			{
				ApplyTaa(instance, on: false);
			}
			ApplyAdvanced(instance, ssr, dof, motionBlurAmount, vignette, grain, ca);
		}
		catch
		{
		}
	}

	private static void Watchdog()
	{
		if (Time.unscaledTime < nextWatchdog)
		{
			return;
		}
		nextWatchdog = Time.unscaledTime + 0.5f;
		try
		{
			PostProcessingManager instance = PostProcessingManager.instance;
			if ((Object)(object)instance == (Object)null)
			{
				return;
			}
			string preset = RFOptGraphicsConfig.Preset;
			bool flag = preset == "performance";
			bool flag2 = preset == "balanced";
			bool flag3 = preset == "competitive";
			bool tAA = RFOptGraphicsConfig.TAA && RFOptGpu.TemporalAA;
			int msaa = RFOptGpu.EffectiveMSAA();
			int mode = ((!flag3) ? ((RFOptGraphicsConfig.Bloom >= 0) ? RFOptGraphicsConfig.Bloom : ((!flag) ? (flag2 ? 1 : 2) : 0)) : 0);
			bool flag4 = false;
			flag4 |= BloomReset(instance.ingameProfile, mode);
			flag4 |= BloomReset(instance.menuProfile, mode);
			PostProcessLayer finalLayer = instance.finalLayer;
			if ((Object)(object)finalLayer != (Object)null && finalLayer.antialiasingMode != DesiredFinalAA(tAA, flag, flag2, msaa, RFOptGraphicsConfig.PostAA))
			{
				flag4 = true;
			}
			Camera component = ((Component)instance).GetComponent<Camera>();
			if ((Object)(object)component != (Object)null && !component.allowHDR)
			{
				flag4 = true;
			}
			if (AnyGameAoActive())
			{
				flag4 = true;
			}
			if (flag4)
			{
				if (Time.unscaledTime - lastReassertLog > 5f)
				{
					lastReassertLog = Time.unscaledTime;
					Debug.Log((object)"[RFOpt] gfx effects reset detected (bloom/AA/HDR/AO); reasserting");
				}
				ReassertEffects();
				nextApply = 0f;
			}
		}
		catch
		{
		}
	}

	private static bool BloomReset(PostProcessProfile profile, int mode)
	{
		if ((Object)(object)profile == (Object)null)
		{
			return false;
		}
		Bloom setting = profile.GetSetting<Bloom>();
		if ((Object)(object)setting == (Object)null)
		{
			return false;
		}
		bool flag = mode > 0;
		if (((PostProcessEffectSettings)setting).active != flag)
		{
			return true;
		}
		if (flag)
		{
			return ((ParameterOverride<bool>)(object)setting.fastMode).value != (mode == 1);
		}
		return false;
	}

	private static PostProcessLayer.Antialiasing DesiredFinalAA(bool taa, bool perf, bool balanced, int msaa, string postAA)
	{
		if (taa)
		{
			return (PostProcessLayer.Antialiasing)0;
		}
		if (postAA != "auto")
		{
			if (postAA == "fxaa")
			{
				return (PostProcessLayer.Antialiasing)1;
			}
			if (postAA == "smaa")
			{
				return (PostProcessLayer.Antialiasing)2;
			}
			return (PostProcessLayer.Antialiasing)0;
		}
		if (!perf)
		{
			if (!balanced)
			{
				if (msaa <= 0)
				{
					return (PostProcessLayer.Antialiasing)2;
				}
				return (PostProcessLayer.Antialiasing)0;
			}
			return (PostProcessLayer.Antialiasing)1;
		}
		return (PostProcessLayer.Antialiasing)0;
	}

	private static void ReassertEffects()
	{
		try
		{
			PostProcessingManager instance = PostProcessingManager.instance;
			if (!((Object)(object)instance == (Object)null))
			{
				string preset = RFOptGraphicsConfig.Preset;
				bool perf = preset == "performance";
				bool balanced = preset == "balanced";
				bool quality = preset == "quality";
				int num;
				switch (preset)
				{
				default:
					num = ((preset == "native+") ? 1 : 0);
					break;
				case "extreme":
				case "cinematic":
				case "competitive":
					num = 1;
					break;
				}
				bool extreme = (byte)num != 0;
				bool competitive = preset == "competitive";
				bool flag = preset == "cinematic";
				bool flag2 = ((RFOptGraphicsConfig.CinematicFx >= 0) ? (RFOptGraphicsConfig.CinematicFx == 1) : flag);
				int motionBlurAmount = RFOptGpu.Blur;
				bool tAA = RFOptGraphicsConfig.TAA && RFOptGpu.TemporalAA;
				int num2 = RFOptGpu.EffectiveMSAA();
				bool sSR = RFOptGraphicsConfig.SSR;
				bool dof = RFOptGraphicsConfig.DOF | flag2;
				bool vignette = RFOptGraphicsConfig.Vignette | flag2;
				bool grain = RFOptGraphicsConfig.Grain | flag2;
				bool ca = RFOptGraphicsConfig.CA | flag2;
				ApplyPost(preset, perf, balanced, quality, extreme, competitive, tAA, num2, RFOptGraphicsConfig.PostAA, sSR, dof, motionBlurAmount, vignette, grain, ca);
				Camera component = ((Component)instance).GetComponent<Camera>();
				if ((Object)(object)component != (Object)null)
				{
					component.allowHDR = true;
					component.allowMSAA = false;
				}
			}
		}
		catch
		{
		}
	}

	private static T Ensure<T>(PostProcessProfile profile) where T : PostProcessEffectSettings
	{
		if ((Object)(object)profile == (Object)null)
		{
			return default;
		}
		T val = profile.GetSetting<T>();
		if ((Object)(object)val == (Object)null)
		{
			try
			{
				val = profile.AddSettings<T>();
			}
			catch
			{
				val = default;
			}
		}
		return val;
	}

	private static void TickFpShadowHide(FpsActorController fps, bool hide)
	{
		if (!hide || (Object)(object)fps == (Object)null || !RFOptUnifiedFp.Applied)
		{
			RestoreFpShadowHide();
			return;
		}
		if ((Object)(object)fpCastActor != (Object)(object)((ActorController)fps).actor || Time.unscaledTime >= nextFpCastScan)
		{
			fpCastActor = ((ActorController)fps).actor;
			nextFpCastScan = Time.unscaledTime + 2f;
			fpCastList.Clear();
			try
			{
				fpCastList.AddRange(CollectLocalModelRenderers(fpCastActor));
			}
			catch
			{
			}
			try
			{
				if ((Object)(object)fps.weaponParent != (Object)null)
				{
					fpCastList.AddRange(((Component)fps.weaponParent).GetComponentsInChildren<Renderer>(true));
				}
			}
			catch
			{
			}
			try
			{
				if ((Object)(object)fps.fpParent != (Object)null)
				{
					fpCastList.AddRange(((Component)fps.fpParent).GetComponentsInChildren<Renderer>(true));
				}
			}
			catch
			{
			}
		}
		int num = 0;
		int num2 = 0;
		int num3 = 0;
		for (int i = 0; i < fpCastList.Count; i++)
		{
			Renderer val = fpCastList[i];
			if ((Object)(object)val == (Object)null)
			{
				continue;
			}
			switch (((Component)val).gameObject.layer)
			{
			case 18:
				if (!fpCastCache.ContainsKey(val))
				{
					fpCastCache[val] = val.shadowCastingMode;
				}
				if ((int)val.shadowCastingMode != 0)
				{
					val.shadowCastingMode = (ShadowCastingMode)0;
				}
				break;
			case 15:
				if (!fpCastCache.ContainsKey(val))
				{
					fpCastCache[val] = val.shadowCastingMode;
				}
				if (!fpEnabledCache.ContainsKey(val))
				{
					fpEnabledCache[val] = val.enabled;
				}
				fpBodyCastSet.Add(val);
				if ((int)val.shadowCastingMode != 0)
				{
					val.shadowCastingMode = (ShadowCastingMode)0;
				}
				if (val.enabled)
				{
					val.enabled = false;
					num2++;
				}
				else
				{
					num3++;
				}
				break;
			default:
				if (!fpCastCache.ContainsKey(val))
				{
					fpCastCache[val] = val.shadowCastingMode;
				}
				fpBodyCastSet.Add(val);
				if ((int)val.shadowCastingMode != 3)
				{
					val.shadowCastingMode = (ShadowCastingMode)3;
				}
				if (val.enabled)
				{
					num++;
				}
				else
				{
					num3++;
				}
				break;
			}
		}
		if (!fpCastHidden)
		{
			fpCastHidden = true;
			Debug.Log((object)("[RFOpt] fp shadows body=ShadowsOnly tpWeapon=Off localRig=off bodyOn=" + num + " imposterHidden=" + num2 + " disabled=" + num3));
		}
	}

	private static void RestoreFpShadowHide()
	{
		if (!fpCastHidden)
		{
			fpCastList.Clear();
			fpCastCache.Clear();
			fpEnabledCache.Clear();
			fpBodyCastSet.Clear();
			fpCastActor = null;
			return;
		}
		foreach (KeyValuePair<Renderer, ShadowCastingMode> item in fpCastCache)
		{
			Renderer key = item.Key;
			if ((Object)(object)key != (Object)null)
			{
				key.shadowCastingMode = item.Value;
			}
		}
		foreach (KeyValuePair<Renderer, bool> item2 in fpEnabledCache)
		{
			Renderer key2 = item2.Key;
			if ((Object)(object)key2 != (Object)null)
			{
				key2.enabled = item2.Value;
			}
		}
		bool flag = false;
		try
		{
			FpsActorController controller = LocalPlayer.controller;
			flag = (Object)(object)controller != (Object)null && controller.firstPerson && (Object)(object)controller.fpCamera != (Object)null && ((Behaviour)controller.fpCamera).enabled;
		}
		catch
		{
		}
		foreach (Renderer item3 in fpBodyCastSet)
		{
			if (!((Object)(object)item3 == (Object)null))
			{
				item3.shadowCastingMode = (ShadowCastingMode)((!flag) ? 1 : 3);
			}
		}
		fpCastList.Clear();
		fpCastCache.Clear();
		fpEnabledCache.Clear();
		fpBodyCastSet.Clear();
		fpCastActor = null;
		fpCastHidden = false;
		Debug.Log((object)"[RFOpt] fp shadows restored");
	}

	private static void TickAoFirstPersonGate()
	{
		if (Time.unscaledTime < nextAoGate)
		{
			return;
		}
		nextAoGate = Time.unscaledTime + 0.15f;
		FpsActorController controller = LocalPlayer.controller;
		bool flag = false;
		try
		{
			flag = (Object)(object)controller != (Object)null && (Object)(object)((ActorController)controller).actor != (Object)null && controller.firstPerson && !((ActorController)controller).actor.dead && (Object)(object)controller.fpCamera != (Object)null && ((Behaviour)controller.fpCamera).enabled && (Object)(object)controller.tpCamera != (Object)null && !((Behaviour)controller.tpCamera).enabled && ((Object)(object)controller.GetActiveCamera() == (Object)null || (Object)(object)controller.GetActiveCamera() == (Object)(object)controller.fpCamera) && !controller.IsUsingOverrideCamera();
		}
		catch
		{
			flag = false;
		}
		bool flag2 = !flag;
		if (RFOptSSAO.Suppress != flag2)
		{
			RFOptSSAO.Suppress = flag2;
			Debug.Log((object)("[RFOpt] ao suppress=" + flag2));
		}
		try
		{
			TickFpShadowHide(controller, flag);
		}
		catch
		{
		}
		if (flag != lastAoFpActive)
		{
			lastAoFpActive = flag;
			if (flag)
			{
				nextApply = 0f;
			}
		}
		if (flag)
		{
			if (ssaoCameras.Count == 0 && (Object)(object)viewmodelSsao == (Object)null)
			{
				nextApply = 0f;
			}
			return;
		}
		bool num = ssaoCameras.Count > 0 || (Object)(object)viewmodelSsao != (Object)null;
		RemoveAllSSAO();
		SweepStrayAo(controller);
		if (num)
		{
			Debug.Log((object)"[RFOpt] ao gated off (not first person)");
		}
	}

	private static bool LocalBodyVisible(FpsActorController fps)
	{
		try
		{
			if ((Object)(object)fps == (Object)null || (Object)(object)((ActorController)fps).actor == (Object)null)
			{
				return false;
			}
			if ((Object)(object)((ActorController)fps).actor != (Object)(object)bodyOwner || bodyCache == null || Time.unscaledTime >= nextBodyScan)
			{
				bodyOwner = ((ActorController)fps).actor;
				bodyCache = CollectLocalModelRenderers(bodyOwner).ToArray();
				nextBodyScan = Time.unscaledTime + 2f;
			}
			Renderer[] array = bodyCache;
			foreach (Renderer val in array)
			{
				if ((Object)(object)val == (Object)null || !val.enabled)
				{
					continue;
				}
				int layer = ((Component)val).gameObject.layer;
				if (layer != 18 && layer != 19)
				{
					ShadowCastingMode shadowCastingMode = val.shadowCastingMode;
					if ((int)shadowCastingMode == 1 || (int)shadowCastingMode == 2)
					{
						return true;
					}
				}
			}
		}
		catch
		{
		}
		return false;
	}

	private static void SweepStrayAo(FpsActorController fps)
	{
		if (Time.unscaledTime < nextAoSweep)
		{
			return;
		}
		nextAoSweep = Time.unscaledTime + 2f;
		Camera val = (((Object)(object)fps != (Object)null) ? fps.fpCamera : null);
		RFOptSSAO[] array = Resources.FindObjectsOfTypeAll<RFOptSSAO>();
		foreach (RFOptSSAO rFOptSSAO in array)
		{
			if (!((Object)(object)rFOptSSAO == (Object)null) && (!((Object)(object)val != (Object)null) || !((Object)(object)((Component)rFOptSSAO).gameObject == (Object)(object)((Component)val).gameObject)))
			{
				try
				{
					((Behaviour)rFOptSSAO).enabled = false;
					Object.Destroy((Object)(object)rFOptSSAO);
					Debug.Log((object)("[RFOpt] ao stray removed cam=" + ((Object)((Component)rFOptSSAO).gameObject).name));
				}
				catch
				{
				}
			}
		}
	}

	private static void ApplySSAO(string p, bool perf, bool balanced, bool quality, bool competitive)
	{
		try
		{
			int num;
			float intensity;
			float radius;
			if (perf)
			{
				num = 0;
				intensity = 1f;
				radius = 0.4f;
			}
			else if (balanced)
			{
				num = 1;
				intensity = 0.8f;
				radius = 0.28f;
			}
			else if (quality)
			{
				num = 3;
				intensity = 1.2f;
				radius = 0.3f;
			}
			else if (competitive)
			{
				num = 3;
				intensity = 1f;
				radius = 0.3f;
			}
			else
			{
				num = 4;
				intensity = 2.4f;
				radius = 0.42f;
			}
			bool flag = num > 0;
			if (RFOptGraphicsConfig.AO >= 0)
			{
				flag = RFOptGraphicsConfig.AO > 0;
			}
			if (!flag)
			{
				num = 0;
			}
			else
			{
				if (RFOptGraphicsConfig.AOQuality >= 1)
				{
					num = Mathf.Clamp(RFOptGraphicsConfig.AOQuality, 1, 4);
				}
				if (RFOptGraphicsConfig.AOIntensity > 0f)
				{
					intensity = RFOptGraphicsConfig.AOIntensity;
				}
				if (RFOptGraphicsConfig.AORadius > 0f)
				{
					radius = RFOptGraphicsConfig.AORadius;
				}
			}
			if (num <= 0)
			{
				RemoveAllSSAO();
				EnsureFirstPersonBodyHidden(LocalPlayer.controller);
				LogAoState(0, 0f, 0f, null);
				return;
			}
			int samples;
			int blur;
			int downsampling;
			switch (num)
			{
			case 1:
				samples = 0;
				blur = 1;
				downsampling = 3;
				break;
			case 2:
				samples = 1;
				blur = 1;
				downsampling = 3;
				break;
			case 3:
				samples = 2;
				blur = 1;
				downsampling = 2;
				break;
			default:
				samples = 2;
				blur = 2;
				downsampling = 1;
				break;
			}
			PostProcessingManager instance = PostProcessingManager.instance;
			FpsActorController controller = LocalPlayer.controller;
			if ((Object)(object)controller == (Object)null || !controller.firstPerson || (Object)(object)controller.fpCamera == (Object)null || !((Behaviour)controller.fpCamera).enabled || ((Object)(object)controller.GetActiveCamera() != (Object)null && (Object)(object)controller.GetActiveCamera() != (Object)(object)controller.fpCamera))
			{
				RemoveAllSSAO();
				RemoveViewmodelSSAO();
				LogAoState(num, 0f, 0f, null);
				return;
			}
			List<Camera> list = new List<Camera>();
			if (IsSsaoCamera(controller.fpCamera, instance))
			{
				list.Add(controller.fpCamera);
			}
			EnsureFirstPersonBodyHidden(controller);
			List<Camera> list2 = null;
			foreach (KeyValuePair<Camera, RFOptSSAO> ssaoCamera in ssaoCameras)
			{
				if ((Object)(object)ssaoCamera.Key == (Object)null || (Object)(object)ssaoCamera.Value == (Object)null || !list.Contains(ssaoCamera.Key))
				{
					if (list2 == null)
					{
						list2 = new List<Camera>();
					}
					list2.Add(ssaoCamera.Key);
				}
			}
			if (list2 != null)
			{
				for (int i = 0; i < list2.Count; i++)
				{
					RemoveSsaoCamera(list2[i]);
				}
			}
			for (int j = 0; j < list.Count; j++)
			{
				Camera val = list[j];
				if (!ssaoCameras.TryGetValue(val, out var value) || (Object)(object)value == (Object)null)
				{
					value = ((Component)val).GetComponent<RFOptSSAO>();
					if ((Object)(object)value == (Object)null)
					{
						value = ((Component)val).gameObject.AddComponent<RFOptSSAO>();
					}
					ssaoCameras[val] = value;
				}
				value.Configure(radius, intensity, samples, blur, downsampling);
				value.Attenuation = 0.6f;
				value.ContactStrength = AoContactStrength();
				value.FadeDistance = AoFadeDistance();
				value.SetTerrainDn(on: true);
			}
			if (RFOptUnifiedFp.Applied)
			{
				RemoveViewmodelSSAO();
			}
			else
			{
				ApplyViewmodelSSAO(controller, intensity);
			}
			ProbeAo(list);
			LogAoState(num, intensity, radius, list);
		}
		catch (Exception ex)
		{
			if (!loggedError)
			{
				loggedError = true;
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
	}

	private static bool IsSsaoCamera(Camera c, PostProcessingManager ppm)
	{
		if ((Object)(object)c == (Object)null || !((Behaviour)c).enabled || !((Component)c).gameObject.activeInHierarchy)
		{
			return false;
		}
		if ((Object)(object)c.targetTexture != (Object)null || c.orthographic)
		{
			return false;
		}
		PostProcessLayer component = ((Component)c).GetComponent<PostProcessLayer>();
		if ((Object)(object)component == (Object)null)
		{
			return false;
		}
		if ((Object)(object)ppm != (Object)null && (Object)(object)ppm.finalLayer != (Object)null && (Object)(object)component == (Object)(object)ppm.finalLayer)
		{
			return false;
		}
		string text = ((Object)c).name.ToLowerInvariant();
		if (text.Contains("preview") || text.Contains("model camera") || text.Contains("global post-processing"))
		{
			return false;
		}
		return true;
	}

	private static void RemoveSsaoCamera(Camera c)
	{
		try
		{
			if ((Object)(object)c != (Object)null && ssaoCameras.TryGetValue(c, out var value) && (Object)(object)value != (Object)null)
			{
				((Behaviour)value).enabled = false;
				Object.Destroy((Object)(object)value);
			}
			ssaoCameras.Remove(c);
		}
		catch
		{
		}
	}

	private static List<Renderer> CollectLocalModelRenderers(Actor actor)
	{
		List<Renderer> list = new List<Renderer>();
		if ((Object)(object)actor == (Object)null)
		{
			return list;
		}
		try
		{
			ActiveRaggy ragdoll = actor.ragdoll;
			Renderer[] array = (((Object)(object)ragdoll != (Object)null) ? ragdoll.AnimatedRenderers() : null);
			if (array != null)
			{
				list.AddRange(array);
			}
		}
		catch
		{
		}
		try
		{
			if (actor.accessoryRenderer != null)
			{
				list.AddRange(actor.accessoryRenderer);
			}
		}
		catch
		{
		}
		try
		{
			list.AddRange(((Component)actor).GetComponentsInChildren<Renderer>(true));
		}
		catch
		{
		}
		for (int num = list.Count - 1; num >= 0; num--)
		{
			if ((Object)(object)list[num] == (Object)null)
			{
				list.RemoveAt(num);
			}
			else
			{
				for (int i = 0; i < num; i++)
				{
					if ((Object)(object)list[i] == (Object)(object)list[num])
					{
						list.RemoveAt(num);
						break;
					}
				}
			}
		}
		return list;
	}

	private static void EnsureFirstPersonBodyHidden(FpsActorController fps)
	{
		try
		{
			if ((Object)(object)fps == (Object)null || !fps.firstPerson || (Object)(object)fps.fpCamera == (Object)null || !((Behaviour)fps.fpCamera).enabled || !RFOptUnifiedFp.Applied || ((Object)(object)fps.GetActiveCamera() != (Object)null && (Object)(object)fps.GetActiveCamera() != (Object)(object)fps.fpCamera))
			{
				return;
			}
			Actor actor = ((ActorController)fps).actor;
			if ((Object)(object)actor == (Object)null)
			{
				return;
			}
			List<Renderer> list = CollectLocalModelRenderers(actor);
			for (int i = 0; i < list.Count; i++)
			{
				Renderer val = list[i];
				if ((Object)(object)val == (Object)null)
				{
					continue;
				}
				switch (((Component)val).gameObject.layer)
				{
				case 15:
					if (!fpCastCache.ContainsKey(val))
					{
						fpCastCache[val] = val.shadowCastingMode;
					}
					if (!fpEnabledCache.ContainsKey(val))
					{
						fpEnabledCache[val] = val.enabled;
					}
					fpBodyCastSet.Add(val);
					if ((int)val.shadowCastingMode != 0)
					{
						val.shadowCastingMode = (ShadowCastingMode)0;
					}
					if (val.enabled)
					{
						val.enabled = false;
					}
					break;
				default:
					if ((int)val.shadowCastingMode != 3)
					{
						val.shadowCastingMode = (ShadowCastingMode)3;
					}
					break;
				case 18:
				case 19:
					break;
				}
			}
		}
		catch
		{
		}
	}

	private static void RemoveAllSSAO()
	{
		RemoveViewmodelSSAO();
		if (ssaoCameras.Count != 0)
		{
			List<Camera> list = new List<Camera>(ssaoCameras.Keys);
			for (int i = 0; i < list.Count; i++)
			{
				RemoveSsaoCamera(list[i]);
			}
			ssaoCameras.Clear();
		}
	}

	private static void ApplyViewmodelSSAO(FpsActorController fps, float intensity)
	{
		try
		{
			Camera val = (((Object)(object)fps != (Object)null) ? fps.fpViewModelCamera : null);
			if ((Object)(object)val == (Object)null)
			{
				RemoveViewmodelSSAO();
				return;
			}
			if ((Object)(object)viewmodelSsao == (Object)null || (Object)(object)((Component)viewmodelSsao).gameObject != (Object)(object)((Component)val).gameObject)
			{
				RemoveViewmodelSSAO();
				viewmodelSsao = ((Component)val).gameObject.AddComponent<RFOptSSAO>();
			}
			float intensity2 = Mathf.Clamp(intensity * 0.55f, 0.45f, 1f);
			float radius = 0.1f;
			try
			{
				string environmentVariable = Environment.GetEnvironmentVariable("RFOPT_VMRADIUS");
				if (!string.IsNullOrEmpty(environmentVariable) && float.TryParse(environmentVariable, out var result))
				{
					radius = Mathf.Clamp(result, 0.01f, 1f);
				}
				string environmentVariable2 = Environment.GetEnvironmentVariable("RFOPT_VMINTENSITY");
				if (!string.IsNullOrEmpty(environmentVariable2) && float.TryParse(environmentVariable2, out var result2))
				{
					intensity2 = Mathf.Clamp(result2, 0.1f, 4f);
				}
			}
			catch
			{
			}
			viewmodelSsao.Configure(radius, intensity2, 2, 2, 1);
			float nearRadius = 0.035f;
			try
			{
				string environmentVariable3 = Environment.GetEnvironmentVariable("RFOPT_VMNEAR");
				if (!string.IsNullOrEmpty(environmentVariable3) && float.TryParse(environmentVariable3, out var result3))
				{
					nearRadius = Mathf.Clamp(result3, 0f, 0.3f);
				}
			}
			catch
			{
			}
			viewmodelSsao.NearRadius = nearRadius;
			viewmodelSsao.VmKernel = 1f;
			viewmodelSsao.ContactStrength = AoContactStrength();
			viewmodelSsao.FadeDistance = 4f;
			((Behaviour)viewmodelSsao).enabled = true;
		}
		catch (Exception ex)
		{
			if (!loggedError)
			{
				loggedError = true;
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
	}

	private static void RemoveViewmodelSSAO()
	{
		try
		{
			if ((Object)(object)viewmodelSsao != (Object)null)
			{
				((Behaviour)viewmodelSsao).enabled = false;
				Object.Destroy((Object)(object)viewmodelSsao);
			}
		}
		catch
		{
		}
		viewmodelSsao = null;
	}

	private static float AoFadeDistance()
	{
		float result = 50f;
		try
		{
			string environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AOFADE");
			if (environmentVariable != null && float.TryParse(environmentVariable, out var result2) && result2 > 0f)
			{
				result = result2;
			}
		}
		catch
		{
		}
		return result;
	}

	private static float AoContactStrength()
	{
		float result = 0.8f;
		try
		{
			string environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AOCONTACT");
			if (environmentVariable != null && float.TryParse(environmentVariable, out var result2))
			{
				result = Mathf.Clamp01(result2);
			}
		}
		catch
		{
		}
		return result;
	}

	private static void LogAoState(int q, float intensity, float radius, List<Camera> active)
	{
		try
		{
			string text = q + "|" + intensity.ToString("0.00") + "|" + radius.ToString("0.00") + "|" + ssaoCameras.Count;
			if (text == lastAoKey)
			{
				return;
			}
			lastAoKey = text;
			Debug.Log((object)("[RFOpt] ssao q=" + q + " intensity=" + intensity.ToString("0.00") + " radius=" + radius.ToString("0.00") + " cameras=" + ssaoCameras.Count));
			if (active != null && Environment.GetEnvironmentVariable("RFOPT_AOPROBE") == "1")
			{
				for (int i = 0; i < active.Count; i++)
				{
					Camera val = active[i];
					RFOptSSAO rFOptSSAO = (((Object)(object)val != (Object)null) ? ((Component)val).GetComponent<RFOptSSAO>() : null);
					Debug.Log((object)("[RFOpt] ssao active cam=" + (((Object)(object)val != (Object)null) ? ((Object)val).name : "-") + " depth=" + (((Object)(object)val != (Object)null) ? ((object)val.depthTextureMode/*cast due to constrained. prefix*/).ToString() : "-") + " comp=" + ((Object)(object)rFOptSSAO != (Object)null) + " enabled=" + ((Object)(object)rFOptSSAO != (Object)null && ((Behaviour)rFOptSSAO).enabled) + " failed=" + ((Object)(object)rFOptSSAO != (Object)null && rFOptSSAO.Failed)));
				}
			}
		}
		catch
		{
		}
	}

	private static void ProbeAo(List<Camera> active)
	{
		if (aoProbeLogged || Environment.GetEnvironmentVariable("RFOPT_AOPROBE") != "1" || active.Count == 0)
		{
			return;
		}
		aoProbeLogged = true;
		try
		{
			Shader val = Shader.Find("Hidden/SSAO");
			int num = -1;
			bool flag = false;
			if ((Object)(object)val != (Object)null)
			{
				flag = val.isSupported;
				Material val2 = new Material(val);
				num = val2.passCount;
				Object.Destroy((Object)val2);
			}
			Debug.Log((object)("[RFOpt] ssao probe shader=" + ((Object)(object)val != (Object)null) + " passes=" + num + " supported=" + flag + " crease=" + ((Object)(object)Shader.Find("Hidden/CreaseShading") != (Object)null)));
			for (int i = 0; i < active.Count; i++)
			{
				Camera val3 = active[i];
				RFOptSSAO component = ((Component)val3).GetComponent<RFOptSSAO>();
				Debug.Log((object)("[RFOpt] ssao cam=" + ((Object)val3).name + " depth=" + ((object)val3.depthTextureMode/*cast due to constrained. prefix*/).ToString() + " comp=" + ((Object)(object)component != (Object)null) + " enabled=" + ((Object)(object)component != (Object)null && ((Behaviour)component).enabled) + " failed=" + ((Object)(object)component != (Object)null && component.Failed)));
			}
		}
		catch (Exception ex)
		{
			try
			{
				Debug.LogException(ex);
			}
			catch
			{
			}
		}
	}

	private static void ApplyTaa(PostProcessingManager ppm, bool on)
	{
		try
		{
			string state = on ? (RFOptGraphicsConfig.TAAHigh ? "taahigh" : "taa") : "off";
			bool reset = state != lastTaaState;
			lastTaaState = state;
			Camera[] allCameras = Camera.allCameras;
			foreach (Camera val in allCameras)
			{
				if ((Object)(object)val == (Object)null || val.targetTexture != (Object)null)
				{
					continue;
				}
				PostProcessLayer component = ((Component)val).GetComponent<PostProcessLayer>();
				if (!((Object)(object)component == (Object)null) && !((Object)(object)component == (Object)(object)ppm.finalLayer) && !(((Object)val).name == "Global Post-processing") && !PathHas(((Component)val).transform, "Global Post-processing"))
				{
					component.antialiasingMode = (PostProcessLayer.Antialiasing)(on ? 3 : ((RFOptGraphicsConfig.AAMode == "auto" && RFOptGraphicsConfig.MSAA <= 0) ? 2 : 0));
					if (on)
					{
						val.depthTextureMode = (DepthTextureMode)((int)val.depthTextureMode | 1);
						val.depthTextureMode = (DepthTextureMode)((int)val.depthTextureMode | 4);
						try
						{
							var taa = component.temporalAntialiasing;
							if (taa != null)
							{
								bool high = RFOptGraphicsConfig.TAAHigh;
								taa.jitterSpread = high ? 0.85f : 0.75f;
								taa.sharpness = high ? 0.20f : 0.25f;
								taa.stationaryBlending = high ? 0.97f : 0.95f;
								taa.motionBlending = high ? 0.90f : 0.85f;
								if (reset) component.ResetHistory();
							}
						}
						catch
						{
						}
					}
				}
			}
		}
		catch
		{
		}
	}

	private static PostProcessProfile MotionBlurProfile(PostProcessingManager ppm)
	{
		try
		{
			if (ppm != null)
			{
				if (ppm.aoVolume != null)
				{
					if (ppm.aoVolume.profile != null) return ppm.aoVolume.profile;
					if (ppm.aoVolume.sharedProfile != null) return ppm.aoVolume.sharedProfile;
				}
				if (ppm.globalVolume != null && ppm.globalVolume.profile != null) return ppm.globalVolume.profile;
				if (ppm.ingameProfile != null) return ppm.ingameProfile;
			}
		}
		catch
		{
		}
		return ppm != null ? ppm.aoProfile : null;
	}

	private static void ApplyAdvanced(PostProcessingManager ppm, bool ssr, bool dof, int motionBlurAmount, bool vignette, bool grain, bool ca)
	{
		if (ssr)
		{
			ScreenSpaceReflections val = Ensure<ScreenSpaceReflections>(ppm.aoProfile);
			if ((Object)(object)val != (Object)null)
			{
				((PostProcessEffectSettings)val).active = true;
				BoolParameter val2 = new BoolParameter();
				((ParameterOverride<bool>)val2).value = true;
				((ParameterOverride)val2).overrideState = true;
				((PostProcessEffectSettings)val).enabled = val2;
			}
		}
		else
		{
			DisableEffect<ScreenSpaceReflections>(ppm.aoProfile);
		}
		if (dof)
		{
			DepthOfField val3 = Ensure<DepthOfField>(ppm.aoProfile);
			if ((Object)(object)val3 != (Object)null)
			{
				((PostProcessEffectSettings)val3).active = true;
				BoolParameter val4 = new BoolParameter();
				((ParameterOverride<bool>)val4).value = true;
				((ParameterOverride)val4).overrideState = true;
				((PostProcessEffectSettings)val3).enabled = val4;
				FloatParameter val5 = new FloatParameter();
				((ParameterOverride<float>)val5).value = 20f;
				((ParameterOverride)val5).overrideState = true;
				val3.focusDistance = val5;
				FloatParameter val6 = new FloatParameter();
				((ParameterOverride<float>)val6).value = 2.8f;
				((ParameterOverride)val6).overrideState = true;
				val3.aperture = val6;
				FloatParameter val7 = new FloatParameter();
				((ParameterOverride<float>)val7).value = 50f;
				((ParameterOverride)val7).overrideState = true;
				val3.focalLength = val7;
			}
		}
		else
		{
			DisableEffect<DepthOfField>(ppm.aoProfile);
		}
		if (motionBlurAmount > 0)
		{
			PostProcessProfile mbProfile = MotionBlurProfile(ppm);
			MotionBlur val8 = Ensure<MotionBlur>(mbProfile);
			if ((Object)(object)val8 != (Object)null)
			{
				((PostProcessEffectSettings)val8).active = true;
				BoolParameter val9 = new BoolParameter();
				((ParameterOverride<bool>)val9).value = true;
				((ParameterOverride)val9).overrideState = true;
				((PostProcessEffectSettings)val8).enabled = val9;
				FloatParameter val10 = new FloatParameter();
				((ParameterOverride<float>)val10).value = 360f * Mathf.Clamp(motionBlurAmount, 0, 100) / 100f;
				((ParameterOverride<float>)val10).overrideState = true;
				val8.shutterAngle = val10;
				IntParameter val11 = new IntParameter();
				((ParameterOverride<int>)val11).value = 16;
				((ParameterOverride<int>)val11).overrideState = true;
				val8.sampleCount = val11;
				if (mbProfile != null)
				{
					string mbKey = motionBlurAmount + "|" + ((Object)mbProfile).name;
					if (mbKey != lastMbKey)
					{
						lastMbKey = mbKey;
						Debug.Log("[RFOpt] mb profile=" + ((Object)mbProfile).name + " amount=" + motionBlurAmount + "% shutter=" + val8.shutterAngle.value.ToString("0.0") + " samples=" + val8.sampleCount.value);
					}
				}
			}
		}
		else
		{
			DisableEffect<MotionBlur>(MotionBlurProfile(ppm));
			DisableEffect<MotionBlur>(ppm.aoProfile);
			try
			{
				DisableEffect<MotionBlur>(ppm.ingameProfile);
				DisableEffect<MotionBlur>(ppm.menuProfile);
				DisableEffect<MotionBlur>(ppm.nightVisionProfile);
				if (ppm.aoVolume != null && ppm.aoVolume.profile != null)
				{
					DisableEffect<MotionBlur>(ppm.aoVolume.profile);
				}
				if (ppm.aoVolume != null && ppm.aoVolume.sharedProfile != null)
				{
					DisableEffect<MotionBlur>(ppm.aoVolume.sharedProfile);
				}
			}
			catch
			{
			}
		}
		if (vignette)
		{
			Vignette val12 = Ensure<Vignette>(ppm.ingameProfile);
			if ((Object)(object)val12 != (Object)null)
			{
				((PostProcessEffectSettings)val12).active = true;
				BoolParameter val13 = new BoolParameter();
				((ParameterOverride<bool>)val13).value = true;
				((ParameterOverride)val13).overrideState = true;
				((PostProcessEffectSettings)val12).enabled = val13;
				FloatParameter val14 = new FloatParameter();
				((ParameterOverride<float>)val14).value = 0.22f;
				((ParameterOverride)val14).overrideState = true;
				val12.intensity = val14;
				FloatParameter val15 = new FloatParameter();
				((ParameterOverride<float>)val15).value = 0.4f;
				((ParameterOverride)val15).overrideState = true;
				val12.smoothness = val15;
				FloatParameter val16 = new FloatParameter();
				((ParameterOverride<float>)val16).value = 1f;
				((ParameterOverride)val16).overrideState = true;
				val12.roundness = val16;
			}
		}
		else
		{
			DisableEffect<Vignette>(ppm.ingameProfile);
		}
		if (grain)
		{
			Grain val17 = Ensure<Grain>(ppm.ingameProfile);
			if ((Object)(object)val17 != (Object)null)
			{
				((PostProcessEffectSettings)val17).active = true;
				BoolParameter val18 = new BoolParameter();
				((ParameterOverride<bool>)val18).value = true;
				((ParameterOverride)val18).overrideState = true;
				((PostProcessEffectSettings)val17).enabled = val18;
				FloatParameter val19 = new FloatParameter();
				((ParameterOverride<float>)val19).value = 0.12f;
				((ParameterOverride)val19).overrideState = true;
				val17.intensity = val19;
				FloatParameter val20 = new FloatParameter();
				((ParameterOverride<float>)val20).value = 1.2f;
				((ParameterOverride)val20).overrideState = true;
				val17.size = val20;
			}
		}
		else
		{
			DisableEffect<Grain>(ppm.ingameProfile);
		}
		if (ca)
		{
			ChromaticAberration val21 = Ensure<ChromaticAberration>(ppm.ingameProfile);
			if ((Object)(object)val21 != (Object)null)
			{
				((PostProcessEffectSettings)val21).active = true;
				BoolParameter val22 = new BoolParameter();
				((ParameterOverride<bool>)val22).value = true;
				((ParameterOverride)val22).overrideState = true;
				((PostProcessEffectSettings)val21).enabled = val22;
				FloatParameter val23 = new FloatParameter();
				((ParameterOverride<float>)val23).value = 0.06f;
				((ParameterOverride)val23).overrideState = true;
				val21.intensity = val23;
			}
		}
		else
		{
			DisableEffect<ChromaticAberration>(ppm.ingameProfile);
		}
	}

	private static void ApplyBloom(PostProcessProfile profile, int mode)
	{
		if ((Object)(object)profile == (Object)null)
		{
			return;
		}
		Bloom setting = profile.GetSetting<Bloom>();
		if (!((Object)(object)setting == (Object)null))
		{
			bool flag = (((PostProcessEffectSettings)setting).active = mode > 0);
			BoolParameter val = new BoolParameter();
			((ParameterOverride<bool>)val).value = flag;
			((ParameterOverride)val).overrideState = true;
			((PostProcessEffectSettings)setting).enabled = val;
			if (flag)
			{
				BoolParameter val2 = new BoolParameter();
				((ParameterOverride<bool>)val2).value = mode == 1;
				((ParameterOverride)val2).overrideState = true;
				setting.fastMode = val2;
				FloatParameter val3 = new FloatParameter();
				((ParameterOverride<float>)val3).value = 0.7f;
				((ParameterOverride)val3).overrideState = true;
				setting.softKnee = val3;
				FloatParameter val4 = new FloatParameter();
				((ParameterOverride<float>)val4).value = 7f;
				((ParameterOverride)val4).overrideState = true;
				setting.diffusion = val4;
			}
		}
	}
}


