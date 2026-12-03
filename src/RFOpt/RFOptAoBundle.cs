using System;
using System.IO;
using UnityEngine;

public static class RFOptAoBundle
{
	public static Shader Shader;

	public static Shader TrailShader;

	public static Shader SmokeShader;

	private static bool tried;

	private static AssetBundle bundle;

	public static void EnsureLoaded()
	{
		if (tried)
		{
			return;
		}
		tried = true;
		string[] array = new string[3] { "rfoptao", "RFOptAO.bundle", "rfoptao.bundle" };
		string directoryName = Path.GetDirectoryName(Application.dataPath);
		string path = Application.dataPath + "/Managed";
		for (int i = 0; i < array.Length; i++)
		{
			string text = Path.Combine(directoryName, array[i]);
			if (!File.Exists(text))
			{
				text = Path.Combine(path, array[i]);
			}
			if (!File.Exists(text))
			{
				continue;
			}
			try
			{
				bundle = AssetBundle.LoadFromFile(text);
				if ((Object)(object)bundle == (Object)null)
				{
					continue;
				}
				Shader[] array2 = bundle.LoadAllAssets<Shader>();
				if (array2 != null)
				{
					foreach (Shader val in array2)
					{
						if (!((Object)(object)val == (Object)null))
						{
							string name = ((Object)val).name;
							if (name.Contains("RFOpt/AO"))
							{
								Shader = val;
							}
							else if (name.Contains("RFOpt/Trail"))
							{
								TrailShader = val;
							}
							else if (name.Contains("RFOpt/Smoke"))
							{
								SmokeShader = val;
							}
						}
					}
				}
				Debug.Log((object)("[RFOpt] ao bundle=" + array[i] + " shader=" + (((Object)(object)Shader != (Object)null) ? ((Object)Shader).name : "none") + " trail=" + (((Object)(object)TrailShader != (Object)null) ? ((Object)TrailShader).name : "none") + " smoke=" + (((Object)(object)SmokeShader != (Object)null) ? ((Object)SmokeShader).name : "none")));
				if (!((Object)(object)Shader != (Object)null) && !((Object)(object)TrailShader != (Object)null))
				{
					continue;
				}
				return;
			}
			catch (Exception ex)
			{
				Debug.Log((object)("[RFOpt] ao bundle load failed " + array[i] + " " + ex.GetType().Name));
			}
		}
		Debug.Log((object)"[RFOpt] ao bundle absent, using Hidden/SSAO");
	}
}
