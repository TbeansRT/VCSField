using System;
using System.Collections.Generic;
using UnityEngine;

public static class RFOptWeaponBalance
{
	public struct Override(float cooldown, float damage, float speed)
	{
		public float Cooldown = cooldown;

		public float Damage = damage;

		public float Speed = speed;
	}

	private struct Original
	{
		public float Cooldown;

		public float Speed;
	}

	private static readonly Dictionary<string, Override> Table = new Dictionary<string, Override>(StringComparer.OrdinalIgnoreCase)
	{
		{
			".357 CONDOR",
			new Override(0.28f, 0f, 420f)
		},
		{
			"76 EAGLE",
			new Override(0.6f, 0f, 400f)
		},
		{
			"AA-AA",
			new Override(0.045f, 0f, 0f)
		},
		{
			"AUTOMATICO",
			new Override(0.075f, 21f, 400f)
		},
		{
			"AUTOMATICO AKIMBO",
			new Override(0.05f, 0f, 400f)
		},
		{
			"BUNDLE O' BUSS",
			new Override(0.8f, 0f, 300f)
		},
		{
			"GREASER",
			new Override(0.09f, 26f, 280f)
		},
		{
			"INGRESS 700",
			new Override(0.08f, 0f, 350f)
		},
		{
			"JOLT-20-S",
			new Override(0.05f, 21f, 320f)
		},
		{
			"M1 GARRET",
			new Override(0.1f, 0f, 830f)
		},
		{
			"PATRIOT",
			new Override(0.078f, 21f, 900f)
		},
		{
			"PATRIOT GL",
			new Override(0.078f, 21f, 900f)
		},
		{
			"PATRIOT TAC",
			new Override(0.078f, 21f, 850f)
		},
		{
			"QUICKSILVER",
			new Override(0.09f, 0f, 380f)
		},
		{
			"RECON LRR",
			new Override(0.1f, 0f, 830f)
		},
		{
			"RIPCORD",
			new Override(0.06f, 26f, 380f)
		},
		{
			"RK-44",
			new Override(0.09f, 0f, 715f)
		},
		{
			"S-IND7",
			new Override(0.05f, 0f, 400f)
		},
		{
			"S-IND7 [SUP]",
			new Override(0.05f, 0f, 320f)
		},
		{
			"SIGNAL DMR",
			new Override(0.13f, 0f, 830f)
		},
		{
			"SL-DEFENDER",
			new Override(1.5f, 0f, 830f)
		},
		{
			"SUPERNOVA",
			new Override(0.07f, 0f, 940f)
		}
	};

	private static readonly Dictionary<Weapon, Original> origins = new Dictionary<Weapon, Original>();

	private static readonly HashSet<string> loggedEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private static float next;

	private static float nextPrune;

	private static bool active;

	public static bool Active => active;

	public static void Tick()
	{
		if (Time.unscaledTime < next)
		{
			return;
		}
		next = Time.unscaledTime + 0.5f;
		try
		{
			bool flag = RFOptGraphicsConfig.WeaponBalance;
			if (flag != active)
			{
				active = flag;
				if (!active)
				{
					RestoreAll();
				}
			}
			if (active)
			{
				ApplyAll();
				if (Time.unscaledTime >= nextPrune)
				{
					nextPrune = Time.unscaledTime + 10f;
					Prune();
				}
			}
		}
		catch
		{
		}
	}

	public static bool TryGet(Weapon w, out Override o)
	{
		o = default;
		if ((Object)(object)w == (Object)null)
		{
			return false;
		}
		return Table.TryGetValue(EntryName(w), out o);
	}

	private static string EntryName(Weapon w)
	{
		try
		{
			if (w.weaponEntry != null && !string.IsNullOrEmpty(w.weaponEntry.name))
			{
				return w.weaponEntry.name;
			}
			string text = ((Object)((Component)w).gameObject).name;
			if (text.EndsWith("(Clone)", StringComparison.Ordinal))
			{
				text = text.Substring(0, text.Length - 7).Trim();
			}
			return text;
		}
		catch
		{
			return "";
		}
	}

	private static void ApplyAll()
	{
		ActorManager instance = ActorManager.instance;
		if ((Object)(object)instance == (Object)null || instance.actors == null)
		{
			return;
		}
		for (int i = 0; i < instance.actors.Count; i++)
		{
			Actor val = instance.actors[i];
			if (!((Object)(object)val == (Object)null) && val.weapons != null)
			{
				for (int j = 0; j < val.weapons.Length; j++)
				{
					Apply(val.weapons[j]);
				}
			}
		}
	}

	private static void Apply(Weapon w)
	{
		if ((Object)(object)w == (Object)null || w.configuration == null || !TryGet(w, out var o))
		{
			return;
		}
		if (!origins.TryGetValue(w, out var value))
		{
			value = new Original
			{
				Cooldown = w.configuration.cooldown,
				Speed = w.projectileSpeed
			};
			origins[w] = value;
			if (loggedEntries.Add(EntryName(w)))
			{
				Debug.Log((object)("[RFOpt] balance " + EntryName(w) + " cd " + value.Cooldown.ToString("0.###") + "->" + o.Cooldown.ToString("0.###") + ((o.Damage > 0f) ? (" dmg->" + o.Damage.ToString("0.#")) : "") + ((o.Speed > 0f) ? (" speed->" + o.Speed.ToString("0")) : "")));
			}
		}
		if (o.Cooldown >= 0f)
		{
			w.configuration.cooldown = o.Cooldown;
		}
		if (o.Speed > 0f)
		{
			w.projectileSpeed = o.Speed;
		}
	}

	private static void RestoreAll()
	{
		int num = 0;
		foreach (KeyValuePair<Weapon, Original> origin in origins)
		{
			Weapon key = origin.Key;
			if (!((Object)(object)key == (Object)null) && key.configuration != null)
			{
				key.configuration.cooldown = origin.Value.Cooldown;
				key.projectileSpeed = origin.Value.Speed;
				num++;
			}
		}
		origins.Clear();
		loggedEntries.Clear();
		if (num > 0)
		{
			Debug.Log((object)("[RFOpt] balance restored " + num + " weapons"));
		}
	}

	private static void Prune()
	{
		List<Weapon> list = new List<Weapon>();
		foreach (KeyValuePair<Weapon, Original> origin in origins)
		{
			if ((Object)(object)origin.Key == (Object)null)
			{
				list.Add(origin.Key);
			}
		}
		for (int i = 0; i < list.Count; i++)
		{
			origins.Remove(list[i]);
		}
	}
}
