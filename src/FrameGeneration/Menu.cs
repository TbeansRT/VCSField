using System;
using System.IO;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

[BepInPlugin("local.rfopt.smoothmotion", "RFOpt NVIDIA Frame Generation", "1.0.0")]
[BepInDependency("rfopt.workshop")]
public sealed class FrameGenerationMenu : BaseUnityPlugin
{
    static Dropdown row;
    static string exe;
    static void AfterInject()
    {
        if (row || !Options.instance) return;
        foreach (var template in Options.instance.GetComponentsInChildren<OptionDropdown>(true))
        {
            if ((int)template.id != 0 || !template.enabled) continue;
            string[] labels = { "Driver default", "Off", "2x (Smooth Motion)" };
            var clone = AccessTools.Method(typeof(RFOptVideoMenu), "CloneRow");
            row = (Dropdown)clone.Invoke(null, new object[] {template, "NVIDIA Frame Generation", labels, 0});
            if (!row) return;
            var label = row.transform.parent.GetComponent<Text>();
            row.onValueChanged = new Dropdown.DropdownEvent();
            try
            {
                int mode = SmoothMotion.ProfileMode(exe, -1);
                row.SetValueWithoutNotify(mode);
                label.text = "NVIDIA Frame Generation (4x unavailable)";
                row.onValueChanged.AddListener(delegate(int next)
                {
                    try
                    {
                        SmoothMotion.ProfileMode(exe, next);
                        mode = SmoothMotion.ProfileMode(exe, -1);
                        if (mode != next) throw new InvalidOperationException("Driver readback mismatch");
                        label.text = "NVIDIA Frame Generation (restart game)";
                    }
                    catch (Exception e)
                    {
                        row.SetValueWithoutNotify(mode);
                        label.text = "NVIDIA Frame Generation (save failed)";
                        Debug.LogWarning("[RFOpt FG] " + e.Message);
                    }
                });
                Debug.Log("[RFOpt FG] video menu ready, profile mode=" + mode);
            }
            catch (Exception e)
            {
                row.interactable = false;
                label.text = "NVIDIA Frame Generation (driver unavailable)";
                Debug.LogWarning("[RFOpt FG] " + e.Message);
            }
            return;
        }
    }
    void Awake()
    {
        if (SystemInfo.graphicsDeviceVendorID != 0x10de ||
            SystemInfo.graphicsDeviceName.IndexOf("RTX 50", StringComparison.OrdinalIgnoreCase) < 0) return;
        exe = Path.Combine(Paths.GameRootPath, "ravenfield.exe");
        new Harmony("local.rfopt.smoothmotion").Patch(AccessTools.Method(typeof(RFOptVideoMenu), "Inject"),
            postfix: new HarmonyMethod(typeof(FrameGenerationMenu), "AfterInject"));
    }
}
