using System.Globalization;
using UnityEngine;

public static class RFOptAiGate
{
	private static bool configured;

	private static bool enabled;

	private static bool fovEnabled;

	private static bool audit;

	private static float margin = 1f;

	private static int sightSamples = 2;

	private static long tested;

	private static long wouldSkip;

	private static long skipped;

	private static long exSeat;

	private static long exHl;

	private static long exCur;

	private static long exAtk;

	private static long nextDead;

	private static long nextBurn;

	private static long gt200;

	private static long gt300;

	private static long gt500;

	private static long gt750;

	private static long gt1000;

	private static long fovWould;

	private static long fovSkipped;

	public static void Configure(bool skipEnabled, bool fovSkipEnabled, bool auditEnabled, float marginMeters, int samples)
	{
		enabled = skipEnabled;
		fovEnabled = fovSkipEnabled;
		audit = auditEnabled;
		margin = marginMeters;
		sightSamples = Mathf.Clamp(samples, 1, 2);
		configured = true;
	}

	public static int SightSamples()
	{
		return sightSamples;
	}

	public static bool CanSkipFarSight(object aObj, object bObj, float distance)
	{
		if (!configured || (!enabled && !audit))
		{
			return false;
		}
		tested++;
		try
		{
			Actor val = (Actor)((aObj is Actor) ? aObj : null);
			Actor val2 = (Actor)((bObj is Actor) ? bObj : null);
			if ((Object)(object)val == (Object)null || (Object)(object)val2 == (Object)null || !val.aiControlled || !val2.aiControlled)
			{
				return false;
			}
			ActorController controller = val.controller;
			AiActorController val3 = (AiActorController)(object)((controller is AiActorController) ? controller : null);
			ActorController controller2 = val2.controller;
			AiActorController val4 = (AiActorController)(object)((controller2 is AiActorController) ? controller2 : null);
			if ((Object)(object)val3 == (Object)null || (Object)(object)val4 == (Object)null)
			{
				return false;
			}
			if (distance > 200f)
			{
				gt200++;
			}
			if (distance > 300f)
			{
				gt300++;
			}
			if (distance > 500f)
			{
				gt500++;
			}
			if (distance > 750f)
			{
				gt750++;
			}
			if (distance > 1000f)
			{
				gt1000++;
			}
			if (val.IsSeated() || val2.IsSeated())
			{
				exSeat++;
				return false;
			}
			if (val.IsHighlighted() || val2.IsHighlighted())
			{
				exHl++;
				return false;
			}
			if ((Object)(object)val3.target == (Object)(object)val2 || (Object)(object)val4.target == (Object)(object)val)
			{
				exCur++;
				return false;
			}
			if ((val3.squad != null && (Object)(object)val3.squad.attackTarget == (Object)(object)val2) || (val4.squad != null && (Object)(object)val4.squad.attackTarget == (Object)(object)val))
			{
				exAtk++;
				return false;
			}
			float num = val3.modifier.maxDetectionDistance + margin - val2.visibilityDistanceModifier;
			float num2 = val4.modifier.maxDetectionDistance + margin - val.visibilityDistanceModifier;
			float num3 = ((num > num2) ? num : num2);
			bool flag = distance > num3;
			bool flag2 = false;
			if (fovEnabled && distance > 15f)
			{
				flag2 = !val3.CanSeeActorFOV(val2) && !val4.CanSeeActorFOV(val);
				if (flag2)
				{
					fovWould++;
				}
			}
			if (!flag && !flag2)
			{
				return false;
			}
			wouldSkip++;
			if (audit || !enabled)
			{
				return false;
			}
			skipped++;
			if (flag2 && !flag)
			{
				fovSkipped++;
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	public static object FilterNextTarget(object targetObj)
	{
		Actor val = (Actor)((targetObj is Actor) ? targetObj : null);
		if ((Object)(object)val == (Object)null)
		{
			return targetObj;
		}
		try
		{
			if (val.dead)
			{
				nextDead++;
				return null;
			}
			if (val.IsInBurningVehicle())
			{
				nextBurn++;
				return null;
			}
		}
		catch
		{
		}
		return targetObj;
	}

	public static void ResetStats()
	{
		tested = 0L;
		wouldSkip = 0L;
		skipped = 0L;
		exSeat = 0L;
		exHl = 0L;
		exCur = 0L;
		exAtk = 0L;
		nextDead = 0L;
		nextBurn = 0L;
		gt200 = 0L;
		gt300 = 0L;
		gt500 = 0L;
		gt750 = 0L;
		gt1000 = 0L;
		fovWould = 0L;
		fovSkipped = 0L;
	}

	public static string StatsString()
	{
		float num = ((tested > 0) ? (100f * (float)wouldSkip / (float)tested) : 0f);
		return string.Format(CultureInfo.InvariantCulture, "gate={0} fov={1} audit={2} tested={3} wouldSkip={4} skipPct={5:0.0} skipped={6} fovWould={7} fovSkipped={8} exSeat={9} exHl={10} exCur={11} exAtk={12} nextDead={13} nextBurn={14} d200={15} d300={16} d500={17} d750={18} d1000={19}", enabled ? "on" : "off", fovEnabled ? "on" : "off", audit ? 1 : 0, tested, wouldSkip, num, skipped, fovWould, fovSkipped, exSeat, exHl, exCur, exAtk, nextDead, nextBurn, gt200, gt300, gt500, gt750, gt1000);
	}
}
