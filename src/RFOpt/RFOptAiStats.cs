using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class RFOptAiStats
{
	private static bool ready;

	private static float next;

	private static bool enabled;

	public static void Tick()
	{
		if (!ready)
		{
			ready = true;
			try
			{
				enabled = Environment.GetEnvironmentVariable("RFOPT_AISTATS") == "1";
			}
			catch
			{
			}
			if (enabled)
			{
				Debug.Log((object)"[RFOpt] ai stats on");
			}
		}
		if (!enabled || Time.unscaledTime < next)
		{
			return;
		}
		next = Time.unscaledTime + 5f;
		try
		{
			ActorManager instance = ActorManager.instance;
			if ((Object)(object)instance == (Object)null || instance.actors == null)
			{
				return;
			}
			int num = 0;
			int num2 = 0;
			int num3 = 0;
			int num4 = 0;
			int num5 = 0;
			int num6 = 0;
			int num7 = 0;
			int num8 = 0;
			for (int i = 0; i < instance.actors.Count; i++)
			{
				Actor val = instance.actors[i];
				if ((Object)(object)val == (Object)null || !val.aiControlled)
				{
					continue;
				}
				bool flag = ((Hurtable)val).team == 0;
				if (flag)
				{
					num7++;
				}
				else
				{
					num8++;
				}
				if (val.dead)
				{
					continue;
				}
				if (flag)
				{
					num++;
				}
				else
				{
					num2++;
				}
				bool flag2 = false;
				bool flag3 = false;
				try
				{
					flag2 = val.controller.IsMoving();
				}
				catch
				{
				}
				try
				{
					ActorController controller = val.controller;
					AiActorController val2 = (AiActorController)(object)((controller is AiActorController) ? controller : null);
					flag3 = (Object)(object)val2 != (Object)null && ((ActorController)val2).WantsToFire();
				}
				catch
				{
				}
				if (flag2)
				{
					if (flag)
					{
						num3++;
					}
					else
					{
						num4++;
					}
				}
				if (flag3)
				{
					if (flag)
					{
						num5++;
					}
					else
					{
						num6++;
					}
				}
			}
			string[] array = new string[18]
			{
				"[RFOpt] aistats red ai=",
				num7.ToString(),
				" alive=",
				num.ToString(),
				" moving=",
				num3.ToString(),
				" fire=",
				num5.ToString(),
				" | blue ai=",
				num8.ToString(),
				" alive=",
				num2.ToString(),
				" moving=",
				num4.ToString(),
				" fire=",
				num6.ToString(),
				" | scene=",
				null
			};
			Scene activeScene = SceneManager.GetActiveScene();
			array[17] = activeScene.name;
			Debug.Log((object)string.Concat(array));
		}
		catch (Exception ex)
		{
			Debug.Log((object)("[RFOpt] aistats failed " + ex.GetType().Name));
		}
	}
}
