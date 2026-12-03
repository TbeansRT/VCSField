using System;
using HarmonyLib;
using UnityEngine;

[HarmonyPatch(typeof(AiActorController), nameof(AiActorController.ExtrapolateLastSeenTargetPosition))]
internal static class AiPursuitExtrapolationPatch
{
    private static AccessTools.FieldRef<AiActorController, Vector3> lastPosition;
    private static AccessTools.FieldRef<AiActorController, Vector3> lastVelocity;
    private static AccessTools.FieldRef<AiActorController, float> lastTimestamp;
    private static bool refsReady;

    private static void InitRefs()
    {
        if (refsReady) return;
        refsReady = true;
        try
        {
            Type type = typeof(AiActorController);
            lastPosition = AccessTools.FieldRefAccess<AiActorController, Vector3>(AccessTools.Field(type, "lastSeenTargetPosition"));
            lastVelocity = AccessTools.FieldRefAccess<AiActorController, Vector3>(AccessTools.Field(type, "lastSeenTargetVelocity"));
            lastTimestamp = AccessTools.FieldRefAccess<AiActorController, float>(AccessTools.Field(type, "lastSeenTargetTimestamp"));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RFOpt] pursuit refs unavailable: " + e.GetType().Name);
        }
    }

    private static void Postfix(AiActorController __instance, float extrapolationTime, ref Vector3 __result)
    {
        if (!RFOptPerf.ProfileEnabled || __instance == null) return;
        InitRefs();
        if (lastPosition == null || lastVelocity == null || lastTimestamp == null) return;
        try
        {
            float lost = Mathf.Clamp(Time.time - lastTimestamp(__instance), 0f, 2f);
            __result = lastPosition(__instance) + lastVelocity(__instance) * (lost + extrapolationTime);
        }
        catch
        {
        }
    }
}