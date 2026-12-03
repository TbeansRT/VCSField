using System;
using BepInEx;
using HarmonyLib;

[assembly: System.Reflection.AssemblyVersion(RFOptPerf.Version)]
[assembly: System.Reflection.AssemblyFileVersion(RFOptPerf.Version + ".0")]
[assembly: System.Reflection.AssemblyInformationalVersion(RFOptPerf.Version)]

[BepInPlugin("rfopt.workshop", "RFOpt", RFOptPerf.Version)]
[BepInProcess("ravenfield.exe")]
public class RFOptPlugin : BaseUnityPlugin
{
    private Harmony harmony;

    private void Awake()
    {
        Logger.LogInfo("RFOpt plugin awake: " + RFOptPerf.Version);
        Logger.LogInfo("Rendering GPU: " + UnityEngine.SystemInfo.graphicsDeviceName + " ["
            + UnityEngine.SystemInfo.graphicsDeviceVendorID.ToString("X4") + ":"
            + UnityEngine.SystemInfo.graphicsDeviceID.ToString("X4") + "] " + UnityEngine.SystemInfo.graphicsDeviceVersion
            + "; motion vectors=" + RFOptGpu.MotionVectors + "; compute=" + UnityEngine.SystemInfo.supportsComputeShaders);
        try
        {
            harmony = new Harmony("rfopt.workshop");
            harmony.PatchAll();
            Logger.LogInfo("RFOpt Harmony patches applied");
        }
        catch (Exception e)
        {
            Logger.LogError("RFOpt Harmony patch failed: " + e);
        }
        try
        {
            gameObject.AddComponent<RFOptCasingMotionBlurFix>();
            Logger.LogInfo("RFOpt casing motion blur fix attached");
        }
        catch (Exception e)
        {
            Logger.LogError("RFOpt casing motion blur fix failed: " + e);
        }
    }

    private void Update()
    {
        try { RFOptPerf.Tick(); }
        catch (Exception e) { Logger.LogError("RFOpt tick failed: " + e); }
    }

    private void OnDestroy()
    {
        try { if (harmony != null) harmony.UnpatchSelf(); } catch { }
    }
}


