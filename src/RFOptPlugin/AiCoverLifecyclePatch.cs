using System;
using HarmonyLib;
using UnityEngine;

[HarmonyPatch(typeof(AiActorController), "Update")]
internal static class AiCoverLifecyclePatch
{
    private static AccessTools.FieldRef<AiActorController, CoverPoint> coverRef;
    private static bool refsReady;

    private static void InitRefs()
    {
        if (refsReady) return;
        refsReady = true;
        try
        {
            coverRef = AccessTools.FieldRefAccess<AiActorController, CoverPoint>(
                AccessTools.Field(typeof(AiActorController), "cover"));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RFOpt] cover lifecycle refs unavailable: " + e.GetType().Name);
        }
    }

    private static void Postfix(AiActorController __instance)
    {
        if (!RFOptPerf.ProfileEnabled || __instance == null) return;
        InitRefs();
        if (coverRef == null) return;
        try
        {
            CoverPoint cover = coverRef(__instance);
            if (cover == null || __instance.actor == null) return;
            float distance = Vector3.Distance(__instance.actor.Position(), cover.position);
            if (distance <= 4f) return;

            if (__instance.IsInCover())
            {
                __instance.LeaveCover();
                return;
            }
            if (!__instance.HasPath())
            {
                __instance.LeaveCover();
                return;
            }
            if (Vector3.Distance(__instance.PathEndPoint(), cover.position) > 4f)
            {
                __instance.LeaveCover();
            }
        }
        catch
        {
        }
    }
}