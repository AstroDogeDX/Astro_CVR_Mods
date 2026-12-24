using ABI_RC.Core.Player;
using ABI_RC.Core.Savior;
using ABI_RC.Systems.IK;
using ABI_RC.Systems.IK.SubSystems;
using ABI_RC.Systems.Movement;
using HarmonyLib;
using RootMotion.FinalIK;
using UnityEngine;

namespace Astro.SoftSteps;

// Animate has converted the stick and sprint multiplier to avatar parameters.
// Smooth only those two values, leaving input and controller velocity alone.
[HarmonyPatch(typeof(BetterBetterCharacterController), "Animate")]
internal static class DirectionPatch
{
    private static IKSolverVR _solver;
    private static int _frame;
    private static Vector2 _direction, _velocity;
    private static float _idle;

    private static void Postfix(BetterBetterCharacterController __instance)
    {
        float duration = Mathf.Clamp(SoftStepsMod.DirectionSmoothingMs.Value, 0f, 400f) * 0.001f;
        if (!SoftStepsMod.Enabled.Value || duration <= 0f || !BodySystem.PlayRunningAnimationInFullBody ||
            !MetaPort.Instance || !MetaPort.Instance.isUsingVr ||
            !BodySystem.TrackingEnabled || BodySystem.TrackingPositionWeight <= 0f ||
            !IKSystem.Instance || IKSystem.Instance.BodySystem?.FullBodyActive != true ||
            !PlayerSetup.Instance || __instance != PlayerSetup.Instance.CharacterController ||
            !StepPatch.SupportsLocomotion(__instance))
            return;

        var vrik = IKSystem.vrik;
        var animator = __instance.AvatarAnimatorManager;
        if (!vrik || vrik.solver == null || vrik.solver.LOD >= 2 || vrik.solver.IKPositionWeight <= 0f ||
            animator == null) return;

        var input = new Vector2(animator.MovementX, animator.MovementY);
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        bool reset = vrik.solver != _solver || _frame + 1 != Time.frameCount;
        _solver = vrik.solver;
        _frame = Time.frameCount;
        if (reset) _idle = duration;

        // The foot and hip patches already handle stops. Keep a little
        // history across a quick stick reversal that crosses the dead zone.
        if (input.sqrMagnitude == 0f)
        {
            _idle += dt;
            _velocity = Vector2.zero;
            return;
        }
        if (_idle >= duration)
        {
            _direction = input;
            _velocity = Vector2.zero;
        }
        else
        {
            // A critically damped step settles to about 95% in the requested time.
            _direction = Vector2.SmoothDamp(_direction, input, ref _velocity, duration * 0.42f, Mathf.Infinity, dt);
            animator.MovementX = _direction.x;
            animator.MovementY = _direction.y;
        }
        _idle = 0f;
    }
}
