using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class RFOptPerf
{
	public const string Version = "2.6.11";

	private static bool initialized;

	private static int frames;

	private static float accum;

	private static readonly float[] samples = new float[8192];

	private static int sampleIndex;

	private static int sampleCount;

	private static long lastGc;

	private static int lastG0;

	private static int lastG1;

	private static int lastG2;

	private static float applyTimer;

	private static int camFrame = -1;

	private static Vector3 camPos;

	private static MethodInfo camMethod;

	private static bool camMethodInit;

	private static bool profileEnabled = true;

	private static bool cfgLod = true;

	private static float tgtLod = 1f;

	private static bool cfgShadow = true;

	private static float tgtShadow = 120f;

	private static bool cfgCascades = true;

	private static int tgtCascades = 2;

	private static bool cfgLights;

	private static int tgtLights = 4;

	private static bool cfgShadowRes;

	private static int tgtShadowRes = 2;

	private static bool cfgShadows;

	private static int tgtShadows = 2;

	private static bool cfgFixedDt;

	private static float tgtFixedDt = 0.02f;

	private static bool cfgLogFps = true;

	private static bool cfgAiSightSkip = true;

	private static bool cfgAiFovSkip = true;

	private static bool cfgAiSightAudit;

	private static float cfgAiSightMargin = 1f;

	private static int cfgAiSightSamples = 2;

	private static float cfgAiTurnSpeed = 90f;

	private static bool cfgAiRecoil = true;

	private static float cfgAiRecoilScale = 1f;

	private static bool cfgRecoilTune = true;

	private static bool cfgRecoilTuneAi;

	private static float cfgRecoilImpulse = 1f;

	private static float cfgRecoilSpring = 2f;

	private static float cfgRecoilDamp = 1.4f;

	private static float cfgRecoilKickSpeed = 1.4f;

	private static float cfgSpreadGrow = 2.5f;

	private static float cfgSpreadRecover = 3f;

	private static float cfgSpreadStay = 0.5f;

	private static bool cfgAimCurve = true;

	private static float cfgAimCurveStrength = 1f;

	private static bool cfgAimModelCurve = true;

	private static bool cfgDebugHooks = true;

	private static bool cfgGfxDiag;

	public static bool ProfileEnabled => profileEnabled;

	public static Vector3 CameraPosition
	{
		get
		{
			if (camFrame != Time.frameCount)
			{
				camFrame = Time.frameCount;
				try
				{
					if (!camMethodInit)
					{
						camMethodInit = true;
						Type type = Type.GetType("GameManager, Assembly-CSharp");
						camMethod = ((type != null) ? type.GetMethod("GetPlayerCameraPosition", BindingFlags.Static | BindingFlags.Public) : null);
					}
					if (camMethod != null)
					{
						camPos = (Vector3)camMethod.Invoke(null, null);
					}
					else
					{
						Camera main = Camera.main;
						camPos = (((Object)(object)main != (Object)null) ? ((Component)main).transform.position : Vector3.zero);
					}
				}
				catch
				{
					Camera main2 = Camera.main;
					camPos = (((Object)(object)main2 != (Object)null) ? ((Component)main2).transform.position : Vector3.zero);
				}
			}
			return camPos;
		}
	}

	public static float GetDistanceSqToCamera(Vector3 position)
	{
		Vector3 val = position - CameraPosition;
		return val.sqrMagnitude;
	}

	public static void Tick()
	{
		try
		{
			if (!initialized)
			{
				Init();
			}
			float unscaledDeltaTime = Time.unscaledDeltaTime;
			if (unscaledDeltaTime <= 0f)
			{
				return;
			}
			frames++;
			accum += unscaledDeltaTime;
			if (cfgLogFps)
			{
				samples[sampleIndex] = unscaledDeltaTime;
				sampleIndex = (sampleIndex + 1) % samples.Length;
				if (sampleCount < samples.Length)
				{
					sampleCount++;
				}
			}
			applyTimer += unscaledDeltaTime;
			if (applyTimer >= 5f)
			{
				applyTimer = 0f;
				ApplyProfile(forceLog: false);
			}
			if (cfgGfxDiag)
			{
				RFOptGfxDiag.Tick();
			}
			RFOptAiRecoil.Tick();
			RFOptAiStats.Tick();
			RFOptRecoilTuning.Tick();
			RFOptGraphics.Tick();
			RFOptVideoMenu.Tick();
			if (cfgLogFps && accum >= 5f)
			{
				Scene activeScene = SceneManager.GetActiveScene();
				LogInterval(activeScene.name);
				frames = 0;
				accum = 0f;
				sampleIndex = 0;
				sampleCount = 0;
			}
			else if (!cfgLogFps)
			{
				frames = 0;
				accum = 0f;
				sampleIndex = 0;
				sampleCount = 0;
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

	private static void LogInterval(string scene)
	{
		int num = sampleCount;
		if (num > 0)
		{
			float[] array = new float[num];
			Array.Copy(samples, array, num);
			Array.Sort(array);
			double num2 = 0.0;
			for (int i = 0; i < num; i++)
			{
				num2 += (double)array[i];
			}
			float num3 = array[Math.Min(num - 1, (int)((double)num * 0.99))];
			float num4 = array[Math.Min(num - 1, (int)((double)num * 0.95))];
			long totalMemory = GC.GetTotalMemory(forceFullCollection: false);
			int num5 = GC.CollectionCount(0);
			int num6 = GC.CollectionCount(1);
			int num7 = GC.CollectionCount(2);
			Debug.Log((object)string.Format(CultureInfo.InvariantCulture, "[RFOpt] fps={0:0.0} p1={1:0.0} p5={2:0.0} worst={3:0.0} frames={4} actors={5} gcKBps={6:0.0} gc={7}/{8}/{9} sd={10:0} lod={11:0.00} scene={12} {13} hooks={14}", (float)num / (float)num2, 1f / num3, 1f / num4, 1f / array[num - 1], frames, GetActorCount(), (float)(totalMemory - lastGc) / 1024f / accum, num5 - lastG0, num6 - lastG1, num7 - lastG2, QualitySettings.shadowDistance, QualitySettings.lodBias, scene, RFOptAiGate.StatsString(), (profileEnabled && cfgDebugHooks) ? "on" : "off"));
			RFOptAiGate.ResetStats();
			lastGc = totalMemory;
			lastG0 = num5;
			lastG1 = num6;
			lastG2 = num7;
		}
	}

	private static int GetActorCount()
	{
		try
		{
			Type type = Type.GetType("ActorManager, Assembly-CSharp");
			if (type == null)
			{
				return -1;
			}
			object obj = type.GetField("instance", BindingFlags.Static | BindingFlags.Public)?.GetValue(null);
			if (obj == null)
			{
				return -1;
			}
			return (type.GetField("actors", BindingFlags.Instance | BindingFlags.Public)?.GetValue(obj) is ICollection collection) ? collection.Count : (-1);
		}
		catch
		{
			return -1;
		}
	}

	private static void Init()
	{
		initialized = true;
		lastGc = GC.GetTotalMemory(forceFullCollection: false);
		lastG0 = GC.CollectionCount(0);
		lastG1 = GC.CollectionCount(1);
		lastG2 = GC.CollectionCount(2);
		LoadConfig();
		ApplyAiConfig();
		RFOptGraphics.Initialize(profileEnabled);
		Debug.Log((object)string.Format(CultureInfo.InvariantCulture, "[RFOpt] init version={0} quality={1} shadowDist={2:0.0} lodBias={3:0.00} pixelLights={4} shadows={5} shadowRes={6} cascades={7} aa={8} vsync={9} screen={10}x{11} profile={12} aiSightSkip={13} aiFovSkip={14} aiSightMargin={15:0.0} aiSightAudit={16} aiSightSamples={17} aiTurn={18:0} debugHooks={19}", Version, QualitySettings.GetQualityLevel(), QualitySettings.shadowDistance, QualitySettings.lodBias, QualitySettings.pixelLightCount, QualitySettings.shadows, QualitySettings.shadowResolution, QualitySettings.shadowCascades, QualitySettings.antiAliasing, QualitySettings.vSyncCount, Screen.width, Screen.height, profileEnabled ? 1 : 0, cfgAiSightSkip ? 1 : 0, cfgAiFovSkip ? 1 : 0, cfgAiSightMargin, cfgAiSightAudit ? 1 : 0, cfgAiSightSamples, cfgAiTurnSpeed, cfgDebugHooks ? 1 : 0));
		ApplyProfile(forceLog: true);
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

	private static float ParseFloat(string v, float fallback)
	{
		if (!float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return fallback;
		}
		return result;
	}

	private static int ParseInt(string v, int fallback)
	{
		if (!int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return fallback;
		}
		return result;
	}

	private static void LoadConfig()
	{
		string text = ConfigPath();
		if (text != null && File.Exists(text))
		{
			try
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
						string v = text2.Substring(num + 1).Trim();
						switch (text3)
						{
						case "enabled":
							profileEnabled = ParseBool(v, profileEnabled);
							break;
						case "lodbias":
							tgtLod = ParseFloat(v, tgtLod);
							cfgLod = true;
							break;
						case "shadowdistance":
							tgtShadow = ParseFloat(v, tgtShadow);
							cfgShadow = true;
							break;
						case "shadowcascades":
							tgtCascades = ParseInt(v, tgtCascades);
							cfgCascades = true;
							break;
						case "pixellightcount":
							tgtLights = ParseInt(v, tgtLights);
							cfgLights = true;
							break;
						case "shadowresolution":
							tgtShadowRes = ParseInt(v, tgtShadowRes);
							cfgShadowRes = true;
							break;
						case "shadows":
							tgtShadows = ParseInt(v, tgtShadows);
							cfgShadows = true;
							break;
						case "fixeddeltatime":
							tgtFixedDt = ParseFloat(v, tgtFixedDt);
							cfgFixedDt = true;
							break;
						case "logfps":
							cfgLogFps = ParseBool(v, cfgLogFps);
							break;
						case "aisightskip":
							cfgAiSightSkip = ParseBool(v, cfgAiSightSkip);
							break;
						case "aifovskip":
							cfgAiFovSkip = ParseBool(v, cfgAiFovSkip);
							break;
						case "aisightmargin":
							cfgAiSightMargin = ParseFloat(v, cfgAiSightMargin);
							break;
						case "aisightaudit":
							cfgAiSightAudit = ParseBool(v, cfgAiSightAudit);
							break;
						case "aisightsamples":
							cfgAiSightSamples = ParseInt(v, cfgAiSightSamples);
							break;
						case "aiturnspeed":
							cfgAiTurnSpeed = ParseFloat(v, cfgAiTurnSpeed);
							break;
						case "airecoil":
							cfgAiRecoil = ParseBool(v, cfgAiRecoil);
							break;
						case "airecoilscale":
							cfgAiRecoilScale = ParseFloat(v, cfgAiRecoilScale);
							break;
						case "recoiltune":
							cfgRecoilTune = ParseBool(v, cfgRecoilTune);
							break;
						case "recoiltuneai":
							cfgRecoilTuneAi = ParseBool(v, cfgRecoilTuneAi);
							break;
						case "recoilimpulse":
							cfgRecoilImpulse = ParseFloat(v, cfgRecoilImpulse);
							break;
						case "recoilspring":
							cfgRecoilSpring = ParseFloat(v, cfgRecoilSpring);
							break;
						case "recoildamp":
							cfgRecoilDamp = ParseFloat(v, cfgRecoilDamp);
							break;
						case "recoilkickspeed":
							cfgRecoilKickSpeed = ParseFloat(v, cfgRecoilKickSpeed);
							break;
						case "spreadgrow":
							cfgSpreadGrow = ParseFloat(v, cfgSpreadGrow);
							break;
						case "spreadrecover":
							cfgSpreadRecover = ParseFloat(v, cfgSpreadRecover);
							break;
						case "spreadstay":
							cfgSpreadStay = ParseFloat(v, cfgSpreadStay);
							break;
						case "aimcurve":
							cfgAimCurve = ParseBool(v, cfgAimCurve);
							break;
						case "aimcurvestrength":
							cfgAimCurveStrength = ParseFloat(v, cfgAimCurveStrength);
							break;
						case "aimmodelcurve":
							cfgAimModelCurve = ParseBool(v, cfgAimModelCurve);
							break;
						case "debughooks":
							cfgDebugHooks = ParseBool(v, cfgDebugHooks);
							break;
						case "graphicsdiag":
							cfgGfxDiag = ParseBool(v, cfgGfxDiag);
							break;
						}
					}
				}
			}
			catch
			{
			}
		}
		string environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SHADOWDIST");
		if (environmentVariable != null)
		{
			tgtShadow = ParseFloat(environmentVariable, tgtShadow);
			cfgShadow = true;
			profileEnabled = true;
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_LODBIAS");
		if (environmentVariable != null)
		{
			tgtLod = ParseFloat(environmentVariable, tgtLod);
			cfgLod = true;
			profileEnabled = true;
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_CASCADES");
		if (environmentVariable != null)
		{
			tgtCascades = ParseInt(environmentVariable, tgtCascades);
			cfgCascades = true;
			profileEnabled = true;
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_LIGHTS");
		if (environmentVariable != null)
		{
			tgtLights = ParseInt(environmentVariable, tgtLights);
			cfgLights = true;
			profileEnabled = true;
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SHADOWRES");
		if (environmentVariable != null)
		{
			tgtShadowRes = ParseInt(environmentVariable, tgtShadowRes);
			cfgShadowRes = true;
			profileEnabled = true;
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SHADOWS");
		if (environmentVariable != null)
		{
			tgtShadows = ParseInt(environmentVariable, tgtShadows);
			cfgShadows = true;
			profileEnabled = true;
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_FIXEDDT");
		if (environmentVariable != null)
		{
			tgtFixedDt = ParseFloat(environmentVariable, tgtFixedDt);
			cfgFixedDt = true;
			profileEnabled = true;
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SIGHTSKIP");
		if (environmentVariable != null)
		{
			cfgAiSightSkip = ParseBool(environmentVariable, cfgAiSightSkip);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_FOVSKIP");
		if (environmentVariable != null)
		{
			cfgAiFovSkip = ParseBool(environmentVariable, cfgAiFovSkip);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SIGHTMARGIN");
		if (environmentVariable != null)
		{
			cfgAiSightMargin = ParseFloat(environmentVariable, cfgAiSightMargin);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SIGHTAUDIT");
		if (environmentVariable != null)
		{
			cfgAiSightAudit = ParseBool(environmentVariable, cfgAiSightAudit);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SIGHTSAMPLES");
		if (environmentVariable != null)
		{
			cfgAiSightSamples = ParseInt(environmentVariable, cfgAiSightSamples);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AITURN");
		if (environmentVariable != null)
		{
			cfgAiTurnSpeed = ParseFloat(environmentVariable, cfgAiTurnSpeed);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AIRECOIL");
		if (environmentVariable != null)
		{
			cfgAiRecoil = ParseBool(environmentVariable, cfgAiRecoil);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AIRECOILSCALE");
		if (environmentVariable != null)
		{
			cfgAiRecoilScale = ParseFloat(environmentVariable, cfgAiRecoilScale);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_RECOILTUNE");
		if (environmentVariable != null)
		{
			cfgRecoilTune = ParseBool(environmentVariable, cfgRecoilTune);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_RECOILTUNEAI");
		if (environmentVariable != null)
		{
			cfgRecoilTuneAi = ParseBool(environmentVariable, cfgRecoilTuneAi);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_RECOILIMPULSE");
		if (environmentVariable != null)
		{
			cfgRecoilImpulse = ParseFloat(environmentVariable, cfgRecoilImpulse);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_RECOILSPRING");
		if (environmentVariable != null)
		{
			cfgRecoilSpring = ParseFloat(environmentVariable, cfgRecoilSpring);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_RECOILDAMP");
		if (environmentVariable != null)
		{
			cfgRecoilDamp = ParseFloat(environmentVariable, cfgRecoilDamp);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_RECOILKICKSPEED");
		if (environmentVariable != null)
		{
			cfgRecoilKickSpeed = ParseFloat(environmentVariable, cfgRecoilKickSpeed);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SPREADGROW");
		if (environmentVariable != null)
		{
			cfgSpreadGrow = ParseFloat(environmentVariable, cfgSpreadGrow);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SPREADRECOVER");
		if (environmentVariable != null)
		{
			cfgSpreadRecover = ParseFloat(environmentVariable, cfgSpreadRecover);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_SPREADSTAY");
		if (environmentVariable != null)
		{
			cfgSpreadStay = ParseFloat(environmentVariable, cfgSpreadStay);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AIMCURVE");
		if (environmentVariable != null)
		{
			cfgAimCurve = ParseBool(environmentVariable, cfgAimCurve);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AIMCURVESTRENGTH");
		if (environmentVariable != null)
		{
			cfgAimCurveStrength = ParseFloat(environmentVariable, cfgAimCurveStrength);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_AIMMODELCURVE");
		if (environmentVariable != null)
		{
			cfgAimModelCurve = ParseBool(environmentVariable, cfgAimModelCurve);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_DEBUGHOOKS");
		if (environmentVariable != null)
		{
			cfgDebugHooks = ParseBool(environmentVariable, cfgDebugHooks);
		}
		environmentVariable = Environment.GetEnvironmentVariable("RFOPT_GFXDIAG");
		if (environmentVariable != null)
		{
			cfgGfxDiag = ParseBool(environmentVariable, cfgGfxDiag);
		}
	}

	private static void ApplyAiConfig()
	{
		RFOptAiGate.Configure(profileEnabled && cfgAiSightSkip, profileEnabled && cfgAiFovSkip, profileEnabled && cfgAiSightAudit, cfgAiSightMargin, cfgAiSightSamples);
		RFOptAiTuning.Configure(profileEnabled && cfgAiTurnSpeed > 0.01f, cfgAiTurnSpeed);
		RFOptAiRecoil.Configure(profileEnabled && cfgAiRecoil, cfgAiRecoilScale);
		RFOptRecoilTuning.Configure(profileEnabled && cfgRecoilTune, cfgRecoilTuneAi, cfgRecoilImpulse, cfgRecoilSpring, cfgRecoilDamp, cfgRecoilKickSpeed, cfgSpreadGrow, cfgSpreadRecover, cfgSpreadStay);
		RFOptAimCurve.Configure(profileEnabled && cfgAimCurve, cfgAimCurveStrength, cfgAimModelCurve);
		RFOptHooks.Configure(profileEnabled && cfgDebugHooks);
	}

	private static void ApplyProfile(bool forceLog)
	{
		ApplyAiConfig();
		if (!profileEnabled)
		{
			return;
		}
		bool flag = false;
		if (!RFOptGraphics.OwnsCoreQuality)
		{
			if (cfgLod && Math.Abs(QualitySettings.lodBias - tgtLod) > 0.001f)
			{
				QualitySettings.lodBias = tgtLod;
				flag = true;
			}
			if (cfgShadow && Math.Abs(QualitySettings.shadowDistance - tgtShadow) > 0.01f)
			{
				QualitySettings.shadowDistance = tgtShadow;
				flag = true;
			}
			if (cfgCascades && QualitySettings.shadowCascades != tgtCascades)
			{
				QualitySettings.shadowCascades = tgtCascades;
				flag = true;
			}
		}
		if (cfgLights && QualitySettings.pixelLightCount != tgtLights)
		{
			QualitySettings.pixelLightCount = tgtLights;
			flag = true;
		}
		if (!RFOptGraphics.OwnsCoreQuality && cfgShadowRes && (int)QualitySettings.shadowResolution != tgtShadowRes)
		{
			QualitySettings.shadowResolution = (ShadowResolution)tgtShadowRes;
			flag = true;
		}
		if (!RFOptGraphics.OwnsCoreQuality && cfgShadows && (int)QualitySettings.shadows != tgtShadows)
		{
			QualitySettings.shadows = (ShadowQuality)tgtShadows;
			flag = true;
		}
		if (cfgFixedDt && Math.Abs(Time.fixedDeltaTime - tgtFixedDt) > 0.0001f)
		{
			Time.fixedDeltaTime = tgtFixedDt;
			flag = true;
		}
		if (flag | forceLog)
		{
			Debug.Log((object)string.Format(CultureInfo.InvariantCulture, "[RFOpt] profile applied lod={0:0.00} shadow={1:0} cascades={2}", QualitySettings.lodBias, QualitySettings.shadowDistance, QualitySettings.shadowCascades));
		}
	}
}
