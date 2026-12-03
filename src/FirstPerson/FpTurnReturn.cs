using System.Collections.Generic;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx;
using HarmonyLib;
using UnityEngine;

[BepInPlugin("local.rfopt.fp-turn-return", "RFOpt First Person Turn Return", "1.0.0")]
public sealed class FpTurnReturn : BaseUnityPlugin
{
    private Harmony hooks;
    private static BepInEx.Logging.ManualLogSource log;
    private static readonly ConditionalWeakTable<Spring, TurnMotion> motions = new ConditionalWeakTable<Spring, TurnMotion>();
    private static TurnMotion current;

    private void Awake()
    {
        log = Logger;
        hooks = new Harmony("local.rfopt.fp-turn-return");
        hooks.Patch(AccessTools.Method(typeof(PlayerFpParent), "FixedUpdate"),
            transpiler: new HarmonyMethod(typeof(FpTurnReturn), "PatchTurn"));
        hooks.Patch(AccessTools.Method(typeof(PlayerFpParent), "ResetRecoil"),
            postfix: new HarmonyMethod(typeof(FpTurnReturn), "Reset"));
    }

    private void OnDestroy() { if (hooks != null) hooks.UnpatchSelf(); }

    private static void Reset(Spring ___rotationSpring)
    {
        if (___rotationSpring != null) motions.Remove(___rotationSpring);
    }

    private static IEnumerable<CodeInstruction> PatchTurn(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var rotation = AccessTools.Field(typeof(PlayerFpParent), "rotationSpring");
        var position = AccessTools.Field(typeof(Spring), "position");
        var update = AccessTools.Method(typeof(Spring), "Update");
        var x = AccessTools.Field(typeof(Vector2), "x");
        var y = AccessTools.Field(typeof(Vector2), "y");
        int advance = -1, pitch = -1, yaw = -1, matches = 0;
        bool addingTurn = false;
        for (int i = 1; i < code.Count; i++)
        {
            if (code[i-1].LoadsField(rotation) && code[i].Calls(update)) { advance = i; matches++; }
            if (code[i-1].LoadsField(rotation) && code[i].opcode == OpCodes.Dup &&
                i + 1 < code.Count && code[i+1].LoadsField(position)) addingTurn = true;
            if (!addingTurn) continue;
            if (code[i].StoresField(position)) addingTurn = false;
            else if (code[i].opcode == OpCodes.Mul && code[i-1].LoadsField(x)) { pitch = i; matches++; }
            else if (code[i].opcode == OpCodes.Mul && code[i-1].LoadsField(y)) { yaw = i; matches++; }
        }
        if (matches != 3 || advance < 0 || pitch <= advance || yaw <= advance)
        {
            log.LogWarning("Unrecognized first-person turn input. Using native weapon motion.");
            return code;
        }
        foreach (int i in new[] { advance, pitch, yaw }) code[i].opcode = OpCodes.Call;
        code[advance].operand = AccessTools.Method(typeof(FpTurnReturn), "Advance");
        code[pitch].operand = AccessTools.Method(typeof(FpTurnReturn), "Pitch");
        code[yaw].operand = AccessTools.Method(typeof(FpTurnReturn), "Yaw");
        log.LogInfo("First-person pitch and yaw return attached.");
        return code;
    }

    private static void Advance(Spring spring)
    {
        current = motions.GetOrCreateValue(spring);
        current.Step(spring);
    }

    private static float Pitch(float gain, float delta) { return current.Input(0, gain * delta); }
    private static float Yaw(float gain, float delta) { return current.Input(1, gain * delta); }

    private sealed class TurnMotion
    {
        public TurnMotion() { }
        private Vector3 offset, velocity;
        private Vector2 lastInput;
        private Vector2Int lastFrame;

        internal float Input(int axis, float amount)
        {
            offset[axis] += amount;
            if (Mathf.Abs(amount) > 0.00005f)
            {
                lastInput[axis] = Time.fixedTime;
                lastFrame[axis] = Time.frameCount;
            }
            return amount;
        }

        private bool Released(int axis)
        {
            // Fixed ticks can run more often than mouse input arrives on rendered frames.
            return Time.fixedTime - lastInput[axis] >= .035f && unchecked(Time.frameCount - lastFrame[axis]) > 1;
        }

        internal void Step(Spring spring)
        {
            if (offset.sqrMagnitude + velocity.sqrMagnitude < 1e-10f)
            {
                offset = velocity = Vector3.zero;
                spring.Update();
                return;
            }
            var start = spring.position;
            var speed = spring.velocity;
            // A turn and recoil share this bounded spring. Its no-turn result isolates
            // recoil, landing and other impulses even at the native travel limits.
            spring.position = start - offset;
            spring.velocity = speed - velocity;
            spring.Update();
            var physicalPosition = spring.position;
            var physicalVelocity = spring.velocity;

            float loss = 1f - Mathf.Exp(-2.5f * Time.deltaTime);
            var release = new Vector3(Released(0) ? loss : 0f, Released(1) ? loss : 0f, 0f);
            spring.position = start - Vector3.Scale(offset, release);
            spring.velocity = speed - Vector3.Scale(velocity, release);
            spring.Update();
            offset = spring.position - physicalPosition;
            velocity = spring.velocity - physicalVelocity;
        }
    }
}
