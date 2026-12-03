using System;
using System.Collections.Generic;
using UnityEngine;

public static class RFOptAiRecoil
{
	private sealed class State
	{
		public readonly Spring Position = new Spring(RFOptRecoilTuning.AiPositionStiffness, RFOptRecoilTuning.AiPositionDrag, -Vector3.one * 0.2f, Vector3.one * 0.2f, 8);

		public readonly Spring Rotation = new Spring(RFOptRecoilTuning.AiRotationStiffness, RFOptRecoilTuning.AiRotationDrag, -Vector3.one * 15f, Vector3.one * 15f, 8);

		public int Shots;

		public State()
		{
		}
	}

	private const float MaxPosition = 0.2f;

	private const float MaxRotation = 15f;

	private const float RotationGain = 100f;

	private const int SubSteps = 8;

	private const int MaxStates = 512;

	private static readonly Dictionary<AiActorController, State> States = new Dictionary<AiActorController, State>(128);

	private static bool enabled;

	private static float scale = 1f;

	private static bool log;

	private static float nextLog;

	private static int totalShots;

	private static float intervalPeak;

	private static float intervalMaxKick;

	private static int peakStates;

	public static bool Enabled => enabled;

	public static int ActiveStates => States.Count;

	public static void Configure(bool on, float scaleValue)
	{
		enabled = on;
		scale = Mathf.Clamp(scaleValue, 0f, 4f);
		log = Environment.GetEnvironmentVariable("RFOPT_AIRECOIL_LOG") == "1";
		if (!enabled)
		{
			States.Clear();
		}
	}

	public static bool TryApply(object aiObject, Vector3 impulse)
	{
		if (!enabled || aiObject == null)
		{
			return false;
		}
		AiActorController val = (AiActorController)((aiObject is AiActorController) ? aiObject : null);
		if ((Object)(object)val == (Object)null)
		{
			return false;
		}
		try
		{
			float num = 1f;
			try
			{
				float rECOIL_MULTIPLIER = AiActorController.PARAMETERS.RECOIL_MULTIPLIER;
				if (rECOIL_MULTIPLIER > 0.01f)
				{
					num = rECOIL_MULTIPLIER;
				}
			}
			catch
			{
			}
			Vector3 val2 = RFOptRecoilTuning.AiSpringImpulse(impulse * (num * scale));
			float magnitude = val2.magnitude;
			if (magnitude > intervalMaxKick)
			{
				intervalMaxKick = magnitude;
			}
			if (!States.TryGetValue(val, out var value))
			{
				if (States.Count >= 512)
				{
					return false;
				}
				value = new State();
				States[val] = value;
			}
			value.Position.AddVelocity(val2);
			Vector3 val3 = new Vector3(val2.z, val2.x, 0f - val2.x);
			float num2 = 0.1f + value.Position.position.magnitude / 0.2f;
			value.Rotation.AddVelocity(val3 * num2 * 100f);
			value.Shots++;
			totalShots++;
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static Vector3 Adjust(object aiObject, Vector3 facing)
	{
		if (States.Count == 0 || aiObject == null)
		{
			return facing;
		}
		AiActorController val = (AiActorController)((aiObject is AiActorController) ? aiObject : null);
		if ((Object)(object)val == (Object)null)
		{
			return facing;
		}
		if (!States.TryGetValue(val, out var value))
		{
			return facing;
		}
		Vector3 position = value.Rotation.position;
		if (position.sqrMagnitude < 1E-06f)
		{
			return facing;
		}
		Vector3 val2 = Vector3.Cross(Vector3.up, facing);
		if (val2.sqrMagnitude < 1E-06f)
		{
			return facing;
		}
		val2 = val2.normalized;
		return Quaternion.AngleAxis(position.y, Vector3.up) * Quaternion.AngleAxis(position.x, val2) * facing;
	}

	public static void Tick()
	{
		if (States.Count == 0)
		{
			return;
		}
		List<AiActorController> list = null;
		foreach (KeyValuePair<AiActorController, State> state in States)
		{
			AiActorController key = state.Key;
			if ((Object)(object)key == (Object)null || (Object)(object)((ActorController)key).actor == (Object)null || ((ActorController)key).actor.dead)
			{
				if (list == null)
				{
					list = new List<AiActorController>(8);
				}
				list.Add(key);
				continue;
			}
			state.Value.Position.Update();
			state.Value.Rotation.Update();
			float num = Mathf.Abs(state.Value.Rotation.position.x);
			if (num > intervalPeak)
			{
				intervalPeak = num;
			}
		}
		if (list != null)
		{
			for (int i = 0; i < list.Count; i++)
			{
				States.Remove(list[i]);
			}
		}
		if (!log || Time.unscaledTime < nextLog)
		{
			return;
		}
		nextLog = Time.unscaledTime + 5f;
		int num2 = 0;
		foreach (KeyValuePair<AiActorController, State> state2 in States)
		{
			if (state2.Value.Rotation.position.sqrMagnitude >= 0.0001f)
			{
				num2++;
			}
		}
		if (num2 > peakStates)
		{
			peakStates = num2;
		}
		Debug.Log((object)("[RFOpt] ai recoil scale=" + scale.ToString("0.00") + " states=" + States.Count + " active=" + num2 + " peakActive=" + peakStates + " shots=" + totalShots + " peakPitch=" + intervalPeak.ToString("0.00") + "deg maxKick=" + intervalMaxKick.ToString("0.00")));
		intervalPeak = 0f;
		intervalMaxKick = 0f;
	}
}
