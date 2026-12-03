using System;
using HarmonyLib;
using UnityEngine;

[HarmonyPatch(typeof(AiActorController), "Update")]
internal static class AiTurnRatePatch
{
    private static AccessTools.FieldRef<AiActorController, Quaternion> lookRotation;
    private static AccessTools.FieldRef<AiActorController, Vector3> targetLookDirection;
    private static bool refsReady;

    private static void InitRefs()
    {
        if (refsReady) return;
        refsReady = true;
        try
        {
            lookRotation = AccessTools.FieldRefAccess<AiActorController, Quaternion>(
                AccessTools.Field(typeof(AiActorController), "lookRotation"));
            targetLookDirection = AccessTools.FieldRefAccess<AiActorController, Vector3>(
                AccessTools.Field(typeof(AiActorController), "targetLookDirection"));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RFOpt] ai turn refs unavailable: " + e.GetType().Name);
        }
        if (lookRotation != null && targetLookDirection != null)
        {
            Debug.Log("[RFOpt] ai turn refs ready speed=" + RFOptAiTuning.TurnSpeed.ToString("0"));
        }
    }

    private static void Postfix(AiActorController __instance)
    {
        if (!RFOptAiTuning.TurnEnabled || __instance == null) return;
        if (Time.deltaTime <= 0f || Time.timeScale <= 0f) return;
        InitRefs();
        if (lookRotation == null || targetLookDirection == null) return;
        try
        {
            if (__instance.actor == null || __instance.actor.dead) return;
            if (__instance.actor.IsSeated()) return;
            if (!__instance.IsAlert() || !__instance.HasSpottedTarget()) return;
            Vector3 direction = targetLookDirection(__instance);
            if (direction.sqrMagnitude < 0.0001f) return;
            Quaternion to = Quaternion.LookRotation(direction);
            lookRotation(__instance) = Quaternion.RotateTowards(
                lookRotation(__instance), to, RFOptAiTuning.TurnSpeed * Time.deltaTime);
        }
        catch
        {
        }
    }
}

[HarmonyPatch(typeof(AiActorController), nameof(AiActorController.FindCoverAwayFrom))]
internal static class AiCoverAwayPatch
{
    private static bool Prefix(AiActorController __instance, Vector3 point, ref bool __result)
    {
        if (!RFOptPerf.ProfileEnabled) return true;
        try
        {
            __instance.LeaveCover();
            CoverManager manager = CoverManager.instance;
            CoverPoint cover = manager != null ? manager.ClosestVacantCoveringAwayFrom(point) : null;
            __result = cover != null && __instance.EnterCover(cover);
            return false;
        }
        catch
        {
            return true;
        }
    }
}
