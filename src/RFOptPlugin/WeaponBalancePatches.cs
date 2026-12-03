using HarmonyLib;
using UnityEngine;

// Applies the per-weapon balance overrides to projectiles. Speed and damage live on
// shared projectile prefabs, so they are resolved per firing weapon instead of
// editing the prefabs.
internal static class WeaponBalancePatches
{
    [HarmonyPatch(typeof(Projectile), "StartTravelling")]
    private static class ProjectileStartTravelling
    {
        private static void Postfix(Projectile __instance)
        {
            if (!RFOptWeaponBalance.Active || __instance == null || __instance.sourceWeapon == null) return;
            if (__instance.sourceWeapon.parentWeapon != null) return; // underbarrel/subweapon
            RFOptWeaponBalance.Override o;
            if (!RFOptWeaponBalance.TryGet(__instance.sourceWeapon, out o) || o.Speed <= 0f) return;
            Vector3 v = __instance.transform.forward * o.Speed;
            if (__instance.configuration != null && __instance.configuration.inheritVelocity && __instance.killCredit != null)
                v += __instance.killCredit.Velocity();
            __instance.velocity = v;
        }
    }

    [HarmonyPatch(typeof(Projectile), "Damage")]
    private static class ProjectileDamage
    {
        private static void Postfix(Projectile __instance, ref float __result)
        {
            if (!RFOptWeaponBalance.Active || __instance == null || __instance.sourceWeapon == null) return;
            if (__instance.sourceWeapon.parentWeapon != null) return;
            RFOptWeaponBalance.Override o;
            if (!RFOptWeaponBalance.TryGet(__instance.sourceWeapon, out o) || o.Damage <= 0f) return;
            float baseDmg = __instance.configuration != null ? __instance.configuration.damage : 0f;
            if (baseDmg > 0f) __result *= o.Damage / baseDmg;
        }
    }

    [HarmonyPatch(typeof(Projectile), "BalanceDamage")]
    private static class ProjectileBalanceDamage
    {
        private static void Postfix(Projectile __instance, ref float __result)
        {
            if (!RFOptWeaponBalance.Active || __instance == null || __instance.sourceWeapon == null) return;
            if (__instance.sourceWeapon.parentWeapon != null) return;
            RFOptWeaponBalance.Override o;
            if (!RFOptWeaponBalance.TryGet(__instance.sourceWeapon, out o) || o.Damage <= 0f) return;
            float baseDmg = __instance.configuration != null ? __instance.configuration.damage : 0f;
            if (baseDmg > 0f) __result *= o.Damage / baseDmg;
        }
    }

    [HarmonyPatch(typeof(Weapon), "OnProjectilePrefabChanged")]
    private static class WeaponProjectileSpeed
    {
        private static void Postfix(Weapon __instance)
        {
            if (!RFOptWeaponBalance.Active || __instance == null || __instance.parentWeapon != null) return;
            RFOptWeaponBalance.Override o;
            if (RFOptWeaponBalance.TryGet(__instance, out o) && o.Speed > 0f)
                __instance.projectileSpeed = o.Speed;
        }
    }
}
