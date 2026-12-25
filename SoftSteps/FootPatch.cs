using ABI_RC.Core.Player;
using ABI_RC.Systems.IK;
using ABI_RC.Systems.IK.SubSystems;
using HarmonyLib;
using RootMotion.FinalIK;
using UnityEngine;

namespace Astro.SoftSteps;

[HarmonyPatch]
internal static class FootPatch
{
    private static readonly StepBlend Blend = new();
    private static readonly Foot Left = new(), Right = new();
    private static IKSolverVR _solver;
    private static int _frame, _capturedFrame;
    private static bool _moving, _adjust, _hover, _independent;
    private static float _handoff, _entryTime;

    internal static void Schedule(IKSolverVR solver, bool moving, float leftWeight, float rightWeight,
        bool hover = false, bool leftRaised = false, bool rightRaised = false)
    {
        _frame = Time.frameCount;
        _adjust = false;
        bool fresh = solver != _solver || _capturedFrame + 1 != _frame;
        if (fresh)
        {
            _solver = solver;
            _hover = _independent = false;
            _moving = moving;
            _handoff = 1f;
            Blend.Reset(moving);
            if (!hover)
            {
                Left.Reset(moving);
                Right.Reset(moving);
                return;
            }
        }

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        // A floating player can move either leg independently. Finish the
        // handoff on exit before returning to the staggered ground steps.
        if (hover || _hover || _independent)
        {
            bool changed = hover != _hover;
            _hover = hover;
            _moving = moving;
            _handoff = 1f;
            Blend.Reset(moving);
            bool left = Left.Follow(solver.leftLeg, leftWeight, hover ? !leftRaised : moving, fresh, changed, dt);
            bool right = Right.Follow(solver.rightLeg, rightWeight, hover ? !rightRaised : moving, fresh, changed, dt);
            _adjust = _independent = left || right;
            return;
        }

        float duration = Mathf.Clamp(SoftStepsMod.DurationMs.Value, 100f, 700f) * 0.001f;
        if (moving) duration *= Mathf.Clamp(SoftStepsMod.StartTimePercent.Value, 50f, 100f) * 0.01f;
        if (moving != _moving)
        {
            _moving = moving;
            Left.Begin(moving, moving ? Blend.Left : 1f - Blend.Left);
            Right.Begin(moving, moving ? Blend.Right : 1f - Blend.Right);
            Blend.Begin(moving, Left.Height >= Right.Height);
            _handoff = 0f;
            _entryTime = 0f;
        }
        else
        {
            Blend.Advance(moving, dt / duration);
            if (moving) _entryTime = Mathf.Clamp01(_entryTime + dt / duration);
            // A reversal can leave one foot at its destination weight even
            // though the animation has cut to a completely different pose.
            _handoff = Mathf.Clamp01(_handoff + dt / Mathf.Min(0.08f, duration * 0.5f));
        }

        _adjust = Blend.InProgress || _handoff < 1f;
        if (!_adjust) return;

        Left.Prepare(solver.leftLeg, leftWeight, Blend.Left);
        Right.Prepare(solver.rightLeg, rightWeight, Blend.Right);
    }

    // Capture after the complete local solve. By the next MuscleUpdate the
    // animator can already have replaced the running pose with idle.
    [HarmonyPostfix, HarmonyPatch(typeof(IKSystem), nameof(IKSystem.SolveLocalIK))]
    private static void Capture()
    {
        if (_solver == null || _frame != Time.frameCount) return;
        _adjust = false;
        var vrik = IKSystem.vrik;
        if (!vrik || vrik.solver != _solver) return;
        var r = vrik.references;
        if (SoftStepsMod.DebugLog.Value && SoftStepsMod.HeadBob.Value)
            WalkCheck.ObserveHead(_solver, r.root, r.head);
        // FinalIK targets the end of the chain, which can be the toes or ankle.
        var left = _solver.leftLeg.hasToes ? r.leftToes : r.leftFoot;
        var right = _solver.rightLeg.hasToes ? r.rightToes : r.rightFoot;
        if (!left || !right) return;
        var root = PlayerSetup.Instance.transform;
        Left.Capture(root, left, r.leftThigh, r.leftCalf, r.leftFoot);
        Right.Capture(root, right, r.rightThigh, r.rightCalf, r.rightFoot);
        _capturedFrame = _frame;
    }

    // Leg.PreSolve has now sampled both the animated pose and the calibrated
    // tracker. FinalIK consumes these offsets once, then solves the knee and leg.
    [HarmonyPrefix, HarmonyPatch(typeof(IKSolverVR.Leg), nameof(IKSolverVR.Leg.ApplyOffsets))]
    private static void Apply(IKSolverVR.Leg __instance)
    {
        if (!_adjust || _frame != Time.frameCount) return;
        if (__instance == _solver.leftLeg) Left.Apply(__instance);
        else if (__instance == _solver.rightLeg) Right.Apply(__instance);
    }

    // FinalIK can solve the same leg twice. Adjust the final bend and twist
    // once, just before the solved bones are copied to the output pose.
    [HarmonyPrefix, HarmonyPatch(typeof(IKSolverVR.Leg), nameof(IKSolverVR.Leg.Write))]
    private static void BeforeWrite(IKSolverVR.Leg __instance)
    {
        if (!_adjust || _frame != Time.frameCount || !SoftStepsMod.SmoothLegRotation.Value) return;
        if (__instance == _solver.leftLeg) Left.SmoothLeg(__instance);
        else if (__instance == _solver.rightLeg) Right.SmoothLeg(__instance);
    }

    private sealed class Foot
    {
        private Pose _last;
        private Vector3 _startPosition;
        private Pose _entryOffset;
        private LegRotation _leg;
        private float _travel, _weight, _phase, _rotationStep;
        private bool _pendingRotation, _captureEntry, _animated;
        private float _followTime;
        internal float Height => _last.position.y;

        internal void Capture(Transform root, Transform end, Transform thigh, Transform calf, Transform ankle)
        {
            _last = new Pose(root.InverseTransformPoint(end.position),
                Quaternion.Inverse(root.rotation) * end.rotation);
            if (SoftStepsMod.SmoothLegRotation.Value)
                _leg.Capture(root, thigh, calf, ankle);
            else
                _leg = default;
        }

        internal void Reset(bool animated)
        {
            _animated = animated;
            _followTime = _phase = 1f;
        }

        internal void Begin(bool animated, float travel)
        {
            _animated = animated;
            _startPosition = _last.position;
            _travel = travel;
            _phase = 0f;
            _captureEntry = animated;
        }

        internal bool Follow(IKSolverVR.Leg leg, float weight, bool animated, bool fresh, bool changed, float dt)
        {
            _weight = weight;
            // Landing with one leg already tracked must keep its full weight.
            if (fresh || (changed && !animated && !_animated && _phase >= 1f))
                Reset(animated);
            else if (changed || animated != _animated)
            {
                // Reuse the last rendered foot and knee, without adding a step
                // arc to a user's real kick or to the idle animation.
                Begin(animated, 0f);
                _followTime = 0f;
            }
            else
            {
                _followTime = Mathf.Clamp01(_followTime + dt / (animated ? 0.18f : 0.12f));
            }

            SetPhase(Mathf.SmoothStep(0f, 1f, _followTime));
            BodySystem.SetLegWeight(leg, animated ? 0f : weight * _phase);
            return _phase < 1f;
        }

        internal void Prepare(IKSolverVR.Leg leg, float weight, float tracking)
        {
            _weight = weight;
            float remaining = _animated ? tracking : 1f - tracking;
            float t = _travel > 0f ? Mathf.Clamp01(1f - remaining / _travel) : 1f;
            // On entry both feet inherit the stride immediately. The lead foot
            // settles first, while the other uses the full transition time.
            if (_animated) t = Mathf.Max(t, Mathf.SmoothStep(0f, 1f, _entryTime));
            SetPhase(Mathf.Min(t, Mathf.SmoothStep(0f, 1f, _handoff)));
            // Keep CVR's native zero weights through the entire running solve,
            // including knee tracking and leg stretching.
            if (!_animated) BodySystem.SetLegWeight(leg, weight * tracking);
        }

        private void SetPhase(float t)
        {
            // Take this frame's share of the remaining turn. Following the last
            // output avoids switching arcs when the live target crosses 180°.
            _rotationStep = _phase < 1f ? Mathf.Clamp01((t - _phase) / (1f - _phase)) : 1f;
            _phase = t;
            _pendingRotation = t < 1f;
        }

        internal void Apply(IKSolverVR.Leg leg)
        {
            if (_phase >= 1f) return;
            var root = PlayerSetup.Instance.transform;
            float lift = leg.mag * _weight * Mathf.Clamp(SoftStepsMod.LiftPercent.Value, 0f, 10f) * 0.01f;
            lift *= _travel * StepBlend.Lift(_phase);
            if (_animated)
            {
                JoinStride(leg, root, lift);
                return;
            }

            // On stop, keep stepping from the captured pose to the live tracker.
            var destination = Vector3.Lerp(leg.lastBone.solverPosition, leg.IKPosition, _weight);
            var rotation = Quaternion.Lerp(leg.lastBone.solverRotation, leg.IKRotation, _weight);
            var position = Vector3.Lerp(root.TransformPoint(_startPosition), destination + leg.footPositionOffset, _phase);
            var target = Quaternion.Inverse(root.rotation) * (leg.footRotationOffset * rotation);
            var orientation = root.rotation * Quaternion.Slerp(_last.rotation, target, _rotationStep);
            leg.footPositionOffset = position + Vector3.up * lift - leg.position;
            leg.footRotationOffset = orientation * Quaternion.Inverse(leg.rotation);
        }

        private void JoinStride(IKSolverVR.Leg leg, Transform root, float lift)
        {
            // Measure the mismatch only once, in player space. A fresh lerp
            // from the standing foot every frame would also damp the stride's
            // motion. Instead, keep all of that motion and fade only the offset.
            var live = root.InverseTransformPoint(leg.position + leg.footPositionOffset);
            var inverse = Quaternion.Inverse(root.rotation);
            if (_captureEntry)
            {
                var rotation = inverse * (leg.footRotationOffset * leg.rotation);
                _entryOffset = new Pose(_startPosition - live, _last.rotation * Quaternion.Inverse(rotation));
                _captureEntry = false;
            }

            float remaining = 1f - _phase;
            var position = live + _entryOffset.position * remaining;
            // A clip that begins mid-air can drop before the offset expires.
            // Don't subtract that initial height a second time on landing.
            position.y = Mathf.Max(position.y, Mathf.Min(live.y, _startPosition.y));
            leg.footPositionOffset = root.TransformPoint(position) + Vector3.up * lift - leg.position;
            var correction = Quaternion.Slerp(Quaternion.identity, _entryOffset.rotation, remaining);
            leg.footRotationOffset = root.rotation * correction * inverse * leg.footRotationOffset;
        }

        internal void SmoothLeg(IKSolverVR.Leg leg)
        {
            if (!_pendingRotation) return;
            _pendingRotation = false;
            _leg.Apply(leg.bones, PlayerSetup.Instance.transform.rotation, _rotationStep);
        }
    }
}
