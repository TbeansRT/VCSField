using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

// Runtime equivalents of the IL patches in RFOpt.Patch. Requires the vanilla
// (unpatched) Assembly-CSharp; do not combine with the patched game assembly.
internal static class PatchUtil
{
    internal static bool IsCall(CodeInstruction c, Type type, string name)
    {
        if (c.opcode != OpCodes.Call && c.opcode != OpCodes.Callvirt) return false;
        var m = c.operand as MethodInfo;
        return m != null && m.Name == name && m.DeclaringType == type;
    }

    internal static bool IsField(CodeInstruction c, Type type, string name)
    {
        if (c.opcode != OpCodes.Ldfld && c.opcode != OpCodes.Ldflda) return false;
        var f = c.operand as FieldInfo;
        return f != null && f.Name == name && f.DeclaringType == type;
    }

    internal static CodeInstruction Call(Type type, string name)
    {
        return new CodeInstruction(OpCodes.Call, AccessTools.Method(type, name));
    }

    internal static CodeInstruction Callvirt(Type type, string name)
    {
        return new CodeInstruction(OpCodes.Callvirt, AccessTools.Method(type, name));
    }
}

[HarmonyPatch(typeof(PlayerFpParent), "FixedUpdate")]
internal static class AimCurvePatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        for (int i = 0; i < list.Count - 1; i++)
        {
            if (PatchUtil.IsCall(list[i], typeof(Mathf), "MoveTowards") &&
                PatchUtil.IsField(list[i + 1], typeof(PlayerFpParent), "fovRatio"))
            {
                list[i] = new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(RFOptAimCurve), nameof(RFOptAimCurve.Move)));
                break;
            }
        }
        return list;
    }
}

[HarmonyPatch(typeof(PlayerFpParent), "ApplyRecoil")]
internal static class PlayerRecoilPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        for (int i = 1; i < list.Count; i++)
        {
            if (list[i].opcode == OpCodes.Callvirt &&
                list[i].operand is MethodInfo m && m.Name == "AddVelocity" &&
                m.DeclaringType == typeof(Spring) &&
                (list[i - 1].opcode == OpCodes.Ldarg_1 ||
                 (list[i - 1].opcode == OpCodes.Ldarg && list[i - 1].operand is int a && a == 1)))
            {
                list.Insert(i, new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(RFOptRecoilTuning), nameof(RFOptRecoilTuning.SpringImpulse))));
                i++;
            }
            else if (list[i].opcode == OpCodes.Ldc_R4 &&
                     list[i].operand is float f && Math.Abs(f - 100f) < 0.001f &&
                     i + 1 < list.Count && list[i + 1].opcode == OpCodes.Call &&
                     list[i + 1].operand is MethodInfo mul && mul.Name == "op_Multiply")
            {
                list[i] = new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(RFOptRecoilTuning), nameof(RFOptRecoilTuning.RotationGain)));
            }
        }
        return list;
    }
}

[HarmonyPatch(typeof(PlayerFpParent), "KickCamera")]
internal static class PlayerKickPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            if (PatchUtil.IsCall(list[i], typeof(TimedAction), "Start"))
            {
                list[i] = new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(RFOptRecoilTuning), nameof(RFOptRecoilTuning.KickDuration)));
                list.Insert(i + 1, new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(TimedAction), "StartLifetime")));
                break;
            }
        }
        return list;
    }
}

[HarmonyPatch(typeof(Weapon), "ApplyRecoil")]
internal static class WeaponImpulsePatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].opcode == OpCodes.Callvirt && list[i].operand is MethodInfo m &&
                m.Name == "ApplyRecoil" && m.DeclaringType == typeof(Actor))
            {
                var insert = new List<CodeInstruction>
                {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    PatchUtil.Callvirt(typeof(Weapon), "UserIsPlayer"),
                    new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(RFOptRecoilTuning), nameof(RFOptRecoilTuning.Impulse)))
                };
                list.InsertRange(i, insert);
                break;
            }
        }
        return list;
    }
}

[HarmonyPatch(typeof(Weapon), "Shoot")]
internal static class WeaponSpreadTimingPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            if (PatchUtil.IsField(list[i], typeof(Weapon.Configuration), "followupSpreadGain"))
            {
                list.InsertRange(i + 1, new[]
                {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    PatchUtil.Callvirt(typeof(Weapon), "UserIsPlayer"),
                    new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(RFOptRecoilTuning), nameof(RFOptRecoilTuning.Grow)))
                });
                break;
            }
        }
        for (int i = 0; i < list.Count; i++)
        {
            if (PatchUtil.IsField(list[i], typeof(Weapon.Configuration), "followupSpreadStayTime"))
            {
                list.InsertRange(i + 1, new[]
                {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    PatchUtil.Callvirt(typeof(Weapon), "UserIsPlayer"),
                    new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(RFOptRecoilTuning), nameof(RFOptRecoilTuning.Stay)))
                });
                break;
            }
        }
        return list;
    }
}

[HarmonyPatch(typeof(Weapon), "Update")]
internal static class WeaponSpreadRecoveryPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            if (PatchUtil.IsField(list[i], typeof(Weapon), "followupSpreadDissipateRate"))
            {
                list[i] = new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(RFOptRecoilTuning), nameof(RFOptRecoilTuning.DissipateRate)));
                break;
            }
        }
        return list;
    }
}

[HarmonyPatch(typeof(AiActorController), "ApplyRecoil")]
internal static class AiRecoilPatch
{
    private static bool Prefix(AiActorController __instance, Vector3 impulse)
    {
        return !RFOptAiRecoil.TryApply(__instance, impulse);
    }
}

[HarmonyPatch(typeof(AiActorController), "FacingDirection")]
internal static class AiFacingPatch
{
    private static void Postfix(AiActorController __instance, ref Vector3 __result)
    {
        __result = RFOptAiRecoil.Adjust(__instance, __result);
    }
}

[HarmonyPatch(typeof(ActorManager), "DoCanSeeCheck")]
internal static class AiSightGatePatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator il)
    {
        var list = instructions.ToList();
        for (int i = 0; i < list.Count - 1; i++)
        {
            if (PatchUtil.IsCall(list[i], typeof(Vector3), "Distance") &&
                list[i + 1].opcode == OpCodes.Stind_R4)
            {
                var skip = il.DefineLabel();
                if (i + 2 < list.Count) list[i + 2].labels.Add(skip);
                var insert = new List<CodeInstruction>
                {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(OpCodes.Ldarg_2),
                    new CodeInstruction(OpCodes.Ldind_R4),
                    new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RFOptAiGate), "CanSkipFarSight")),
                    new CodeInstruction(OpCodes.Brfalse, skip),
                    new CodeInstruction(OpCodes.Ldc_I4_0),
                    new CodeInstruction(OpCodes.Ret)
                };
                list.InsertRange(i + 2, insert);
                break;
            }
        }
        for (int i = 0; i < list.Count - 1; i++)
        {
            if (list[i].opcode == OpCodes.Ldc_I4_2 &&
                (list[i + 1].opcode == OpCodes.Blt || list[i + 1].opcode == OpCodes.Blt_S))
            {
                list[i] = new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(RFOptAiGate), "SightSamples"));
                break;
            }
        }
        return list;
    }
}

[HarmonyPatch(typeof(ActorManager), "GetNextTargetOfActor")]
internal static class AiNextTargetPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        for (int i = 0; i < list.Count - 1; i++)
        {
            if (list[i].opcode == OpCodes.Ldelem_Ref && list[i + 1].opcode == OpCodes.Ret)
            {
                list.InsertRange(i + 1, new[]
                {
                    new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(RFOptAiGate), "FilterNextTarget")),
                    new CodeInstruction(OpCodes.Castclass, typeof(Actor))
                });
                break;
            }
        }
        return list;
    }
}

[HarmonyPatch(typeof(AiActorController), "Awake")]
internal static class AiFocusPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var list = instructions.ToList();
        var nested = typeof(AiActorController).GetNestedType("AiParameters");
        if (nested == null) return list;
        var infantry = AccessTools.Field(nested, "FOCUS_DISTANCE_GAIN_INFANTRY");
        var vehicles = AccessTools.Field(nested, "FOCUS_DISTANCE_GAIN_VEHICLES");
        var huge = AccessTools.Field(nested, "FOCUS_DISTANCE_GAIN_HUGE_VEHICLES");
        if (infantry == null || vehicles == null || huge == null) return list;
        int seen = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i].opcode == OpCodes.Ldfld && list[i].operand is FieldInfo f &&
                f.Name == "FOCUS_DISTANCE_GAIN_INFANTRY")
            {
                seen++;
                if (seen == 2) list[i].operand = vehicles;
                else if (seen == 3) list[i].operand = huge;
            }
        }
        return list;
    }
}
