using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Camera))]
public class RFOptSSAO : MonoBehaviour
{
	public static bool Suppress;

	public static int DebugPass = -1;

	public float Radius = 0.5f;

	public float Intensity = 1.8f;

	public float Attenuation = 1f;

	public float MinZ = 0.002f;

	public int SampleCount = 2;

	public int Blur = 2;

	public int Downsampling = 1;

	public float FadeDistance = 50f;

	public float DebugFov;

	public float DebugHalfHeight;

	private Shader ssaoShader;

	private Material material;

	private Material nativeMaterial;

	private Texture2D noise;

	private DepthTextureMode addedDepthFlags;

	private Camera auxCam;

	private RenderTexture auxRT;

	private bool auxTried;

	private bool usingCustom;

	private bool failed;

	private bool loggedRender;

	private bool dumped;

	private bool debugAux;

	private bool useAuxDn;

	private Renderer[] skyHiders;

	private bool[] skyStates;

	private string skyScene;

	private static bool skyLogged;

	private static bool missingLogged;

	private bool terrainDnOn;

	private CommandBuffer terrainDnBuffer;

	public float ContactStrength = 0.7f;

	public float NearRadius;

	public float VmKernel;

	private static readonly Vector2[] ProbeUvs = new Vector2[6]
	{
		new Vector2(0.5f, 0.95f),
		new Vector2(0.9f, 0.9f),
		new Vector2(0.5f, 0.75f),
		new Vector2(0.5f, 0.5f),
		new Vector2(0.2f, 0.3f),
		new Vector2(0.5f, 0.1f)
	};

	public bool Failed => failed;

	public void SetTerrainDn(bool on)
	{
		if (on == terrainDnOn)
		{
			return;
		}
		terrainDnOn = on;
		Camera component = ((Component)this).GetComponent<Camera>();
		if (on)
		{
			if (!((Object)(object)component == (Object)null))
			{
				terrainDnBuffer = RFOptTerrainDn.CreateBuffer();
				if (terrainDnBuffer != null)
				{
					component.AddCommandBuffer((CameraEvent)3, terrainDnBuffer);
					Debug.Log((object)("[RFOpt] terrain dn attached cam=" + ((Object)component).name));
				}
			}
			return;
		}
		if ((Object)(object)component != (Object)null && terrainDnBuffer != null)
		{
			try
			{
				component.RemoveCommandBuffer((CameraEvent)3, terrainDnBuffer);
			}
			catch
			{
			}
		}
		if (terrainDnBuffer != null)
		{
			terrainDnBuffer.Release();
			terrainDnBuffer = null;
		}
	}

	public void RequestDump()
	{
		dumped = false;
	}

	public void Configure(float radius, float intensity, int samples, int blur, int downsampling)
	{
		Radius = Mathf.Clamp(radius, 0.01f, 1f);
		Intensity = Mathf.Clamp(intensity, 0.1f, 4f);
		SampleCount = Mathf.Clamp(samples, 0, 2);
		Blur = Mathf.Clamp(blur, 0, 4);
		Downsampling = Mathf.Clamp(downsampling, 1, 6);
	}

	private void OnEnable()
	{
		try
		{
			debugAux = Environment.GetEnvironmentVariable("RFOPT_AODEBUG") == "1";
		}
		catch
		{
		}
		try
		{
			useAuxDn = Environment.GetEnvironmentVariable("RFOPT_AOAUX") == "1";
		}
		catch
		{
		}
		try
		{
			Camera component = ((Component)this).GetComponent<Camera>();
			if ((Object)(object)component != (Object)null)
			{
				DepthTextureMode val = (DepthTextureMode)((int)component.depthTextureMode | 1 | 2);
				addedDepthFlags = (DepthTextureMode)(val & ~component.depthTextureMode);
				component.depthTextureMode = val;
			}
		}
		catch (Exception e)
		{
			LogFailure(e);
		}
	}

	private static void SyncAuxCamera(Camera aux, Camera cam)
	{
		if (!((Object)(object)aux == (Object)null) && !((Object)(object)cam == (Object)null))
		{
			aux.rect = cam.rect;
			aux.orthographic = cam.orthographic;
			aux.orthographicSize = cam.orthographicSize;
			aux.nearClipPlane = cam.nearClipPlane;
			aux.farClipPlane = cam.farClipPlane;
			aux.fieldOfView = cam.fieldOfView;
			aux.aspect = cam.aspect;
			aux.projectionMatrix = cam.projectionMatrix;
		}
	}

	private static void ProbeAux(RenderTexture rt, float far)
	{
		if ((Object)(object)rt == (Object)null)
		{
			return;
		}
		RenderTexture active = RenderTexture.active;
		Texture2D val = null;
		try
		{
			RenderTexture.active = rt;
			val = new Texture2D(1, 1, (TextureFormat)5, false);
			StringBuilder stringBuilder = new StringBuilder("[RFOpt] auxprobe");
			for (int i = 0; i < ProbeUvs.Length; i++)
			{
				int num = Mathf.Clamp((int)(ProbeUvs[i].x * (float)(((Texture)rt).width - 1)), 0, ((Texture)rt).width - 1);
				int num2 = Mathf.Clamp((int)(ProbeUvs[i].y * (float)(((Texture)rt).height - 1)), 0, ((Texture)rt).height - 1);
				val.ReadPixels(new Rect((float)num, (float)num2, 1f, 1f), 0, 0);
				Color pixel = val.GetPixel(0, 0);
				float num3 = (pixel.b + pixel.a / 255f) * far;
				stringBuilder.Append(" | " + ProbeUvs[i].x.ToString("0.00") + "," + ProbeUvs[i].y.ToString("0.00") + " rgba=" + pixel.r.ToString("0.00") + "/" + pixel.g.ToString("0.00") + "/" + pixel.b.ToString("0.00") + "/" + pixel.a.ToString("0.00") + " eye=" + num3.ToString("0.0"));
			}
			Debug.Log((object)stringBuilder.ToString());
		}
		catch
		{
		}
		finally
		{
			RenderTexture.active = active;
			if ((Object)(object)val != (Object)null)
			{
				Object.Destroy((Object)(object)val);
			}
		}
	}

	private void OnDisable()
	{
		try
		{
			SetTerrainDn(on: false);
		}
		catch
		{
		}
		ReleaseAux();
		try
		{
			Camera component = ((Component)this).GetComponent<Camera>();
			if ((Object)(object)component != (Object)null && (int)addedDepthFlags != 0)
			{
				component.depthTextureMode &= ~addedDepthFlags;
			}
		}
		catch
		{
		}
		addedDepthFlags = (DepthTextureMode)0;
		if ((Object)(object)material != (Object)null)
		{
			Object.Destroy((Object)(object)material);
			material = null;
		}
		if ((Object)(object)nativeMaterial != (Object)null)
		{
			Object.Destroy((Object)(object)nativeMaterial);
			nativeMaterial = null;
		}
		if ((Object)(object)noise != (Object)null)
		{
			Object.Destroy((Object)(object)noise);
			noise = null;
		}
	}

	private void EnsureAux()
	{
		if (auxTried)
		{
			return;
		}
		auxTried = true;
		try
		{
			Camera component = ((Component)this).GetComponent<Camera>();
			if (!((Object)(object)component == (Object)null))
			{
				Shader val = Shader.Find("Hidden/Internal-DepthNormalsTexture");
				if ((Object)(object)val == (Object)null)
				{
					Debug.Log((object)"[RFOpt] internal depth-normals shader missing");
					return;
				}
				int num = Mathf.Max(1, component.pixelWidth / 2);
				int num2 = Mathf.Max(1, component.pixelHeight / 2);
				RenderTexture val2 = new RenderTexture(num, num2, 24, (RenderTextureFormat)0);
				((Object)val2).hideFlags = (HideFlags)61;
				val2.Create();
				GameObject val3 = new GameObject("RFOpt AO Depth")
				{
					hideFlags = (HideFlags)61
				};
				val3.transform.SetParent(((Component)component).transform, false);
				Camera val4 = val3.AddComponent<Camera>();
				val4.CopyFrom(component);
				((Behaviour)val4).enabled = false;
				val4.targetTexture = val2;
				val4.clearFlags = (CameraClearFlags)2;
				val4.backgroundColor = Color.black;
				val4.allowHDR = false;
				val4.allowMSAA = false;
				val4.depthTextureMode = (DepthTextureMode)0;
				val4.cullingMask = component.cullingMask;
				val4.SetReplacementShader(val, "RenderType");
				auxCam = val4;
				auxRT = val2;
				Debug.Log((object)("[RFOpt] ao depth camera ready cam=" + ((Object)component).name + " " + num + "x" + num2));
			}
		}
		catch (Exception ex)
		{
			Debug.Log((object)("[RFOpt] ao depth camera failed " + ex.GetType().Name));
		}
	}

	private void ReleaseAux()
	{
		try
		{
			if ((Object)(object)auxCam != (Object)null)
			{
				Object.Destroy((Object)(object)((Component)auxCam).gameObject);
			}
		}
		catch
		{
		}
		auxCam = null;
		try
		{
			if ((Object)(object)auxRT != (Object)null)
			{
				auxRT.Release();
				Object.Destroy((Object)(object)auxRT);
			}
		}
		catch
		{
		}
		auxRT = null;
		auxTried = false;
		usingCustom = false;
		skyHiders = null;
		skyStates = null;
		skyScene = null;
	}

	private static bool IsSkyRenderer(Renderer r)
	{
		if (((Object)((Component)r).gameObject).name.IndexOf("sky", StringComparison.OrdinalIgnoreCase) >= 0)
		{
			return true;
		}
		Material[] sharedMaterials = r.sharedMaterials;
		if (sharedMaterials != null)
		{
			foreach (Material val in sharedMaterials)
			{
				if (!((Object)(object)val == (Object)null))
				{
					if ((Object)(object)val.shader != (Object)null && ((Object)val.shader).name.IndexOf("sky", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						return true;
					}
					if (!string.IsNullOrEmpty(((Object)val).name) && ((Object)val).name.IndexOf("sky", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						return true;
					}
				}
			}
		}
		return false;
	}

	private void RefreshSkyHiders()
	{
		try
		{
			Scene activeScene = SceneManager.GetActiveScene();
			string name = activeScene.name;
			bool flag = skyHiders != null && name == skyScene;
			if (flag)
			{
				for (int i = 0; i < skyHiders.Length; i++)
				{
					if ((Object)(object)skyHiders[i] == (Object)null)
					{
						flag = false;
						break;
					}
				}
			}
			if (flag)
			{
				return;
			}
			skyScene = name;
			Renderer[] array = Object.FindObjectsOfType<Renderer>();
			List<Renderer> list = new List<Renderer>();
			foreach (Renderer val in array)
			{
				if ((Object)(object)val != (Object)null && IsSkyRenderer(val))
				{
					list.Add(val);
				}
			}
			skyHiders = list.ToArray();
			skyStates = new bool[skyHiders.Length];
			if (!skyLogged)
			{
				skyLogged = true;
				string text = "";
				for (int k = 0; k < skyHiders.Length && k < 6; k++)
				{
					text = text + " " + ((Object)((Component)skyHiders[k]).gameObject).name;
				}
				Debug.Log((object)("[RFOpt] ao sky hide n=" + skyHiders.Length + text));
			}
		}
		catch
		{
		}
	}

	private void SetSkyHidden(bool hidden)
	{
		if (skyHiders == null || skyStates == null)
		{
			return;
		}
		for (int i = 0; i < skyHiders.Length; i++)
		{
			Renderer val = skyHiders[i];
			if ((Object)(object)val == (Object)null)
			{
				continue;
			}
			if (hidden)
			{
				skyStates[i] = val.enabled;
				if (skyStates[i])
				{
					val.enabled = false;
				}
			}
			else
			{
				val.enabled = skyStates[i];
			}
		}
	}

	[ImageEffectOpaque]
	private void OnRenderImage(RenderTexture source, RenderTexture destination)
	{
		if (Suppress)
		{
			Graphics.Blit((Texture)(object)source, destination);
			return;
		}
		if (failed || !EnsureMaterial())
		{
			Graphics.Blit((Texture)(object)source, destination);
			return;
		}
		if (DebugPass >= 0)
		{
			Graphics.Blit((Texture)(object)source, destination, material, DebugPass);
			return;
		}
		try
		{
			Camera component = ((Component)this).GetComponent<Camera>();
			if (!loggedRender)
			{
				loggedRender = true;
				Texture val = null;
				Texture val2 = null;
				try
				{
					val = Shader.GetGlobalTexture("_CameraDepthTexture");
				}
				catch
				{
				}
				try
				{
					val2 = Shader.GetGlobalTexture("_CameraDepthNormalsTexture");
				}
				catch
				{
				}
				Debug.Log((object)("[RFOpt] ssao render cam=" + (((Object)(object)component != (Object)null) ? ((Object)component).name : "-") + " depth=" + (((Object)(object)component != (Object)null) ? ((object)component.depthTextureMode/*cast due to constrained. prefix*/).ToString() : "-") + " src=" + ((Texture)source).width + "x" + ((Texture)source).height + " depthTex=" + ((Object)(object)val != (Object)null) + " dnTex=" + ((Object)(object)val2 != (Object)null) + (((Object)(object)component != (Object)null) ? (" clear=" + ((object)component.clearFlags/*cast due to constrained. prefix*/).ToString() + " mask=" + component.cullingMask + " target=" + ((Object)(object)component.targetTexture != (Object)null) + " rect=" + ((object)component.rect/*cast due to constrained. prefix*/).ToString()) : "")));
			}
			int num = Mathf.Clamp(Downsampling, 1, 6);
			float num2 = Mathf.Clamp(Radius, 0.01f, 1f);
			float num3 = Mathf.Clamp(MinZ, 1E-05f, 0.5f);
			float num4 = Mathf.Clamp(Intensity, 0.1f, 4f);
			float num5 = Mathf.Clamp(Attenuation, 0.2f, 2f);
			int num6 = Mathf.Clamp(Blur, 0, 4);
			int num7 = Mathf.Clamp(SampleCount, 0, 2);
			RenderTexture val3 = RenderTexture.GetTemporary(Mathf.Max(1, ((Texture)source).width / num), Mathf.Max(1, ((Texture)source).height / num), 0);
			Material val4;
			if (usingCustom && (Object)(object)auxCam != (Object)null)
			{
				val4 = material;
			}
			else
			{
				val4 = (((Object)(object)nativeMaterial != (Object)null) ? nativeMaterial : material);
			}
			float num8 = (((Object)(object)component != (Object)null) ? component.fieldOfView : 60f);
			float num9 = (((Object)(object)component != (Object)null) ? component.farClipPlane : 1000f);
			float num10 = (((Object)(object)component != (Object)null) ? component.aspect : 1.777f);
			float num11 = Mathf.Tan(num8 * ((float)Math.PI / 180f) * 0.5f) * num9;
			float num12 = num11 * num10;
			if ((Object)(object)component != (Object)null)
			{
				Matrix4x4 projectionMatrix = component.projectionMatrix;
				if (projectionMatrix.m00 > 0.0001f && projectionMatrix.m11 > 0.0001f)
				{
					num12 = num9 / projectionMatrix.m00;
					num11 = num9 / projectionMatrix.m11;
				}
			}
			DebugFov = num8;
			DebugHalfHeight = num11;
			val4.SetVector("_FarCorner", (Vector4)(new Vector3(num12, num11, num9)));
			material.SetVector("_FarCorner", (Vector4)(new Vector3(num12, num11, num9)));
			int num13 = ((!((Object)(object)noise != (Object)null)) ? 1 : ((Texture)noise).width);
			int num14 = ((!((Object)(object)noise != (Object)null)) ? 1 : ((Texture)noise).height);
			val4.SetVector("_NoiseScale", (Vector4)(new Vector3((float)((Texture)val3).width / (float)num13, (float)((Texture)val3).height / (float)num14, 0f)));
			material.SetVector("_NoiseScale", (Vector4)(new Vector3((float)((Texture)val3).width / (float)num13, (float)((Texture)val3).height / (float)num14, 0f)));
			val4.SetVector("_Params", new Vector4(num2, num3, 1f / num5, num4));
			material.SetVector("_Params", new Vector4(num2, num3, 1f / num5, num4));
			material.SetFloat("_ContactStrength", Mathf.Clamp01(ContactStrength));
			float num15 = Mathf.Max(0f, NearRadius);
			val4.SetFloat("_RFOptNearRadius", num15);
			material.SetFloat("_RFOptNearRadius", num15);
			float num16 = ((VmKernel > 0.5f) ? 1f : 0f);
			val4.SetFloat("_RFOptVmKernel", num16);
			material.SetFloat("_RFOptVmKernel", num16);
			material.SetFloat("_RFOptFade", Mathf.Clamp(FadeDistance, 1f, 500f));
			float num17 = 0f;
			try
			{
				if (Environment.GetEnvironmentVariable("RFOPT_AOFLIP") == "1")
				{
					num17 = 1f;
				}
			}
			catch
			{
			}
			material.SetFloat("_RFOptFlip", num17);
			bool flag = num6 > 0;
			bool flag2 = useAuxDn;
			if ((usingCustom & flag2) && (Object)(object)auxCam != (Object)null && (Object)(object)auxRT != (Object)null)
			{
				try
				{
					RefreshSkyHiders();
					SetSkyHidden(hidden: true);
					try
					{
						SyncAuxCamera(auxCam, component);
						auxCam.Render();
					}
					finally
					{
						SetSkyHidden(hidden: false);
					}
					material.SetTexture("_RFOptDepthNormals", (Texture)(object)auxRT);
				}
				catch
				{
					try
					{
						SetSkyHidden(hidden: false);
					}
					catch
					{
					}
				}
			}
			if (debugAux && (Object)(object)component != (Object)null && ((Object)component).name.IndexOf("FP", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				ProbeAux(auxRT, component.farClipPlane);
				Graphics.Blit((Texture)null, destination, material, 5);
				RenderTexture.ReleaseTemporary(val3);
				return;
			}
			Graphics.Blit((Texture)(object)(flag ? null : source), val3, val4, num7);
			if (flag)
			{
				RenderTexture temporary = RenderTexture.GetTemporary(((Texture)source).width, ((Texture)source).height, 0);
				val4.SetVector("_TexelOffsetScale", new Vector4((float)num6 * 1.6f / (float)((Texture)source).width, 0f, 0f, 0f));
				val4.SetTexture("_SSAO", (Texture)(object)val3);
				Graphics.Blit((Texture)null, temporary, val4, 3);
				RenderTexture.ReleaseTemporary(val3);
				RenderTexture temporary2 = RenderTexture.GetTemporary(((Texture)source).width, ((Texture)source).height, 0);
				val4.SetVector("_TexelOffsetScale", new Vector4(0f, (float)num6 * 1.6f / (float)((Texture)source).height, 0f, 0f));
				val4.SetTexture("_SSAO", (Texture)(object)temporary);
				Graphics.Blit((Texture)(object)source, temporary2, val4, 3);
				RenderTexture.ReleaseTemporary(temporary);
				val3 = temporary2;
			}
			val4.SetTexture("_SSAO", (Texture)(object)val3);
			material.SetTexture("_SSAO", (Texture)(object)val3);
			Graphics.Blit((Texture)(object)source, destination, material, 4);
			if (!dumped && Environment.GetEnvironmentVariable("RFOPT_AODUMP") == "1")
			{
				dumped = true;
				DumpInputs(component);
				if ((Object)(object)auxRT != (Object)null)
				{
					DumpTexture(auxRT, "auxdn_" + ((Object)component).name);
				}
				DumpTexture(val3, "ao_" + ((Object)component).name);
			}
			RenderTexture.ReleaseTemporary(val3);
		}
		catch (Exception e)
		{
			failed = true;
			LogFailure(e);
			Graphics.Blit((Texture)(object)source, destination);
			((Behaviour)this).enabled = false;
		}
	}

	private bool EnsureMaterial()
	{
		if ((Object)(object)material != (Object)null)
		{
			return true;
		}
		if ((Object)(object)ssaoShader == (Object)null)
		{
			RFOptAoBundle.EnsureLoaded();
			Shader shader = RFOptAoBundle.Shader;
			if ((Object)(object)shader != (Object)null && shader.isSupported)
			{
				EnsureAux();
				if ((Object)(object)auxCam != (Object)null)
				{
					ssaoShader = shader;
					usingCustom = true;
					Debug.Log((object)("[RFOpt] ao shader=" + ((Object)shader).name));
				}
				else
				{
					Debug.Log((object)"[RFOpt] custom AO has no depth source; fallback Hidden/SSAO");
					ssaoShader = Shader.Find("Hidden/SSAO");
				}
			}
			else
			{
				if ((Object)(object)shader != (Object)null)
				{
					Debug.Log((object)"[RFOpt] custom AO unsupported; fallback Hidden/SSAO");
				}
				ssaoShader = Shader.Find("Hidden/SSAO");
			}
		}
		if ((Object)(object)ssaoShader == (Object)null || !ssaoShader.isSupported)
		{
			failed = true;
			if (!missingLogged)
			{
				missingLogged = true;
				Debug.Log((object)"[RFOpt] ssao no-go: shader missing or unsupported");
			}
			return false;
		}
		material = new Material(ssaoShader);
		((Object)material).hideFlags = (HideFlags)61;
		if (material.passCount < 5)
		{
			failed = true;
			if (!missingLogged)
			{
				missingLogged = true;
				Debug.Log((object)("[RFOpt] ssao no-go: Hidden/SSAO passCount=" + material.passCount));
			}
			return false;
		}
		noise = CreateNoise();
		material.SetTexture("_RandomTexture", (Texture)(object)noise);
		Shader val = Shader.Find("Hidden/SSAO");
		if ((Object)(object)val != (Object)null && val.isSupported)
		{
			nativeMaterial = new Material(val);
			((Object)nativeMaterial).hideFlags = (HideFlags)61;
			nativeMaterial.SetTexture("_RandomTexture", (Texture)(object)noise);
			if (nativeMaterial.passCount != 5)
			{
				Object.Destroy((Object)(object)nativeMaterial);
				nativeMaterial = null;
			}
		}
		return true;
	}

	private static Texture2D CreateNoise()
	{
		Texture2D val = new Texture2D(64, 64, (TextureFormat)5, false);
		((Object)val).hideFlags = (HideFlags)61;
		((Texture)val).wrapMode = (TextureWrapMode)0;
		((Texture)val).filterMode = (FilterMode)0;
		System.Random random = new System.Random(1337);
		Color[] array = new Color[4096];
		for (int i = 0; i < array.Length; i++)
		{
			float num = (float)random.NextDouble();
			array[i] = new Color(num, num, num, 1f);
		}
		val.SetPixels(array);
		val.Apply(false, true);
		return val;
	}

	private static void DumpInputs(Camera cam)
	{
		try
		{
			Texture globalTexture = Shader.GetGlobalTexture("_CameraDepthNormalsTexture");
			RenderTexture val = (RenderTexture)(object)((globalTexture is RenderTexture) ? globalTexture : null);
			if ((Object)(object)val != (Object)null)
			{
				DumpTexture(val, "dn_" + ((Object)cam).name);
			}
			Texture globalTexture2 = Shader.GetGlobalTexture("_CameraDepthTexture");
			RenderTexture val2 = (RenderTexture)(object)((globalTexture2 is RenderTexture) ? globalTexture2 : null);
			if ((Object)(object)val2 != (Object)null)
			{
				RenderTexture temporary = RenderTexture.GetTemporary(((Texture)val2).width, ((Texture)val2).height, 0, (RenderTextureFormat)0, (RenderTextureReadWrite)1);
				Graphics.Blit((Texture)(object)val2, temporary);
				DumpTexture(temporary, "depth_" + ((Object)cam).name);
				RenderTexture.ReleaseTemporary(temporary);
			}
			Debug.Log((object)("[RFOpt] ao dump cam=" + ((Object)cam).name + " dn=" + ((Object)(object)val != (Object)null) + " depth=" + ((Object)(object)val2 != (Object)null)));
		}
		catch (Exception ex)
		{
			Debug.Log((object)("[RFOpt] ao dump error " + ex.Message));
		}
	}

	private static void DumpTexture(RenderTexture tex, string label)
	{
		try
		{
			string text = Path.Combine(Path.GetTempPath(), "rfopt", "gfx");
			Directory.CreateDirectory(text);
			RenderTexture active = RenderTexture.active;
			RenderTexture.active = tex;
			Texture2D val = new Texture2D(((Texture)tex).width, ((Texture)tex).height, (TextureFormat)4, false);
			val.ReadPixels(new Rect(0f, 0f, (float)((Texture)tex).width, (float)((Texture)tex).height), 0, 0);
			val.Apply(false, false);
			string text2 = Path.Combine(text, label + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
			File.WriteAllBytes(text2, ImageConversion.EncodeToPNG(val));
			RenderTexture.active = active;
			Object.Destroy((Object)(object)val);
			Debug.Log((object)("[RFOpt] ao dump wrote " + text2));
		}
		catch (Exception ex)
		{
			Debug.Log((object)("[RFOpt] ao dump write error " + ex.Message));
		}
	}

	private static void LogFailure(Exception e)
	{
		try
		{
			Debug.Log((object)("[RFOpt] ssao error: " + e.Message));
		}
		catch
		{
		}
	}

	static RFOptSSAO()
	{
	}
}

