using System;
using System.IO;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

[BepInPlugin("local.rfopt.smoothmotion", "RFOpt Driver Frame Generation", "1.1.0")]
[BepInDependency("rfopt.workshop")]
public sealed class FrameGenerationMenu : BaseUnityPlugin
{
    static Dropdown row;
    static string exe, hint;
    static bool checkedDriver;
    static int mode;
    static ManualLogSource log;

    internal static bool SupportedGeForce(string device)
    {
        return Regex.IsMatch(device ?? "", @"\bGeForce\s+RTX\s+[45]\d{3}(?=\s|Ti|SUPER|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
    internal static string DriverHint(GraphicsDeviceType api, int vendor, string device)
    {
        if (api != GraphicsDeviceType.Direct3D11) return "Requires Windows Direct3D 11";
        if (vendor == 0x1002 || vendor == 0x1022) return "Adrenalin: check AFMF";
        if (vendor == 0x10de && SupportedGeForce(device)) return null;
        return "No supported driver option";
    }
    static void CheckDriver()
    {
        if (checkedDriver) return;
        checkedDriver = true;
        hint = DriverHint(SystemInfo.graphicsDeviceType, SystemInfo.graphicsDeviceVendorID, SystemInfo.graphicsDeviceName);
        if (hint == null)
        {
            try { mode = SmoothMotion.ControlMode(exe); hint = null; }
            catch (Exception e)
            {
                hint = "NVIDIA App: Smooth Motion";
                log.LogInfo("In-game driver control unavailable: " + e.GetBaseException().Message);
            }
        }
        log.LogInfo(hint ?? ("Smooth Motion profile available; saved mode=" + mode));
    }
    static void AfterInject()
    {
        if (row || !Options.instance) return;
        foreach (var template in Options.instance.GetComponentsInChildren<OptionDropdown>(true))
        {
            if ((int)template.id != 0 || !template.enabled) continue;
            CheckDriver();
            var labels = hint == null ? new[] { "Driver default", "Off", "2x (Smooth Motion)" } : new[] { hint };
            var clone = AccessTools.Method(typeof(RFOptVideoMenu), "CloneRow");
            row = (Dropdown)clone.Invoke(null, new object[] {template, "Driver Frame Generation", labels, hint == null ? mode : 0});
            if (!row) return;
            row.onValueChanged = new Dropdown.DropdownEvent();
            row.interactable = hint == null;
            if (hint != null) return;
            var label = row.transform.parent.GetComponent<Text>();
            row.onValueChanged.AddListener(delegate(int next)
            {
                try
                {
                    SmoothMotion.ProfileMode(exe, next);
                    int saved = SmoothMotion.ProfileMode(exe, -1);
                    if (saved != next) throw new InvalidOperationException("Driver readback mismatch");
                    mode = saved;
                    label.text = "Frame Generation (restart game)";
                }
                catch (Exception e)
                {
                    row.SetValueWithoutNotify(mode);
                    label.text = "Frame Generation (check NVIDIA App)";
                    log.LogWarning(e.Message);
                }
            });
            return;
        }
    }
    void Awake()
    {
        log = Logger;
        exe = Path.Combine(Paths.GameRootPath, "ravenfield.exe");
        new Harmony("local.rfopt.smoothmotion").Patch(AccessTools.Method(typeof(RFOptVideoMenu), "Inject"),
            postfix: new HarmonyMethod(typeof(FrameGenerationMenu), "AfterInject"));
    }
}
