using System;
using HarmonyLib;
using Lua;
using UnityEngine;

[HarmonyPatch(typeof(Destructible), "Die")]
internal static class DestructibleDeathEventGuardPatch
{
    private static void Prefix(Destructible __instance)
    {
        if (!RFOptPerf.ProfileEnabled || __instance == null || __instance.onDeath != null) return;
        try
        {
            __instance.onDeath = Lua.RavenscriptManager.events.CreateEvent<DamageInfo>();
            Debug.LogWarning("[RFOpt] destructible death event was null: " + __instance.name);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RFOpt] destructible death event guard failed: " + e.GetType().Name);
        }
    }
}