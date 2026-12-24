using MelonLoader;
using RootMotion.FinalIK;
using UnityEngine;

namespace Astro.SoftSteps;

// Observe a sustained walk after even the longest allowed transition has finished.
// Read the leg channels before CVR applies its IK masks. No avatar or player IDs.
internal static class WalkCheck
{
    private static readonly float[] Baseline = new float[StepPatch.LegCount];
    private static IKSolverVR _solver;
    private static int _frame;
    private static bool _enabled;
    private static float _elapsed, _motion, _weight;
    private static int _samples, _released;

    internal static void Observe(IKSolverVR solver, bool moving, bool released, float[] muscles)
    {
        bool enabled = SoftStepsMod.Enabled.Value;
        if (!moving || _solver != solver || _frame + 1 != Time.frameCount || enabled != _enabled)
        {
            _elapsed = _motion = _weight = 0f;
            _samples = _released = 0;
            _solver = solver;
            _enabled = enabled;
        }
        _frame = Time.frameCount;
        if (!moving || _elapsed >= 1.5f) return;

        _elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        if (_elapsed < 0.75f) return;
        if (_samples++ == 0) Array.Copy(muscles, StepPatch.FirstLeg, Baseline, 0, Baseline.Length);
        for (int i = 0; i < Baseline.Length; i++)
            _motion = Mathf.Max(_motion, Mathf.Abs(muscles[StepPatch.FirstLeg + i] - Baseline[i]));

        if (released) _released++;
        _weight = Mathf.Max(_weight, Mathf.Max(solver.leftLeg.positionWeight, solver.rightLeg.positionWeight));
        if (_elapsed >= 1.5f)
            MelonLogger.Msg($"[SoftSteps] Locomotion with mod {(enabled ? "on" : "off")}. " +
                $"Max incoming leg muscle change {_motion:F4}. CVR released both legs on {_released}/{_samples} frames. " +
                $"Max leg tracking weight after SoftSteps {_weight:F3}.");
    }
}
