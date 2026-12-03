using System;
using HarmonyLib;
using UnityEngine;

[HarmonyPatch(typeof(AiActorController), "Goto", new Type[] { typeof(Vector3), typeof(bool) })]
internal static class AiMeleeDestinationPatch
{
    private static void Prefix(AiActorController __instance, ref Vector3 destination)
    {
        if (!RFOptPerf.ProfileEnabled || __instance == null || __instance.actor == null) return;
        try
        {
            Actor target = __instance.GetTarget();
            if (target == null || target.dead || !__instance.HasSpottedTarget()) return;
            Weapon weapon = __instance.actor.activeWeapon;
            if (weapon == null || !weapon.IsMeleeWeapon()) return;

            Vector3 buggy = target.Position() - __instance.actor.transform.forward;
            if ((destination - buggy).sqrMagnitude < 0.0004f)
            {
                destination = target.Position();
            }
        }
        catch
        {
        }
    }
}