using System;
using UnityEngine;

public static class RFOptWeaponDepth
{
	private static Camera vmCamera;

	private static Camera fpCamera;

	private static bool applied;

	private static string lastError;

	private static float origVmNear = 0.01f;

	private static float origVmFar = 100f;

	private static bool origVmMsaa;

	private static float origFpNear = 0.2f;

	private const float SharedNear = 0.05f;

	public static bool Applied => applied;

	public static void Tick(bool allowed)
	{
		if (!allowed || !RFOptGraphicsConfig.WeaponDepth)
		{
			if (applied)
			{
				Detach();
			}
			return;
		}
		try
		{
			FpsActorController controller = LocalPlayer.controller;
			if ((Object)(object)controller == (Object)null || (Object)(object)controller.fpViewModelCamera == (Object)null)
			{
				if (applied)
				{
					Detach();
				}
				return;
			}
			if ((Object)(object)vmCamera != (Object)(object)controller.fpViewModelCamera)
			{
				if (applied)
				{
					Detach();
				}
				vmCamera = controller.fpViewModelCamera;
				fpCamera = controller.fpCamera;
				applied = false;
			}
			if (!applied)
			{
				Attach();
			}
			if (applied && (Object)(object)fpCamera != (Object)null)
			{
				if (!Mathf.Approximately(fpCamera.nearClipPlane, 0.05f))
				{
					fpCamera.nearClipPlane = 0.05f;
				}
				if (!Mathf.Approximately(vmCamera.nearClipPlane, 0.05f))
				{
					vmCamera.nearClipPlane = 0.05f;
				}
				if (fpCamera.farClipPlane > 0f && !Mathf.Approximately(vmCamera.farClipPlane, fpCamera.farClipPlane))
				{
					vmCamera.farClipPlane = fpCamera.farClipPlane;
				}
				if (vmCamera.allowMSAA != fpCamera.allowMSAA)
				{
					vmCamera.allowMSAA = fpCamera.allowMSAA;
				}
			}
		}
		catch (Exception ex)
		{
			if (lastError != ex.Message)
			{
				lastError = ex.Message;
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

	public static void SetEnabled(bool enabled)
	{
		RFOptGraphicsConfig.SetWeaponDepth(enabled);
		if (!enabled)
		{
			Detach();
		}
		else
		{
			applied = false;
		}
	}

	private static void Attach()
	{
		if ((Object)(object)vmCamera == (Object)null)
		{
			return;
		}
		origVmNear = vmCamera.nearClipPlane;
		origVmFar = vmCamera.farClipPlane;
		origVmMsaa = vmCamera.allowMSAA;
		if ((Object)(object)fpCamera != (Object)null)
		{
			origFpNear = fpCamera.nearClipPlane;
			fpCamera.nearClipPlane = 0.05f;
		}
		vmCamera.nearClipPlane = 0.05f;
		if ((Object)(object)fpCamera != (Object)null && fpCamera.farClipPlane > 0f)
		{
			vmCamera.farClipPlane = fpCamera.farClipPlane;
		}
		if ((Object)(object)fpCamera != (Object)null)
		{
			vmCamera.allowMSAA = fpCamera.allowMSAA;
		}
		vmCamera.clearFlags = (CameraClearFlags)4;
		vmCamera.ResetProjectionMatrix();
		applied = true;
		try
		{
			Debug.Log((object)("[RFOpt] weapon depth shared vm=" + Path(((Component)vmCamera).transform) + " clear=" + ((object)vmCamera.clearFlags/*cast due to constrained. prefix*/).ToString() + " near=" + vmCamera.nearClipPlane.ToString("0.000") + " far=" + vmCamera.farClipPlane.ToString("0") + " msaa=" + vmCamera.allowMSAA + " fpNear=" + (((Object)(object)fpCamera != (Object)null) ? fpCamera.nearClipPlane.ToString("0.000") : "-") + " fpFar=" + (((Object)(object)fpCamera != (Object)null) ? fpCamera.farClipPlane.ToString("0") : "-")));
		}
		catch
		{
		}
	}

	private static void Detach()
	{
		applied = false;
		try
		{
			if ((Object)(object)vmCamera != (Object)null)
			{
				vmCamera.clearFlags = (CameraClearFlags)3;
				vmCamera.nearClipPlane = origVmNear;
				vmCamera.farClipPlane = origVmFar;
				vmCamera.allowMSAA = origVmMsaa;
				vmCamera.ResetProjectionMatrix();
			}
			if ((Object)(object)fpCamera != (Object)null)
			{
				fpCamera.nearClipPlane = origFpNear;
			}
			Debug.Log((object)"[RFOpt] weapon depth restored");
		}
		catch
		{
		}
	}

	public static void LogState()
	{
		try
		{
			FpsActorController controller = LocalPlayer.controller;
			Camera val = (((Object)(object)controller != (Object)null) ? controller.fpViewModelCamera : null);
			Debug.Log((object)("[RFOpt] weapon depth state on=" + RFOptGraphicsConfig.WeaponDepth + " applied=" + applied + " vm=" + (((Object)(object)val != (Object)null) ? Path(((Component)val).transform) : "null") + " enabled=" + (((Object)(object)val != (Object)null) ? ((Behaviour)val).enabled.ToString() : "-") + " clear=" + (((Object)(object)val != (Object)null) ? ((object)val.clearFlags/*cast due to constrained. prefix*/).ToString() : "-") + " near=" + (((Object)(object)val != (Object)null) ? val.nearClipPlane.ToString("0.000") : "-") + " far=" + (((Object)(object)val != (Object)null) ? val.farClipPlane.ToString("0") : "-") + " msaa=" + (((Object)(object)val != (Object)null) ? val.allowMSAA.ToString() : "-") + " fov=" + (((Object)(object)val != (Object)null) ? val.fieldOfView.ToString("0.0") : "-") + " fpNear=" + (((Object)(object)controller != (Object)null && (Object)(object)controller.fpCamera != (Object)null) ? controller.fpCamera.nearClipPlane.ToString("0.000") : "-") + " fpEnabled=" + (((Object)(object)controller != (Object)null && (Object)(object)controller.fpCamera != (Object)null) ? ((Behaviour)controller.fpCamera).enabled.ToString() : "-") + " weapon=" + (((Object)(object)controller != (Object)null && (Object)(object)((ActorController)controller).actor != (Object)null && (Object)(object)((ActorController)controller).actor.activeWeapon != (Object)null) ? ((Object)((ActorController)controller).actor.activeWeapon).name : "null")));
		}
		catch
		{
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
}
