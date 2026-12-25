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
    private static float _minBob, _maxBob, _minHead, _maxHead;
    private static bool _hasHeadSample;

    // Compare the requested offset with the final head bone after local IK.
    // Other IK adjustments can also contribute to the measured range.
    internal static void ObserveHead(IKSolverVR solver, Transform root, Transform head)
    {
        if (_solver != solver || _frame != Time.frameCount || _elapsed < 0.75f || _elapsed >= 1.5f ||
            !root || !head || !solver.spine.headTarget) return;
        float bob = HeadBob.CurrentOffset;
        float measured = Vector3.Dot(head.position - solver.spine.headTarget.position, root.up);
        if (!_hasHeadSample)
        {
            _minBob = _maxBob = bob;
            _minHead = _maxHead = measured;
            _hasHeadSample = true;
            return;
        }
        _minBob = Mathf.Min(_minBob, bob);
        _maxBob = Mathf.Max(_maxBob, bob);
        _minHead = Mathf.Min(_minHead, measured);
        _maxHead = Mathf.Max(_maxHead, measured);
    }

    internal static void Observe(IKSolverVR solver, bool moving, bool released, float[] muscles)
    {
        bool enabled = SoftStepsMod.Enabled.Value;
        if (!moving || _solver != solver || _frame + 1 != Time.frameCount || enabled != _enabled)
        {
            _elapsed = _motion = _weight = 0f;
            _samples = _released = 0;
            _hasHeadSample = false;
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
        {
            MelonLogger.Msg($"[SoftSteps] Locomotion with mod {(enabled ? "on" : "off")}. " +
                $"Max incoming leg muscle change {_motion:F4}. CVR released both legs on {_released}/{_samples} frames. " +
                $"Max leg tracking weight after SoftSteps {_weight:F3}.");
            if (_hasHeadSample)
                MelonLogger.Msg($"[SoftSteps] Head bob at {SoftStepsMod.HeadBobIntensity.Value:F0}%. " +
                    $"Requested range {1000f * (_maxBob - _minBob):F1} mm. " +
                    $"Head bone range relative to tracking target {1000f * (_maxHead - _minHead):F1} mm.");
        }
    }
}
