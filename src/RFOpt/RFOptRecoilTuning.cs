using System;
using System.Reflection;
using UnityEngine;

public static class RFOptRecoilTuning
{
	private const float BasePosStiffness = 150f;

	private const float BasePosDrag = 10f;

	private const float BaseRotStiffness = 70f;

	private const float BaseRotDrag = 6f;

	private static bool enabled;

	private static bool tuneAi;

	private static float impulseScale = 1f;

	private static float springScale = 2f;

	private static float dampScale = 1.4f;

	private static float kickSpeed = 1.4f;

	private static float growScale = 2.5f;

	private static float recoverScale = 3f;

	private static float stayScale = 0.5f;

	private static FieldInfo positionSpringField;

	private static FieldInfo rotationSpringField;

	private static FieldInfo springStiffnessField;

	private static FieldInfo springDragField;

	private static PlayerFpParent tunedParent;

	private static Spring tunedPosition;

	private static Spring tunedRotation;

	private static float appliedPosStiff = -1f;

	private static float appliedPosDrag = -1f;

	private static float appliedRotStiff = -1f;

	private static float appliedRotDrag = -1f;

	private static bool probe;

	private static int probedWeaponId;

	private static bool loggedSprings;

	public static bool Enabled => enabled;

	public static float AiPositionStiffness
	{
		get
		{
			if (!enabled || !tuneAi)
			{
				return 150f;
			}
			return 150f * springScale;
		}
	}

	public static float AiPositionDrag
	{
		get
		{
			if (!enabled || !tuneAi)
			{
				return 10f;
			}
			return 10f * dampScale;
		}
	}

	public static float AiRotationStiffness
	{
		get
		{
			if (!enabled || !tuneAi)
			{
				return 70f;
			}
			return 70f * springScale;
		}
	}

	public static float AiRotationDrag
	{
		get
		{
			if (!enabled || !tuneAi)
			{
				return 6f;
			}
			return 6f * dampScale;
		}
	}

	public static void Configure(bool on, bool ai, float impulse, float spring, float damp, float kick, float grow, float recover, float stay)
	{
		enabled = on;
		tuneAi = ai;
		impulseScale = Mathf.Clamp(impulse, 0.1f, 30f);
		springScale = Mathf.Clamp(spring, 0.5f, 5f);
		dampScale = Mathf.Clamp(damp, 0.5f, 5f);
		kickSpeed = Mathf.Clamp(kick, 0.5f, 3f);
		growScale = Mathf.Clamp(grow, 0.1f, 5f);
		recoverScale = Mathf.Clamp(recover, 0.1f, 5f);
		stayScale = Mathf.Clamp(stay, 0.1f, 2f);
		probe = Environment.GetEnvironmentVariable("RFOPT_RECOILPROBE") == "1";
		if (!enabled)
		{
			RestoreSprings();
		}
	}

	public static Vector3 Impulse(Vector3 impulse, bool isPlayer)
	{
		if (!enabled || (!isPlayer && !tuneAi))
		{
			return impulse;
		}
		return impulse * impulseScale;
	}

	public static Vector3 SpringImpulse(Vector3 impulse)
	{
		if (!enabled)
		{
			return impulse;
		}
		return impulse * Mathf.Sqrt(springScale);
	}

	public static float RotationGain()
	{
		if (!enabled)
		{
			return 100f;
		}
		return 100f * Mathf.Sqrt(springScale);
	}

	public static float KickDuration()
	{
		if (!enabled)
		{
			return 0.2f;
		}
		return 0.2f / kickSpeed;
	}

	public static Vector3 AiSpringImpulse(Vector3 impulse)
	{
		if (!enabled || !tuneAi)
		{
			return impulse;
		}
		return impulse * Mathf.Sqrt(springScale);
	}

	public static float Grow(float gain, bool isPlayer)
	{
		if (!enabled || (!isPlayer && !tuneAi))
		{
			return gain;
		}
		return gain * growScale;
	}

	public static float Stay(float stay, bool isPlayer)
	{
		if (!enabled || (!isPlayer && !tuneAi))
		{
			return stay;
		}
		return stay * stayScale;
	}

	public static float DissipateRate(object weaponObject)
	{
		Weapon val = (Weapon)((weaponObject is Weapon) ? weaponObject : null);
		if ((Object)(object)val == (Object)null || val.configuration == null)
		{
			return 1f;
		}
		float num = val.configuration.followupMaxSpreadHip / Mathf.Max(val.configuration.followupSpreadDissipateTime, 0.01f);
		if (!enabled || (!val.UserIsPlayer() && !tuneAi))
		{
			return num;
		}
		return num * recoverScale;
	}

	public static void Tick()
	{
		if (enabled)
		{
			ApplySprings();
		}
		if (probe)
		{
			LogProbe();
		}
	}

	private static void ApplySprings()
	{
		PlayerFpParent instance = PlayerFpParent.instance;
		if ((Object)(object)instance == (Object)null)
		{
			tunedParent = null;
			return;
		}
		if ((Object)(object)instance != (Object)(object)tunedParent)
		{
			CacheFields();
			tunedParent = instance;
			object value = positionSpringField.GetValue(instance);
			tunedPosition = (Spring)((value is Spring) ? value : null);
			object value2 = rotationSpringField.GetValue(instance);
			tunedRotation = (Spring)((value2 is Spring) ? value2 : null);
			appliedPosStiff = -1f;
			loggedSprings = false;
		}
		if (tunedPosition != null && tunedRotation != null)
		{
			float num = 150f * springScale;
			float num2 = 10f * dampScale;
			float num3 = 70f * springScale;
			float num4 = 6f * dampScale;
			if (!Mathf.Approximately(num, appliedPosStiff) || !Mathf.Approximately(num2, appliedPosDrag))
			{
				springStiffnessField.SetValue(tunedPosition, num);
				springDragField.SetValue(tunedPosition, num2);
				appliedPosStiff = num;
				appliedPosDrag = num2;
			}
			if (!Mathf.Approximately(num3, appliedRotStiff) || !Mathf.Approximately(num4, appliedRotDrag))
			{
				springStiffnessField.SetValue(tunedRotation, num3);
				springDragField.SetValue(tunedRotation, num4);
				appliedRotStiff = num3;
				appliedRotDrag = num4;
			}
			if (!loggedSprings)
			{
				loggedSprings = true;
				Debug.Log((object)("[RFOpt] recoil springs pos=" + num.ToString("0.0") + "/" + num2.ToString("0.0") + " rot=" + num3.ToString("0.0") + "/" + num4.ToString("0.0")));
			}
		}
	}

	private static void RestoreSprings()
	{
		if ((Object)(object)tunedParent != (Object)null && tunedPosition != null && tunedRotation != null)
		{
			try
			{
				springStiffnessField.SetValue(tunedPosition, 150f);
				springDragField.SetValue(tunedPosition, 10f);
				springStiffnessField.SetValue(tunedRotation, 70f);
				springDragField.SetValue(tunedRotation, 6f);
			}
			catch
			{
			}
		}
		appliedPosStiff = -1f;
		appliedPosDrag = -1f;
		appliedRotStiff = -1f;
		appliedRotDrag = -1f;
		loggedSprings = false;
	}

	private static void CacheFields()
	{
		if (!(positionSpringField != null))
		{
			positionSpringField = typeof(PlayerFpParent).GetField("positionSpring", BindingFlags.Instance | BindingFlags.NonPublic);
			rotationSpringField = typeof(PlayerFpParent).GetField("rotationSpring", BindingFlags.Instance | BindingFlags.NonPublic);
			springStiffnessField = typeof(Spring).GetField("spring", BindingFlags.Instance | BindingFlags.NonPublic);
			springDragField = typeof(Spring).GetField("drag", BindingFlags.Instance | BindingFlags.NonPublic);
		}
	}

	private static void LogProbe()
	{
		try
		{
			FpsActorController controller = LocalPlayer.controller;
			Weapon val = (((Object)(object)controller != (Object)null && (Object)(object)((ActorController)controller).actor != (Object)null) ? ((ActorController)controller).actor.activeWeapon : null);
			if (!((Object)(object)val == (Object)null) && ((Object)val).GetInstanceID() != probedWeaponId)
			{
				probedWeaponId = ((Object)val).GetInstanceID();
				Weapon.Configuration configuration = val.configuration;
				Debug.Log((object)("[RFOpt] recoil probe " + ((Object)val).name + " kickback=" + configuration.kickback.ToString("0.00") + " randomKick=" + configuration.randomKick.ToString("0.00") + " prone=" + configuration.kickbackProneMultiplier.ToString("0.00") + " spread=" + configuration.spread.ToString("0.0000") + " gain=" + configuration.followupSpreadGain.ToString("0.0000") + " maxHip=" + configuration.followupMaxSpreadHip.ToString("0.0000") + " maxAim=" + configuration.followupMaxSpreadAim.ToString("0.0000") + " stay=" + configuration.followupSpreadStayTime.ToString("0.00") + " dissipate=" + configuration.followupSpreadDissipateTime.ToString("0.00") + " tuned impulse=" + impulseScale.ToString("0.00") + " spring=" + springScale.ToString("0.00") + " damp=" + dampScale.ToString("0.00") + " kickSpeed=" + kickSpeed.ToString("0.00") + " grow=" + growScale.ToString("0.00") + " recover=" + recoverScale.ToString("0.00") + " stayK=" + stayScale.ToString("0.00")));
			}
		}
		catch
		{
		}
	}
}

