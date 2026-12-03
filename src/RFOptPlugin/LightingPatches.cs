using HarmonyLib;
using UnityEngine;

// Runtime removal of the old lighting writers. All prefixes are no-ops unless
// RFOptLegacyLighting selected replace/hybrid for the current scene; legacy maps
// keep their authors' lighting untouched.
internal static class LightingPatches
{
    [HarmonyPatch(typeof(FPLightIntensity), "OnPreCull")]
    private static class FplPreCull
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressFpl; }
    }

    [HarmonyPatch(typeof(FPLightIntensity), "OnPostRender")]
    private static class FplPostRender
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressFpl; }
    }

    [HarmonyPatch(typeof(TimeOfDay), "StartGame")]
    private static class TodStartGame
    {
        private static bool Prefix()
        {
            if (!RFOptLegacyLighting.SuppressTimeOfDay) return true;
            RFOptLegacyLighting.OnTimeOfDayStart();
            return false;
        }
    }

    [HarmonyPatch(typeof(TimeOfDay), "ApplyDay")]
    private static class TodApplyDay
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressTimeOfDay; }
    }

    [HarmonyPatch(typeof(TimeOfDay), "ApplyNight")]
    private static class TodApplyNight
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressTimeOfDay; }
    }

    [HarmonyPatch(typeof(TimeOfDay), "ApplyMapEditorDay")]
    private static class TodApplyMapEditorDay
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressTimeOfDay; }
    }

    [HarmonyPatch(typeof(TimeOfDay), "ApplyAtmosphere")]
    private static class TodApplyAtmosphere
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressTimeOfDay; }
    }

    [HarmonyPatch(typeof(TimeOfDay), "ApplyNightvision")]
    private static class TodApplyNightvision
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressTimeOfDay; }
    }

    [HarmonyPatch(typeof(TimeOfDay), "ResetAtmosphere")]
    private static class TodResetAtmosphere
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressTimeOfDay; }
    }

    [HarmonyPatch(typeof(ReflectionProber), "SetupProbes")]
    private static class ProberSetup
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressProber; }
    }

    [HarmonyPatch(typeof(ReflectionProber), "SwitchToNightVision")]
    private static class ProberSwitchNight
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressProber; }
    }

    [HarmonyPatch(typeof(ReflectionProber), "Reset")]
    private static class ProberReset
    {
        private static bool Prefix() { return !RFOptLegacyLighting.SuppressProber; }
    }

    [HarmonyPatch(typeof(NightVision), "ToggleEnable")]
    private static class NightVisionToggle
    {
        private static bool Prefix(NightVision __instance)
        {
            if (!RFOptLegacyLighting.SuppressNightVision) return true;
            try { __instance.ForceDisable(); } catch { }
            return false;
        }
    }

    [HarmonyPatch(typeof(PostProcessingManager), "ApplyOptions")]
    private static class PpApplyOptions
    {
        private static void Postfix()
        {
            RFOptLegacyLighting.SuppressGamePp();
            RFOptLegacyLighting.ApplyShadowQuality();
        }
    }

    [HarmonyPatch(typeof(PostProcessingManager), "StartGame")]
    private static class PpStartGame
    {
        private static void Postfix() { RFOptLegacyLighting.SuppressGamePp(); }
    }

    [HarmonyPatch(typeof(GameManager), "UpdateSceneLight")]
    private static class GmUpdateSceneLight
    {
        private static void Postfix()
        {
            RFOptLegacyLighting.OnGameManagerLightUpdated();
            RFOptLegacyLighting.ApplyShadowQuality();
        }
    }

    [HarmonyPatch(typeof(GameManager), "StartGame")]
    private static class GmStartGame
    {
        private static void Prefix() { RFOptLegacyLighting.OnGameStart(); }
    }

    // Vanilla MimicCamera copies the FP camera's enabled state to the viewmodel
    // camera in LateUpdate. That re-enables the VM camera after RFOptUnifiedFp
    // disables it in Update, so the FP gun kept being rendered by its own camera.
    // Only skip the MimicCamera that belongs to the viewmodel camera: the
    // Background Camera (layer 19) also uses MimicCamera and must keep following
    // the main camera, otherwise the backdrop slides with the view.
    [HarmonyPatch(typeof(MimicCamera), "LateUpdate")]
    private static class MimicCameraSkipUnified
    {
        private static bool Prefix(MimicCamera __instance)
        {
            if (!RFOptUnifiedFp.Applied) return true;
            try
            {
                var fps = LocalPlayer.controller as FpsActorController;
                if (fps != null && fps.fpViewModelCamera != null && __instance != null &&
                    __instance.camera == fps.fpViewModelCamera)
                    return false;
            }
            catch { }
            return true;
        }
    }
}
