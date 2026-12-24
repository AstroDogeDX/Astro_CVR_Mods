using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.InteractionSystem.Base;
using ABI_RC.Core.Player;
using ABI_RC.Systems.IK.SubSystems;
using HarmonyLib;
using RootMotion.FinalIK;
using UnityEngine;

namespace Astro.SoftSteps;

[HarmonyPatch(typeof(IKSolverVR.Arm), nameof(IKSolverVR.Arm.Write))]
internal static class ArmPatch
{
    internal static AccessTools.FieldRef<ControllerRay, Pickupable> HeldObject;
    private static readonly ArmBlend Left = new(), Right = new();

    internal static void Schedule(IKSolverVR solver, bool moving)
    {
        if (HeldObject == null) return;
        var player = PlayerSetup.Instance;
        var hips = solver.spine.pelvisTarget;
        Left.Schedule(solver.leftArm, player.vrRayLeft, moving, hips, -1f);
        Right.Schedule(solver.rightArm, player.vrRayRight, moving, hips, 1f);
    }

    private static void Prefix(IKSolverVR.Arm __instance)
    {
        if (__instance == Left.Pending) Left.Apply();
        else if (__instance == Right.Pending) Right.Apply();
    }

    private sealed class ArmBlend
    {
        private const float Duration = 0.18f;
        private readonly Quaternion[] _last = new Quaternion[4]; // shoulder (optional), upper arm, forearm, hand
        internal IKSolverVR.Arm Pending { get; private set; }
        private IKSolverVR.Arm _previous;
        private int _frame, _lastFrame, _count;
        private bool _swing, _wasSwinging, _held;
        private float _progress;
        private bool _resting;
        private float _restTime;

        internal void Schedule(IKSolverVR.Arm arm, ControllerRay ray, bool moving, Transform hips, float side)
        {
            Pending = null;
            if (!ray || arm == null || !arm.target || arm.positionWeight <= 0f) return;

            Pending = arm;
            _frame = Time.frameCount;
            // IsHandGrabbing also fires for finger curls. Check the actual pickup on this ray.
            _held = HeldObject(ray);
            bool checkRest = SoftStepsMod.RestingArmsOnly.Value;
            if (!checkRest || _held || !hips || arm != _previous || _lastFrame + 1 != _frame)
            {
                _resting = false;
                _restTime = 0f;
            }
            if (checkRest && !_held && hips)
                CheckRest(arm.target.position - hips.position, side);
            _swing = moving && !_held && (!checkRest || _resting);
            // CVR resets weights every frame and uses them to mask the animator
            // muscles before IK. Let the entire current stride through here.
            if (_swing) BodySystem.SetArmWeight(arm, 0f);
        }

        private void CheckRest(Vector3 fromHips, float side)
        {
            // Measure the live controller relative to the tracked pelvis, never
            // the animated hand. Let a resting hand shift a little before exiting.
            var player = PlayerSetup.Instance;
            float height = player.AvatarHeight;
            var offset = Quaternion.Inverse(player.transform.rotation) * fromHips;
            float lateral = side * offset.x;
            bool beside = height > 0f && offset.y <= height * (_resting ? 0.07f : 0.025f) &&
                lateral >= height * (_resting ? 0.025f : 0.055f) &&
                lateral <= height * (_resting ? 0.26f : 0.22f) &&
                Mathf.Abs(offset.z) <= height * (_resting ? 0.17f : 0.13f);
            if (!beside)
            {
                _resting = false;
                _restTime = 0f;
            }
            else if (!_resting)
            {
                _restTime += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                _resting = _restTime >= 0.16f;
            }
        }

        internal void Apply()
        {
            var arm = Pending;
            Pending = null;
            if (_frame != Time.frameCount) return;
            var bones = arm.bones;
            if (bones.Length < 3 || bones.Length > _last.Length) return;

            // A pickup needs the native controller pose immediately. Still record
            // that pose so dropping it mid-stride starts a fresh blend.
            if (_held || arm != _previous || _lastFrame + 1 != _frame || _count != bones.Length)
                _progress = 1f;
            else if (_swing != _wasSwinging)
                _progress = 0f;

            float before = Mathf.SmoothStep(0f, 1f, _progress);
            if (_progress < 1f && _swing == _wasSwinging)
            {
                float duration = SoftStepsMod.RestingArmsOnly.Value && !_resting ? 0.09f : Duration;
                _progress = Mathf.Clamp01(_progress + Mathf.Min(Time.unscaledDeltaTime, 0.05f) / duration);
            }
            float after = Mathf.SmoothStep(0f, 1f, _progress);
            float step = before < 1f ? (after - before) / (1f - before) : 1f;
            var root = PlayerSetup.Instance.transform.rotation;
            var inverse = Quaternion.Inverse(root);
            for (int i = 0; i < bones.Length; i++)
            {
                var bone = bones[i];
                if (_progress < 1f)
                {
                    bone.solverRotation = Quaternion.Slerp(root * _last[i], bone.solverRotation, step);
                    if (i > 0)
                    {
                        var parent = bones[i - 1];
                        bone.solverPosition = parent.solverPosition + parent.solverRotation * parent.axis;
                    }
                }
                _last[i] = inverse * bone.solverRotation;
            }

            _previous = arm;
            _lastFrame = _frame;
            _count = bones.Length;
            _wasSwinging = _swing;
        }
    }
}
