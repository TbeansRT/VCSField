using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering.PostProcessing;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class RFOptGfxDiag
{
	private static string lastScene;

	private static float nextTime;

	private static float nextCamTime;

	private static float nextMbTime;

	private static string lastMbLine;

	private static bool mbForceTried;

	public static void Tick()
	{
		try
		{
			if (Environment.GetEnvironmentVariable("RFOPT_MBFORCE") == "1" && !mbForceTried)
			{
				mbForceTried = true;
				ForceMbBaseSettings();
			}
		}
		catch
		{
		}
		try
		{
			if (Environment.GetEnvironmentVariable("RFOPT_MBDEBUG") == "1")
			{
				Camera[] debugCameras = Camera.allCameras;
				for (int di = 0; di < debugCameras.Length; di++)
				{
					Camera dc = debugCameras[di];
					if ((Object)(object)dc == (Object)null || ((Object)dc).name != "Scenery Camera") continue;
					PostProcessLayer dp = ((Component)dc).GetComponent<PostProcessLayer>();
					if ((Object)(object)dp != (Object)null && dp.debugLayer != null) dp.debugLayer.RequestDebugOverlay(DebugOverlay.MotionVectors);
				}
			}
		}
		catch
		{
		}
		try
		{
			if (Environment.GetEnvironmentVariable("RFOPT_GFXDIAG") == "1" && Time.unscaledTime >= nextMbTime)
			{
				nextMbTime = Time.unscaledTime + 3f;
				DumpPplMbState();
			}
		}
		catch
		{
		}
		if (Environment.GetEnvironmentVariable("RFOPT_CAMDIAG") == "1" && Time.unscaledTime >= nextCamTime)
		{
			nextCamTime = Time.unscaledTime + 5f;
			try
			{
				if ((Object)(object)PostProcessingManager.instance != (Object)null && (Object)(object)LocalPlayer.controller != (Object)null)
				{
					StringBuilder stringBuilder = new StringBuilder();
					DumpPlayerCameras(stringBuilder);
					Debug.Log((object)stringBuilder.ToString());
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
		Scene activeScene = SceneManager.GetActiveScene();
		string name = activeScene.name;
		if (name == lastScene || Time.unscaledTime < nextTime)
		{
			return;
		}
		nextTime = Time.unscaledTime + 3f;
		try
		{
			if (Options.IsInitialized() && !((Object)(object)PostProcessingManager.instance == (Object)null))
			{
				Dump();
				lastScene = name;
			}
		}
		catch (Exception ex2)
		{
			lastScene = name;
			try
			{
				Debug.LogException(ex2);
			}
			catch
			{
			}
		}
	}

	private static void Dump()
	{
		StringBuilder stringBuilder = new StringBuilder();
		Scene activeScene = SceneManager.GetActiveScene();
		stringBuilder.AppendLine("[RFOptGfx] diag begin scene=" + activeScene.name);
		stringBuilder.AppendLine("[RFOptGfx] screen=" + Screen.width + "x" + Screen.height + " mode=" + ((object)Screen.fullScreenMode/*cast due to constrained. prefix*/).ToString() + " fullscreen=" + Screen.fullScreen);
		stringBuilder.AppendLine("[RFOptGfx] quality level=" + QualitySettings.GetQualityLevel() + " lodBias=" + QualitySettings.lodBias + " shadowDist=" + QualitySettings.shadowDistance + " cascades=" + QualitySettings.shadowCascades + " shadowRes=" + ((object)QualitySettings.shadowResolution/*cast due to constrained. prefix*/).ToString() + " shadows=" + ((object)QualitySettings.shadows/*cast due to constrained. prefix*/).ToString() + " pixelLights=" + QualitySettings.pixelLightCount + " texLimit=" + QualitySettings.masterTextureLimit + " aniso=" + ((object)QualitySettings.anisotropicFiltering/*cast due to constrained. prefix*/).ToString() + " skins=" + ((object)QualitySettings.skinWeights/*cast due to constrained. prefix*/).ToString() + " softParticles=" + QualitySettings.softParticles + " softVegetation=" + QualitySettings.softVegetation + " particleBudget=" + QualitySettings.particleRaycastBudget + " realtimeReflectionProbes=" + QualitySettings.realtimeReflectionProbes + " maxLod=" + QualitySettings.maximumLODLevel + " msaa=" + QualitySettings.antiAliasing + " shadowProjection=" + ((object)QualitySettings.shadowProjection/*cast due to constrained. prefix*/).ToString());
		if (Environment.GetEnvironmentVariable("RFOPT_SCALEPROBE") == "1")
		{
			try
			{
				Camera[] allCameras = Camera.allCameras;
				for (int i = 0; i < allCameras.Length; i++)
				{
					if ((Object)(object)allCameras[i] != (Object)null)
					{
						allCameras[i].allowDynamicResolution = true;
					}
				}
				ScalableBufferManager.ResizeBuffers(0.8f, 0.8f);
				stringBuilder.AppendLine("[RFOptGfx] scale 0.8 -> " + ScalableBufferManager.widthScaleFactor + "x" + ScalableBufferManager.heightScaleFactor);
				ScalableBufferManager.ResizeBuffers(1.25f, 1.25f);
				stringBuilder.AppendLine("[RFOptGfx] scale 1.25 -> " + ScalableBufferManager.widthScaleFactor + "x" + ScalableBufferManager.heightScaleFactor);
				ScalableBufferManager.ResizeBuffers(1f, 1f);
				stringBuilder.AppendLine("[RFOptGfx] scale restore -> " + ScalableBufferManager.widthScaleFactor + "x" + ScalableBufferManager.heightScaleFactor);
			}
			catch (Exception ex)
			{
				stringBuilder.AppendLine("[RFOptGfx] scale probe error=" + ex.Message);
			}
		}
		stringBuilder.AppendLine("[RFOptGfx] system gfx=" + ((object)SystemInfo.graphicsDeviceType/*cast due to constrained. prefix*/).ToString() + " device=" + SystemInfo.graphicsDeviceName + " api=" + SystemInfo.graphicsDeviceVersion + " maxTex=" + SystemInfo.maxTextureSize + " supportsMotionVectors=" + SafeProp("supportsMotionVectors") + " supportsInstancing=" + SafeProp("supportsInstancing") + " supportsCompute=" + SafeProp("supportsComputeShaders") + " supportsDynamicRes=" + SafeProp("supportsDynamicResolution") + " scaled=" + ScalableBufferManager.widthScaleFactor + "x" + ScalableBufferManager.heightScaleFactor);
		stringBuilder.AppendLine("[RFOptGfx] drawDistance=" + Options.maxDrawDistance + " uiScale=" + GameManager.UI_SCALE);
		DumpOptions(stringBuilder);
		DumpCameras(stringBuilder);
		DumpPostProcessing(stringBuilder);
		DumpTerrain(stringBuilder);
		DumpShaders(stringBuilder);
		Debug.Log((object)stringBuilder.ToString());
		Debug.Log((object)"[RFOptGfx] diag end");
	}

	private static void DumpOptions(StringBuilder sb)
	{
		Options instance = Options.instance;
		sb.AppendLine("[RFOptGfx] options videoCanvas=" + (((Object)(object)instance.videoOptions != (Object)null) ? ((Object)instance.videoOptions).name : "null"));
		OptionDropdown[] componentsInChildren = ((Component)instance).GetComponentsInChildren<OptionDropdown>(true);
		foreach (OptionDropdown val in componentsInChildren)
		{
			sb.AppendLine("[RFOptGfx] dropdown id=" + ((object)val.id/*cast due to constrained. prefix*/).ToString() + " value=" + val.value + " default=" + val.defaultValue + " object=" + Path(((Component)val).transform));
		}
		OptionToggle[] componentsInChildren2 = ((Component)instance).GetComponentsInChildren<OptionToggle>(true);
		foreach (OptionToggle val2 in componentsInChildren2)
		{
			sb.AppendLine("[RFOptGfx] toggle id=" + ((object)val2.id/*cast due to constrained. prefix*/).ToString() + " value=" + val2.value + " default=" + val2.defaultValue + " object=" + Path(((Component)val2).transform));
		}
		OptionSlider[] componentsInChildren3 = ((Component)instance).GetComponentsInChildren<OptionSlider>(true);
		foreach (OptionSlider val3 in componentsInChildren3)
		{
			sb.AppendLine("[RFOptGfx] slider id=" + ((object)val3.id/*cast due to constrained. prefix*/).ToString() + " value=" + val3.value + " object=" + Path(((Component)val3).transform));
		}
		OptionResolution[] componentsInChildren4 = ((Component)instance).GetComponentsInChildren<OptionResolution>(true);
		foreach (OptionResolution val4 in componentsInChildren4)
		{
			Dropdown componentInChildren = ((Component)val4).GetComponentInChildren<Dropdown>(true);
			sb.AppendLine("[RFOptGfx] resolution object=" + Path(((Component)val4).transform) + " index=" + (((Object)(object)componentInChildren != (Object)null) ? componentInChildren.value : (-1)) + " options=" + (((Object)(object)componentInChildren != (Object)null) ? componentInChildren.options.Count : (-1)));
		}
		if ((Object)(object)instance.videoOptions != (Object)null)
		{
			sb.AppendLine("[RFOptGfx] video canvas hierarchy:");
			DumpHierarchy(sb, ((Component)instance.videoOptions).transform, 0, 6);
		}
	}

	private static void DumpHierarchy(StringBuilder sb, Transform t, int depth, int maxDepth)
	{
		if ((Object)(object)t == (Object)null || depth > maxDepth)
		{
			return;
		}
		List<string> list = new List<string>();
		Component[] components = ((Component)t).GetComponents<Component>();
		foreach (Component val in components)
		{
			if ((Object)(object)val == (Object)null)
			{
				continue;
			}
			string text = ((object)val).GetType().Name;
			OptionDropdown val2 = (OptionDropdown)(object)((val is OptionDropdown) ? val : null);
			if (val2 != null)
			{
				text = text + "(id=" + ((object)val2.id/*cast due to constrained. prefix*/).ToString() + ",v=" + val2.value + ")";
			}
			else
			{
				OptionToggle val3 = (OptionToggle)(object)((val is OptionToggle) ? val : null);
				if (val3 != null)
				{
					text = text + "(id=" + ((object)val3.id/*cast due to constrained. prefix*/).ToString() + ",v=" + val3.value + ")";
				}
				else
				{
					OptionSlider val4 = (OptionSlider)(object)((val is OptionSlider) ? val : null);
					if (val4 != null)
					{
						text = text + "(id=" + ((object)val4.id/*cast due to constrained. prefix*/).ToString() + ",v=" + val4.value + ")";
					}
					else
					{
						Dropdown val5 = (Dropdown)(object)((val is Dropdown) ? val : null);
						if (val5 != null)
						{
							text = text + "(dropdown=" + val5.value + "/" + val5.options.Count + ")";
						}
						else
						{
							Toggle val6 = (Toggle)(object)((val is Toggle) ? val : null);
							if (val6 != null)
							{
								text = text + "(toggle=" + val6.isOn + ")";
							}
							else
							{
								Slider val7 = (Slider)(object)((val is Slider) ? val : null);
								if (val7 != null)
								{
									text = text + "(slider=" + val7.value + ")";
								}
							}
						}
					}
				}
			}
			list.Add(text);
		}
		RectTransform val8 = (RectTransform)(object)((t is RectTransform) ? t : null);
		string text2 = (((Object)(object)val8 == (Object)null) ? "" : (" anchor=" + ((object)val8.anchorMin/*cast due to constrained. prefix*/).ToString() + "/" + ((object)val8.anchorMax/*cast due to constrained. prefix*/).ToString() + " pos=" + ((object)val8.anchoredPosition/*cast due to constrained. prefix*/).ToString() + " size=" + ((object)val8.sizeDelta/*cast due to constrained. prefix*/).ToString()));
		sb.AppendLine("[RFOptGfx] UI " + new string(' ', depth * 2) + ((Object)t).name + " active=" + ((Component)t).gameObject.activeSelf + " comps=" + string.Join(",", list) + text2);
		int num = Math.Min(t.childCount, 40);
		for (int j = 0; j < num; j++)
		{
			DumpHierarchy(sb, t.GetChild(j), depth + 1, maxDepth);
		}
	}

	private static void ForceMbBaseSettings()
	{
		try
		{
			FieldInfo field = typeof(PostProcessManager).GetField("m_BaseSettings", BindingFlags.Instance | BindingFlags.NonPublic);
			if (field == null) return;
			List<PostProcessEffectSettings> list = field.GetValue(PostProcessManager.instance) as List<PostProcessEffectSettings>;
			if (list == null) return;
			for (int i = 0; i < list.Count; i++)
			{
				MotionBlur mb = list[i] as MotionBlur;
				if (mb == null) continue;
				mb.active = true;
				mb.enabled.value = true;
				mb.enabled.overrideState = true;
				mb.shutterAngle.value = 360f;
				mb.shutterAngle.overrideState = true;
				mb.sampleCount.value = 16;
				mb.sampleCount.overrideState = true;
				Debug.Log("[RFOptGfx] mbfource baseSettings shutter=360 samples=16");
				return;
			}
		}
		catch (Exception ex)
		{
			try { Debug.LogException(ex); } catch { }
		}
	}

	private static void DumpPplMbState()
	{
		Camera[] cameras = Camera.allCameras;
		for (int i = 0; i < cameras.Length; i++)
		{
			Camera camera = cameras[i];
			if ((Object)(object)camera == (Object)null || ((Object)camera).name != "Scenery Camera") continue;
			PostProcessLayer ppl = ((Component)camera).GetComponent<PostProcessLayer>();
			if ((Object)(object)ppl == (Object)null) continue;
			PostProcessBundle bundle = ppl.GetBundle<MotionBlur>();
			MotionBlur mb = (bundle != null) ? (bundle.settings as MotionBlur) : null;
			bool dirty = false;
			try
			{
				FieldInfo field = typeof(PostProcessLayer).GetField("m_SettingsUpdateNeeded", BindingFlags.Instance | BindingFlags.NonPublic);
				if (field != null) dirty = (bool)field.GetValue(ppl);
			}
			catch
			{
			}
			string line = "[RFOptGfx] pplmb dirty=" + dirty + " bundles=" + ppl.haveBundlesBeenInited + " flags=" + ((object)ppl.cameraDepthFlags/*cast due to constrained. prefix*/).ToString() + " active=" + ((bundle != null) ? bundle.settings.active.ToString() : "-") + " enabled=" + ((mb != null && mb.enabled != null) ? mb.enabled.value.ToString() : "-") + " shutter=" + ((mb != null && mb.shutterAngle != null) ? mb.shutterAngle.value.ToString("0.0") : "-") + " samples=" + ((mb != null && mb.sampleCount != null) ? mb.sampleCount.value.ToString() : "-");
			PostProcessingManager ppm = PostProcessingManager.instance;
			if ((Object)(object)ppm != (Object)null)
			{
				line += " ppmAo=" + (((Object)(object)ppm.aoVolume != (Object)null) ? ppm.aoVolume.GetInstanceID().ToString() : "-");
				List<PostProcessVolume> active = new List<PostProcessVolume>();
				PostProcessManager.instance.GetActiveVolumes(ppl, active, false, false);
				for (int vi = 0; vi < active.Count; vi++)
				{
					PostProcessVolume v = active[vi];
					PostProcessProfile p = (v != null) ? v.profile : null;
					string settings = "";
					if (p != null)
					{
						for (int si = 0; si < p.settings.Count; si++)
						{
							PostProcessEffectSettings s = p.settings[si];
							if (s != null) settings += (si == 0 ? "" : ",") + s.GetType().Name + (s.active ? "" : "(off)");
						}
					}
					line += " vol" + vi + "=" + ((v != null) ? v.GetInstanceID().ToString() : "-") + ":" + ((p != null) ? p.GetInstanceID().ToString() : "-") + "[" + settings + "]";
				}
			}
			if (line != lastMbLine)
			{
				lastMbLine = line;
				Debug.Log(line);
			}
		}
	}

	private static void DumpCameras(StringBuilder sb)
	{
		Camera[] allCameras = Camera.allCameras;
		sb.AppendLine("[RFOptGfx] cameras=" + allCameras.Length);
		Camera[] array = allCameras;
		foreach (Camera val in array)
		{
			sb.AppendLine("[RFOptGfx] cam " + Path(((Component)val).transform) + " type=" + ((object)val.cameraType/*cast due to constrained. prefix*/).ToString() + " depth=" + val.depth + " ortho=" + val.orthographic + " far=" + val.farClipPlane + " hdr=" + val.allowHDR + " msaa=" + val.allowMSAA + " dynRes=" + val.allowDynamicResolution + " target=" + (((Object)(object)val.targetTexture != (Object)null) ? ((Object)val.targetTexture).name : "screen") + " depthMode=" + ((object)val.depthTextureMode/*cast due to constrained. prefix*/).ToString() + " actualPath=" + ((object)val.actualRenderingPath/*cast due to constrained. prefix*/).ToString() + " ppl=" + ((Object)(object)((Component)val).GetComponent<PostProcessLayer>() != (Object)null) + " pplAA=" + (((Object)(object)((Component)val).GetComponent<PostProcessLayer>() != (Object)null) ? ((object)((Component)val).GetComponent<PostProcessLayer>().antialiasingMode/*cast due to constrained. prefix*/).ToString() : "-") + " pplEnabled=" + (((Object)(object)((Component)val).GetComponent<PostProcessLayer>() != (Object)null) ? ((Behaviour)((Component)val).GetComponent<PostProcessLayer>()).enabled.ToString() : "-") + " pplLayer=" + (((Object)(object)((Component)val).GetComponent<PostProcessLayer>() != (Object)null) ? ((Component)val).GetComponent<PostProcessLayer>().volumeLayer.value.ToString("X8") : "-"));
		}
	}

	private static void DumpPlayerCameras(StringBuilder sb)
	{
		FpsActorController controller = LocalPlayer.controller;
		if ((Object)(object)controller == (Object)null)
		{
			sb.AppendLine("[RFOptGfx] playercam controller=null");
			return;
		}
		sb.AppendLine("[RFOptGfx] playercam controller=" + Path(((Component)controller).transform) + " active=" + ((Component)controller).gameObject.activeInHierarchy + " firstPerson=" + controller.firstPerson + " override=" + (controller.IsUsingOverrideCamera() ? "yes" : "no"));
		DumpCameraFull(sb, "fpCamera", controller.fpCamera);
		DumpCameraFull(sb, "viewmodel", controller.fpViewModelCamera);
		DumpCameraFull(sb, "tpCamera", controller.tpCamera);
		DumpComponents(sb, "vm", controller.fpViewModelCamera);
		DumpComponents(sb, "fp", controller.fpCamera);
		if ((Object)(object)controller.fpCamera != (Object)null && (Object)(object)controller.fpViewModelCamera != (Object)null)
		{
			sb.AppendLine("[RFOptGfx] playercam delta depth=" + (controller.fpViewModelCamera.depth - controller.fpCamera.depth) + " nearVM=" + controller.fpViewModelCamera.nearClipPlane.ToString("0.000") + " nearFP=" + controller.fpCamera.nearClipPlane.ToString("0.000") + " farVM=" + controller.fpViewModelCamera.farClipPlane.ToString("0") + " farFP=" + controller.fpCamera.farClipPlane.ToString("0") + " fovVM=" + controller.fpViewModelCamera.fieldOfView.ToString("0.0") + " fovFP=" + controller.fpCamera.fieldOfView.ToString("0.0") + " maskDiff=" + (~controller.fpViewModelCamera.cullingMask & controller.fpCamera.cullingMask).ToString("X8"));
			sb.AppendLine("[RFOptGfx] playercam vmMaskLayers=" + LayerNames(controller.fpViewModelCamera.cullingMask) + " fpMaskLayers=" + LayerNames(controller.fpCamera.cullingMask));
		}
		Transform val = (((Object)(object)controller.fpParent != (Object)null) ? controller.fpParent.weaponParent : null);
		sb.AppendLine("[RFOptGfx] playercam weaponParent=" + Path(val) + " layer=" + (((Object)(object)val != (Object)null) ? (((Component)val).gameObject.layer + "(" + LayerMask.LayerToName(((Component)val).gameObject.layer) + ")") : "-"));
		if ((Object)(object)val != (Object)null)
		{
			Renderer[] componentsInChildren = ((Component)val).GetComponentsInChildren<Renderer>(true);
			sb.AppendLine("[RFOptGfx] playercam weaponRenderers=" + componentsInChildren.Length);
			int num = 0;
			Renderer[] array = componentsInChildren;
			foreach (Renderer val2 in array)
			{
				if (!((Object)(object)val2 == (Object)null) && num++ < 12)
				{
					sb.AppendLine("[RFOptGfx] playercam rend " + Path(((Component)val2).transform) + " layer=" + ((Component)val2).gameObject.layer + "(" + LayerMask.LayerToName(((Component)val2).gameObject.layer) + ") enabled=" + val2.enabled + " active=" + ((Component)val2).gameObject.activeInHierarchy + " type=" + ((object)val2).GetType().Name + " shader=" + (((Object)(object)val2.sharedMaterial != (Object)null && (Object)(object)val2.sharedMaterial.shader != (Object)null) ? ((Object)val2.sharedMaterial.shader).name : "-"));
				}
			}
		}
		Weapon val3 = (((Object)(object)((ActorController)controller).actor != (Object)null) ? ((ActorController)controller).actor.activeWeapon : null);
		sb.AppendLine("[RFOptGfx] playercam activeWeapon=" + (((Object)(object)val3 != (Object)null) ? ((Object)val3).name : "null") + " enabled=" + (((Object)(object)val3 != (Object)null) ? ((Behaviour)val3).enabled.ToString() : "-") + " active=" + (((Object)(object)val3 != (Object)null) ? ((Component)val3).gameObject.activeInHierarchy.ToString() : "-") + " renderers=" + (((Object)(object)val3 != (Object)null) ? ((Component)val3).GetComponentsInChildren<Renderer>(true).Length : 0));
		PostProcessingManager instance = PostProcessingManager.instance;
		if ((Object)(object)instance != (Object)null)
		{
			Camera component = ((Component)instance).GetComponent<Camera>();
			DumpCameraFull(sb, "ppCamera", component);
			sb.AppendLine("[RFOptGfx] playercam main=" + (((Object)(object)GameManager.GetMainCamera() != (Object)null) ? Path(((Component)GameManager.GetMainCamera()).transform) : "null"));
		}
		Camera[] array2 = Resources.FindObjectsOfTypeAll<Camera>();
		int num2 = 0;
		Camera[] array3 = array2;
		foreach (Camera val4 in array3)
		{
			if (!((Object)(object)val4 == (Object)null))
			{
				Scene scene = ((Component)val4).gameObject.scene;
				if (scene.IsValid() && num2++ < 24)
				{
					DumpCameraFull(sb, "all", val4);
				}
			}
		}
	}

	private static void DumpCameraFull(StringBuilder sb, string label, Camera c)
	{
		if ((Object)(object)c == (Object)null)
		{
			sb.AppendLine("[RFOptGfx] playercam " + label + "=null");
			return;
		}
		PostProcessLayer component = ((Component)c).GetComponent<PostProcessLayer>();
		sb.AppendLine("[RFOptGfx] playercam " + label + " " + Path(((Component)c).transform) + " enabled=" + ((Behaviour)c).enabled + " active=" + ((Component)c).gameObject.activeInHierarchy + " layer=" + ((Component)c).gameObject.layer + "(" + LayerMask.LayerToName(((Component)c).gameObject.layer) + ") clear=" + ((object)c.clearFlags/*cast due to constrained. prefix*/).ToString() + " mask=0x" + c.cullingMask.ToString("X8") + " depth=" + c.depth.ToString("0.##") + " near=" + c.nearClipPlane.ToString("0.000") + " far=" + c.farClipPlane.ToString("0") + " fov=" + c.fieldOfView.ToString("0.0") + " hdr=" + c.allowHDR + " msaa=" + c.allowMSAA + " target=" + (((Object)(object)c.targetTexture != (Object)null) ? (((Object)c.targetTexture).name + "(" + ((Texture)c.targetTexture).width + "x" + ((Texture)c.targetTexture).height + ")") : "screen") + " dtex=" + ((object)c.depthTextureMode/*cast due to constrained. prefix*/).ToString() + " path=" + ((object)c.actualRenderingPath/*cast due to constrained. prefix*/).ToString() + " ppl=" + (((Object)(object)component != (Object)null) ? (component.volumeLayer.value.ToString("X8") + "/" + ((object)component.antialiasingMode/*cast due to constrained. prefix*/).ToString()) : "-"));
	}

	private static void DumpComponents(StringBuilder sb, string label, Camera c)
	{
		if ((Object)(object)c == (Object)null)
		{
			return;
		}
		List<string> list = new List<string>();
		Component[] components = ((Component)c).GetComponents<Component>();
		foreach (Component val in components)
		{
			if (!((Object)(object)val == (Object)null))
			{
				string text = ((object)val).GetType().Name;
				CopyCameraFov val2 = (CopyCameraFov)(object)((val is CopyCameraFov) ? val : null);
				if (val2 != null)
				{
					text = text + "(src=" + (((Object)(object)val2.fovTransform != (Object)null) ? (((Object)val2.fovTransform).name + ":" + val2.fovTransform.localScale.x.ToString("0.0")) : "-") + ")";
				}
				PostProcessLayer val3 = (PostProcessLayer)(object)((val is PostProcessLayer) ? val : null);
				if (val3 != null)
				{
					text = text + "(layer=" + val3.volumeLayer.value.ToString("X8") + ",aa=" + ((object)val3.antialiasingMode/*cast due to constrained. prefix*/).ToString() + ")";
				}
				list.Add(text);
			}
		}
		sb.AppendLine("[RFOptGfx] playercam comps " + label + "=" + string.Join(",", list));
	}

	private static string LayerNames(int mask)
	{
		List<string> list = new List<string>();
		for (int i = 0; i < 32; i++)
		{
			if ((mask & (1 << i)) != 0)
			{
				string text = LayerMask.LayerToName(i);
				list.Add(i + (string.IsNullOrEmpty(text) ? "" : (":" + text)));
				if (list.Count >= 12)
				{
					list.Add("...");
					break;
				}
			}
		}
		return string.Join(",", list);
	}

	private static void DumpPostProcessing(StringBuilder sb)
	{
		PostProcessingManager instance = PostProcessingManager.instance;
		if ((Object)(object)instance == (Object)null)
		{
			sb.AppendLine("[RFOptGfx] pp=null");
			return;
		}
		sb.AppendLine("[RFOptGfx] pp finalLayer=" + ((Object)(object)instance.finalLayer != (Object)null) + " aa=" + (((Object)(object)instance.finalLayer != (Object)null) ? ((object)instance.finalLayer.antialiasingMode/*cast due to constrained. prefix*/).ToString() : "-") + " volumeLayer=" + (((Object)(object)instance.finalLayer != (Object)null) ? instance.finalLayer.volumeLayer.value.ToString() : "-"));
		DumpProfile(sb, "ingame", instance.ingameProfile);
		DumpProfile(sb, "menu", instance.menuProfile);
		DumpProfile(sb, "ao", instance.aoProfile);
		DumpProfile(sb, "night", instance.nightVisionProfile);
		sb.AppendLine("[RFOptGfx] volumes ao=" + (((Object)(object)instance.aoVolume != (Object)null) ? ((Component)instance.aoVolume).gameObject.layer.ToString() : "-") + " global=" + (((Object)(object)instance.globalVolume != (Object)null) ? ((Component)instance.globalVolume).gameObject.layer.ToString() : "-") + " globalProfile=" + (((Object)(object)instance.globalVolume != (Object)null && (Object)(object)instance.globalVolume.profile != (Object)null) ? ((Object)instance.globalVolume.profile).name : "-"));
		if ((Object)(object)instance.aoVolume != (Object)null)
		{
			sb.AppendLine("[RFOptGfx] aoVolume enabled=" + ((Behaviour)instance.aoVolume).enabled + " active=" + ((Component)instance.aoVolume).gameObject.activeInHierarchy + " global=" + instance.aoVolume.isGlobal + " weight=" + instance.aoVolume.weight.ToString("0.00") + " priority=" + instance.aoVolume.priority.ToString("0.00") + " shared=" + (((Object)(object)instance.aoVolume.sharedProfile != (Object)null) ? ((Object)instance.aoVolume.sharedProfile).name : "-") + " profile=" + (((Object)(object)instance.aoVolume.profile != (Object)null) ? ((Object)instance.aoVolume.profile).name : "-"));
			DumpProfile(sb, "aoVolume", instance.aoVolume.profile);
			if ((Object)(object)instance.aoVolume.profile != (Object)null)
			{
				MotionBlur mb = instance.aoVolume.profile.GetSetting<MotionBlur>();
				if ((Object)(object)mb != (Object)null)
				{
					sb.AppendLine("[RFOptGfx] aoVolume mb active=" + ((PostProcessEffectSettings)mb).active + " enabled=" + ((((PostProcessEffectSettings)mb).enabled != null) ? ((ParameterOverride<bool>)(object)((PostProcessEffectSettings)mb).enabled).value.ToString() : "-") + " shutter=" + mb.shutterAngle.value.ToString("0.0") + " samples=" + mb.sampleCount.value);
				}
			}
		}
		DumpProfile(sb, "global", ((Object)(object)instance.globalVolume != (Object)null) ? instance.globalVolume.profile : null);
		try
		{
			Camera[] cameras = Camera.allCameras;
			for (int ci = 0; ci < cameras.Length; ci++)
			{
				Camera camera = cameras[ci];
				if ((Object)(object)camera == (Object)null || ((Object)camera).name != "Scenery Camera") continue;
				PostProcessLayer ppl = ((Component)camera).GetComponent<PostProcessLayer>();
				if ((Object)(object)ppl == (Object)null) continue;
				PostProcessBundle mbBundle = ppl.GetBundle<MotionBlur>();
				if (mbBundle != null)
				{
					MotionBlur mbSettings = mbBundle.settings as MotionBlur;
					sb.AppendLine("[RFOptGfx] sceneryBundle mb active=" + mbBundle.settings.active + " enabled=" + ((mbSettings != null && mbSettings.enabled != null) ? mbSettings.enabled.value.ToString() : "-") + " shutter=" + ((mbSettings != null && mbSettings.shutterAngle != null) ? mbSettings.shutterAngle.value.ToString("0.0") : "-") + " samples=" + ((mbSettings != null && mbSettings.sampleCount != null) ? mbSettings.sampleCount.value.ToString() : "-"));
				}
				List<PostProcessVolume> active = new List<PostProcessVolume>();
				PostProcessManager.instance.GetActiveVolumes(ppl, active, false, false);
				string names = "";
				for (int vi = 0; vi < active.Count; vi++)
				{
					PostProcessProfile p = active[vi].profile;
					names += (vi == 0 ? "" : ",") + ((Object)active[vi]).name + ":" + ((p != null) ? ((Object)p).name : "-");
				}
				sb.AppendLine("[RFOptGfx] sceneryVolumes=" + active.Count + " [" + names + "]");
			}
		}
		catch
		{
		}
		AmbientOcclusion val = (((Object)(object)instance.aoProfile != (Object)null) ? instance.aoProfile.GetSetting<AmbientOcclusion>() : null);
		if ((Object)(object)val != (Object)null)
		{
			sb.AppendLine("[RFOptGfx] ao active=" + ((PostProcessEffectSettings)val).active + " enabled=" + ((((PostProcessEffectSettings)val).enabled != null) ? ((ParameterOverride<bool>)(object)((PostProcessEffectSettings)val).enabled).value.ToString() : "-") + " mode=" + ((val.mode != null) ? ((object)((ParameterOverride<AmbientOcclusionMode>)(object)val.mode).value/*cast due to constrained. prefix*/).ToString() : "-") + " quality=" + ((val.quality != null) ? ((object)((ParameterOverride<AmbientOcclusionQuality>)(object)val.quality).value/*cast due to constrained. prefix*/).ToString() : "-") + " intensity=" + ((val.intensity != null) ? ((ParameterOverride<float>)(object)val.intensity).value.ToString("0.00") : "-"));
		}
		Bloom val2 = (((Object)(object)instance.ingameProfile != (Object)null) ? instance.ingameProfile.GetSetting<Bloom>() : null);
		if ((Object)(object)val2 != (Object)null)
		{
			sb.AppendLine("[RFOptGfx] bloom active=" + ((PostProcessEffectSettings)val2).active + " enabled=" + ((((PostProcessEffectSettings)val2).enabled != null) ? ((ParameterOverride<bool>)(object)((PostProcessEffectSettings)val2).enabled).value.ToString() : "-") + " fast=" + ((val2.fastMode != null) ? ((ParameterOverride<bool>)(object)val2.fastMode).value.ToString() : "-") + " softKnee=" + ((val2.softKnee != null) ? ((ParameterOverride<float>)(object)val2.softKnee).value.ToString("0.00") : "-"));
		}
		ColorGrading val3 = (((Object)(object)instance.ingameProfile != (Object)null) ? instance.ingameProfile.GetSetting<ColorGrading>() : null);
		if ((Object)(object)val3 != (Object)null)
		{
			sb.AppendLine("[RFOptGfx] cg active=" + ((PostProcessEffectSettings)val3).active + " enabled=" + ((((PostProcessEffectSettings)val3).enabled != null) ? ((ParameterOverride<bool>)(object)((PostProcessEffectSettings)val3).enabled).value.ToString() : "-") + " tonemapper=" + ((val3.tonemapper != null) ? ((object)((ParameterOverride<Tonemapper>)(object)val3.tonemapper).value/*cast due to constrained. prefix*/).ToString() : "-"));
		}
	}

	private static void DumpProfile(StringBuilder sb, string label, PostProcessProfile profile)
	{
		if ((Object)(object)profile == (Object)null)
		{
			sb.AppendLine("[RFOptGfx] pp " + label + "=null");
			return;
		}
		List<string> list = new List<string>();
		foreach (PostProcessEffectSettings setting in profile.settings)
		{
			if (!((Object)(object)setting == (Object)null))
			{
				list.Add(((object)setting).GetType().Name + (setting.active ? "" : "(off)"));
			}
		}
		sb.AppendLine("[RFOptGfx] pp " + label + "=" + ((Object)profile).name + " settings=" + string.Join(",", list));
	}

	private static void DumpTerrain(StringBuilder sb)
	{
		Terrain[] array = Object.FindObjectsOfType<Terrain>();
		sb.AppendLine("[RFOptGfx] terrains=" + array.Length);
		int num = Math.Min(array.Length, 8);
		for (int i = 0; i < num; i++)
		{
			Terrain val = array[i];
			sb.AppendLine("[RFOptGfx] terrain " + i + " " + Path(((Component)val).transform) + " pixelError=" + val.heightmapPixelError + " basemap=" + val.basemapDistance + " drawInstanced=" + val.drawInstanced + " detailDensity=" + val.detailObjectDensity + " detailDist=" + val.detailObjectDistance + " treeDist=" + val.treeDistance + " treeBillboard=" + val.treeBillboardDistance + " treeFade=" + val.treeCrossFadeLength + " treeFullLod=" + val.treeMaximumFullLODCount);
		}
	}

	private static void DumpShaders(StringBuilder sb)
	{
		string[] array = new string[9] { "Hidden/SunShafts", "Hidden/GlobalFog", "Hidden/ContrastEnhance", "Hidden/DepthOfField", "Hidden/CameraMotionBlur", "Hidden/VignetteAndChromaticAberration", "Hidden/Tonemapping", "Hidden/Bloom", "Hidden/SSAO" };
		foreach (string text in array)
		{
			Shader val = null;
			try
			{
				val = Shader.Find(text);
			}
			catch
			{
			}
			sb.AppendLine("[RFOptGfx] shader " + text + "=" + (((Object)(object)val != (Object)null) ? "FOUND" : "null"));
		}
	}

	private static string Path(Transform t)
	{
		if ((Object)(object)t == (Object)null)
		{
			return "null";
		}
		string text = ((Object)t).name;
		Transform parent = t.parent;
		int num = 0;
		while ((Object)(object)parent != (Object)null && num++ < 8)
		{
			text = ((Object)parent).name + "/" + text;
			parent = parent.parent;
		}
		return text;
	}

	private static string SafeProp(string name)
	{
		try
		{
			PropertyInfo property = typeof(SystemInfo).GetProperty(name, BindingFlags.Static | BindingFlags.Public);
			if (property == null)
			{
				return "?";
			}
			object value = property.GetValue(null, null);
			return (value == null) ? "?" : value.ToString();
		}
		catch
		{
			return "?";
		}
	}
}
