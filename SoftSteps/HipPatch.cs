using ABI_RC.Core.Player;
using HarmonyLib;
using RootMotion.FinalIK;
using UnityEngine;

namespace Astro.SoftSteps;

// Run after the entire spine solve, including frames where CVR skips pelvis
// tracking. Both sides of the switch must pass through the same hook.
[HarmonyPatch(typeof(IKSolverVR.Spine), nameof(IKSolverVR.Spine.Solve))]
internal static class HipPatch
{
    private static IKSolverVR.Spine _pending;
    private static int _pendingFrame;
    private static bool _moving;

    private static IKSolverVR.Spine _lastSpine;
    private static int _lastFrame;
    private static bool _wasMoving;
    private static float _progress;
    private static Quaternion[] _last = Array.Empty<Quaternion>();
    private static Quaternion[] _start = Array.Empty<Quaternion>();

    internal static void Schedule(IKSolverVR.Spine spine, bool moving)
    {
        _pending = spine;
        _pendingFrame = Time.frameCount;
        _moving = moving;
    }

    private static void Postfix(IKSolverVR.Spine __instance)
    {
        if (__instance != _pending) return;
        _pending = null;
        if (_pendingFrame != Time.frameCount) return;

        var bones = __instance.bones;
        if (bones.Length < 2 || bones[0] != __instance.pelvis || bones[^1] != __instance.head) return;
        int count = bones.Length - 1; // leave the headset alone
        if (_lastSpine != __instance || _lastFrame + 1 != _pendingFrame || _last.Length != count)
        {
            if (_last.Length != count)
            {
                _last = new Quaternion[count];
                _start = new Quaternion[count];
            }
            _progress = 1f;
        }
        else if (_wasMoving != _moving)
        {
            // Frame zero is exactly the previous output, even on a reversal.
            Array.Copy(_last, _start, count);
            _progress = 0f;
        }
        else if (_progress < 1f)
        {
            float duration = Mathf.Clamp(SoftStepsMod.HipDurationMs.Value, 80f, 400f) * 0.001f;
            _progress = Mathf.Clamp01(_progress + Mathf.Min(Time.unscaledDeltaTime, 0.05f) / duration);
        }
        _lastSpine = __instance;
        _lastFrame = _pendingFrame;
        _wasMoving = _moving;

        // Keep history relative to the player so a snap turn moves both poses.
        var root = PlayerSetup.Instance.transform.rotation;
        var inverse = Quaternion.Inverse(root);
        float t = Mathf.SmoothStep(0f, 1f, _progress);
        for (int i = count - 1; i >= 0; i--)
        {
            var bone = bones[i];
            if (_progress < 1f)
            {
                bone.solverRotation = Quaternion.Slerp(root * _start[i], bone.solverRotation, t);
                // axis includes bone length. Rebuild down from the solved head
                // so the legs receive the corresponding position this frame.
                bone.solverPosition = bones[i + 1].solverPosition - bone.solverRotation * bone.axis;
            }
            _last[i] = inverse * bone.solverRotation;
        }
    }
}
