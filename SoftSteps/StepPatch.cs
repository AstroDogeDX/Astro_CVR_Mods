using ABI_RC.Core.Player;
using ABI_RC.Systems.IK;
using ABI_RC.Systems.IK.SubSystems;
using ABI_RC.Systems.Movement;
using HarmonyLib;
using RootMotion.FinalIK;
using UnityEngine;

namespace Astro.SoftSteps;

[HarmonyPatch(typeof(BodySystem), nameof(BodySystem.MuscleUpdate))]
internal static class StepPatch
{
    internal static AccessTools.FieldRef<IKSystem, HumanPose> Pose;

    internal const int FirstLeg = (int)MuscleIndex.LeftUpperLegFrontBack;
    internal const int LegCount = (int)MuscleIndex.RightToesUpDown - FirstLeg + 1;

    internal static bool SupportsLocomotion(BetterBetterCharacterController controller) =>
        controller && !controller.IsSitting();

    private struct Tracking
    {
        internal IKSolverVR Solver;
        internal float Left, Right, Pelvis;
        internal bool Moving, Slide, Hover, LeftRaised, RightRaised;
        internal Quaternion BodyRotation;
    }

    // UpdateWeights has applied the current tracker and avatar controls. MuscleUpdate
    // can zero these, so take a fresh snapshot before it runs, even while running.
    private static void Prefix(BodySystem __instance, out Tracking __state)
    {
        __state = default;
        if ((!SoftStepsMod.Enabled.Value && !SoftStepsMod.DebugLog.Value) || !BodySystem.PlayRunningAnimationInFullBody ||
            !__instance.FullBodyActive || !BodySystem.TrackingEnabled || BodySystem.TrackingPositionWeight <= 0f)
            return;

        var vrik = IKSystem.vrik;
        var player = PlayerSetup.Instance;
        if (!vrik || !player) return;

        var solver = vrik.solver;
        if (solver == null || solver.LOD >= 2 || solver.IKPositionWeight <= 0f) return;

        var controller = player.CharacterController;
        if (!SupportsLocomotion(controller)) return;

        bool floating = controller.IsFlying() || controller.IsSwimming();
        bool moving = controller.IsMoving() || (!controller.IsGrounded() && !floating);
        bool idle = SoftStepsMod.Enabled.Value && SoftStepsMod.FloatingIdle.Value && floating && !moving &&
            player.AvatarHeight > 0f && solver.leftLeg.target && solver.rightLeg.target &&
            solver.leftLeg.positionWeight > 0f && solver.rightLeg.positionWeight > 0f;
        var posture = SoftStepsMod.Enabled.Value && (SoftStepsMod.AutoSlide.Value || idle)
            ? Posture.Sample(player, solver) : default;

        __state = new Tracking
        {
            Solver = solver,
            Moving = moving,
            Slide = posture.Slide,
            Hover = idle && !posture.Slide,
            LeftRaised = posture.LeftRaised,
            RightRaised = posture.RightRaised,
            // CVR replaces this with identity in its stationary branch.
            BodyRotation = idle ? Pose(IKSystem.Instance).bodyRotation : default,
            Left = solver.leftLeg.positionWeight,
            Right = solver.rightLeg.positionWeight,
            Pelvis = solver.spine.pelvisPositionWeight
        };
    }

    private static void Postfix(Tracking __state)
    {
        var solver = __state.Solver;
        if (solver == null) return;

        bool released = solver.leftLeg.positionWeight == 0f && solver.rightLeg.positionWeight == 0f;
        bool moving = __state.Moving && !__state.Slide;
        bool hover = __state.Hover && !released;
        if (hover)
        {
            IKSystem.Instance.applyOriginalHipRotation = true;
            Pose(IKSystem.Instance).bodyRotation = __state.BodyRotation;
            BodySystem.SetPelvisWeight(solver.spine, 0f);
        }
        else if (__state.Slide && __state.Moving && released)
        {
            // Reproduce CVR's tracked branch before its muscle masks run. This
            // also lets sitting down mid-stride use the normal stop transition.
            BodySystem.SetLegWeight(solver.leftLeg, __state.Left);
            BodySystem.SetLegWeight(solver.rightLeg, __state.Right);
            BodySystem.SetPelvisWeight(solver.spine, __state.Pelvis);
            IKSystem.Instance.applyOriginalHipRotation = false;
            Pose(IKSystem.Instance).bodyRotation = Quaternion.identity;
        }

        if (SoftStepsMod.Enabled.Value && SoftStepsMod.ArmSwing.Value)
            ArmPatch.Schedule(solver, hover || (moving && released));

        if (SoftStepsMod.Enabled.Value && solver.leftLeg.target && solver.rightLeg.target &&
            __state.Left > 0f && __state.Right > 0f && __state.Moving == released)
        {
            FootPatch.Schedule(solver, moving || hover, __state.Left, __state.Right,
                hover, __state.LeftRaised, __state.RightRaised);
            if (SoftStepsMod.HeadBob.Value)
                HeadBob.Apply(solver, moving);
            if (__state.Pelvis > 0f && solver.spine.pelvisTarget)
                HipPatch.Schedule(solver.spine, moving || hover);
        }

        if (SoftStepsMod.DebugLog.Value)
            WalkCheck.Observe(solver, moving, released, Pose(IKSystem.Instance).muscles);
    }
}
