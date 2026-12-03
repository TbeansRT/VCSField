using UnityEngine;

public class RFOptAimModelDriver : MonoBehaviour
{
	private Weapon weapon;

	private Animator[] animators;

	private bool lastAiming;

	private float windowEnd;

	private bool opening;

	private bool changed;

	private void Update()
	{
		if (!RFOptAimCurve.ModelEnabled || RFOptAimCurve.Strength <= 0.001f)
		{
			Restore();
			return;
		}
		FpsActorController controller = LocalPlayer.controller;
		Weapon val = (((Object)(object)controller != (Object)null && (Object)(object)((ActorController)controller).actor != (Object)null) ? ((ActorController)controller).actor.activeWeapon : null);
		if ((Object)(object)val != (Object)(object)weapon)
		{
			Restore();
			weapon = val;
			animators = (((Object)(object)weapon != (Object)null) ? ((Component)weapon).GetComponentsInChildren<Animator>(true) : null);
			lastAiming = (Object)(object)weapon != (Object)null && weapon.aiming;
		}
		if ((Object)(object)weapon == (Object)null || animators == null)
		{
			return;
		}
		if (weapon.aiming != lastAiming)
		{
			lastAiming = weapon.aiming;
			opening = weapon.aiming;
			windowEnd = Time.unscaledTime + 0.5f;
		}
		if (Time.unscaledTime > windowEnd)
		{
			Restore();
			return;
		}
		bool flag = false;
		for (int i = 0; i < animators.Length; i++)
		{
			Animator val2 = animators[i];
			if ((Object)(object)val2 == (Object)null)
			{
				continue;
			}
			for (int j = 0; j < val2.layerCount; j++)
			{
				if (val2.IsInTransition(j))
				{
					flag = true;
					AnimatorTransitionInfo animatorTransitionInfo = val2.GetAnimatorTransitionInfo(j);
					val2.speed = RFOptAimCurve.ModelSpeed(opening, animatorTransitionInfo.normalizedTime);
					changed = true;
				}
			}
		}
		if (!flag)
		{
			Restore();
		}
	}

	private void Restore()
	{
		if (!changed || animators == null)
		{
			return;
		}
		changed = false;
		for (int i = 0; i < animators.Length; i++)
		{
			if ((Object)(object)animators[i] != (Object)null)
			{
				animators[i].speed = 1f;
			}
		}
	}
}
