using ABI_RC.Core.Player;
using ABI_RC.Core.Savior;
using ABI_RC.Systems.IK;
using RootMotion.FinalIK;
using UnityEngine;

namespace Astro.SoftSteps;

internal static class HeadBob
{
    private static IKSolverVR _solver;
    private static int _frame;
    private static bool _moving, _stepping;
    private static float _baseline, _footBaseline, _chestMotion, _offset;

    internal static float CurrentOffset => _frame == Time.frameCount ? _offset : 0f;

    // Read the animator's pose before CVR masks it and FinalIK solves the spine.
    internal static void Apply(IKSolverVR solver, bool moving)
    {
        float intensity = Mathf.Clamp(SoftStepsMod.HeadBobIntensity.Value, 0f, 400f) * 0.01f;
        if (!(intensity > 0f)) return;
        if (!MetaPort.Instance || !MetaPort.Instance.isUsingVr ||
            !solver.spine.headTarget || solver.spine.positionWeight <= 0f) return;

        var player = PlayerSetup.Instance;
        var rig = IKSystem.vrik.references;
        var chest = rig.chest ? rig.chest : rig.spine;
        float height = player.AvatarHeight;
        if (!chest || !rig.root || !rig.head || height <= 0f || !player.vrCamera ||
            player.vrCamera.transform.IsChildOf(rig.root)) return;

        int frame = Time.frameCount;
        if (solver == _solver && frame == _frame) return;
        bool fresh = solver != _solver || _frame + 1 != frame;
        _solver = solver;
        _frame = frame;

        // Measuring in the avatar's up direction relative to its root removes
        // motion from stairs, platforms and changes in world altitude.
        var up = rig.root.up;
        float sample = Vector3.Dot(chest.position - rig.root.position, up) / height;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        if (fresh) _offset = 0f;
        if (fresh || !_moving || !moving)
        {
            _baseline = sample;
            _chestMotion = 0f;
        }
        _moving = moving;

        float response = 1f - Mathf.Exp(-dt / 0.16f);
        _baseline = Mathf.Lerp(_baseline, sample, response);
        float rise = sample - _baseline;
        float signal = rise * 0.25f;

        // Some walk cycles keep the torso almost level. Use the changing
        // height difference between the animated feet to follow those steps.
        // Fade the contribution out as the chest supplies its own rhythm.
        var controller = player.CharacterController;
        bool stepping = moving && controller.IsGrounded() && !controller.IsFlying() && !controller.IsSwimming()
            && rig.leftFoot && rig.rightFoot;
        if (stepping)
        {
            float lift = Mathf.Abs(Vector3.Dot(rig.leftFoot.position - rig.rightFoot.position, up)) / height;
            if (fresh || !_stepping) _footBaseline = lift;
            _footBaseline = Mathf.Lerp(_footBaseline, lift, response);
            _chestMotion = Mathf.Lerp(_chestMotion, Mathf.Abs(rise), response);
            float assist = 1f - Mathf.SmoothStep(0f, 1f, _chestMotion / 0.01f);
            signal += (lift - _footBaseline) * 0.15f * assist;
        }
        _stepping = stepping;

        // Scale both the motion and the cap so stronger settings remain distinct.
        float limit = Mathf.Min(height * 0.005f, 0.01f) * intensity;
        float target = Mathf.Clamp(signal * height * intensity, -limit, limit);
        _offset = Mathf.Lerp(_offset, target, 1f - Mathf.Exp(-dt / 0.035f));
        _offset = Mathf.Clamp(_offset, -limit, limit);
        if (Mathf.Abs(_offset) < 0.00001f) return;

        // FinalIK consumes this additive offset once and resets it after the
        // solve. Never move the camera, playspace or tracked head target.
        solver.AddPositionOffset(IKSolverVR.PositionOffset.Head, up * _offset);
    }
}
