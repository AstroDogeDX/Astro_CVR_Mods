using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using ABI_RC.Core;
using ABI_RC.Core.UI;
using ABI_RC.Systems.GestureRecognition;
using ABI_RC.Systems.InputManagement;
using ABI_RC.Systems.PersonalPen;
using HarmonyLib;
using UnityEngine;

namespace Astro.SuperPersonalPen
{
    /// <summary>
    /// Pen juggling, a silly off-by-default bonus game (VR).
    /// Throwing the pen sends it tumbling for one second before it poofs away (QuickGestures.Throw). Summoning it with the
    /// point gesture mid-flight brings it back in front of you, still tumbling with its momentum, but the game's
    /// one-second timer keeps running. With juggling on, each mid-flight summon restarts that timer and scores a point.
    /// The round ends when the pen poofs or you catch it.
    /// </summary>
    internal static class PenJuggle
    {
        private const string HudCategory = "(Local) Client";
        private const string HudId = "SuperPersonalPen.Juggle";

        private static int _lastFlightFrame = -100;
        private static bool _resetTimer;
        private static int _score;

        private static bool InFlight => Time.frameCount - _lastFlightFrame <= 3;

        // Called from the throw loop every frame, with the flight time it's about to store. Returning 0 restarts the
        // one-second countdown.
        internal static float FlightTime(float time)
        {
            _lastFlightFrame = Time.frameCount;
            if (!_resetTimer) return time;
            _resetTimer = false;
            return 0f;
        }

        // Called just before the summon gesture moves the pen.
        internal static void OnSummon()
        {
            if (!Settings.Juggle.Value || !InFlight) return;
            PenController pen = PenManager.Instance?.LocalPen;
            if (pen == null || pen.Pickup.IsGrabbedByMe) return;

            _resetTimer = true;
            _score++;
            int best = Settings.JuggleBest.Value;
            string sub = _score > best ? "New best!" : $"Best: {best}";
            Hud($"Juggle x{_score}!", sub);
            Buzz(0.06f, 0.4f);
        }

        // Notices the round ending: the flight loop stops running once the pen poofs or is caught.
        internal static void Update()
        {
            if (_score == 0 || InFlight) return;

            PenController pen = PenManager.Instance?.LocalPen;
            bool caught = pen != null && pen.Pickup.IsGrabbedByMe;
            int score = _score;
            _score = 0;
            _resetTimer = false;

            int best = Settings.JuggleBest.Value;
            bool newBest = score > best;
            if (newBest) Settings.JuggleBest.Value = score;

            string headline = caught ? $"Caught! Score: {score}" : $"Poof! Score: {score}";
            Hud(headline, newBest ? "New best!" : $"Best: {best}");
            if (caught) Buzz(0.15f, 0.8f);
        }

        private static void Hud(string headline, string text)
        {
            if (CohtmlHud.Instance == null) return;
            CohtmlHud.Instance.ViewDropTextImmediate(HudCategory, headline, text, HudId, false);
        }

        private static void Buzz(float duration, float amplitude)
        {
            if (!Settings.Haptics.Value || CVRInputManager.Instance == null) return;
            CVRInputManager.Instance.Vibrate(0f, duration, 160f, amplitude, CVRHand.Left);
            CVRInputManager.Instance.Vibrate(0f, duration, 160f, amplitude, CVRHand.Right);
        }
    }

    [HarmonyPatch(typeof(QuickGestures), "SummonPen")]
    internal static class JuggleSummonPatch
    {
        private static void Prefix()
        {
            try { PenJuggle.OnSummon(); }
            catch (Exception e) { SuperPersonalPenMod.Log.Error("Pen juggle summon failed: " + e); }
        }
    }

    // The throw is an async method (QuickGestures.Throw). Its compiled state machine counts the flight time in a field
    // ("<time>5__11"): time += Time.deltaTime, then it poofs the pen once time reaches 1. This routes every store to that
    // field through PenJuggle.FlightTime, which can set it back to 0.
    [HarmonyPatch]
    internal static class JuggleThrowTimerPatch
    {
        private static MethodBase TargetMethod()
        {
            Type machine = typeof(QuickGestures).GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)
                .FirstOrDefault(t => t.Name.StartsWith("<Throw>"));
            if (machine == null) throw new MissingMemberException("QuickGestures", "<Throw> state machine");
            return AccessTools.Method(machine, "MoveNext");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo hook = AccessTools.Method(typeof(PenJuggle), nameof(PenJuggle.FlightTime));
            int hooked = 0;
            foreach (CodeInstruction ins in instructions)
            {
                if (ins.opcode == OpCodes.Stfld && ins.operand is FieldInfo f && f.FieldType == typeof(float)
                    && f.Name.StartsWith("<time>"))
                {
                    yield return new CodeInstruction(OpCodes.Call, hook);   // float -> float, just before the store
                    hooked++;
                }
                yield return ins;
            }
            if (hooked == 0) throw new MissingFieldException("QuickGestures <Throw> state machine", "<time>");
        }
    }
}
