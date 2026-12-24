using ABI_RC.Core.Player;
using ABI_RC.Systems.IK;
using RootMotion.FinalIK;
using UnityEngine;

namespace Astro.SoftSteps;

internal static class Posture
{
    private static IKSolverVR _solver;
    private static int _frame;
    private static bool _sliding;
    private static float _elapsed;
    private static bool _leftRaised, _rightRaised;

    internal static (bool Slide, bool LeftRaised, bool RightRaised) Sample(PlayerSetup player, IKSolverVR solver)
    {
        var controller = player.CharacterController;
        float upright = controller.AvatarUpright;
        float height = player.AvatarHeight;
        if (height <= 0f || !solver.leftLeg.target || !solver.rightLeg.target ||
            solver.leftLeg.positionWeight <= 0f || solver.rightLeg.positionWeight <= 0f)
            return default;

        // These are calibrated tracker targets. Animated feet can leave the
        // ground together on every running stride, even when standing still.
        var floor = IKSystem.Instance.GetPlaySpacePosition();
        var up = IKSystem.Instance.GetPlaySpaceUp();
        float left = Vector3.Dot(solver.leftLeg.target.position - floor, up) / height;
        float right = Vector3.Dot(solver.rightLeg.target.position - floor, up) / height;

        bool fresh = solver != _solver || _frame + 1 != Time.frameCount;
        _solver = solver;
        _frame = Time.frameCount;
        // Tracker targets sit above the soles even when planted. Require a
        // deliberate lift, then allow a smaller movement before letting go.
        _leftRaised = left > (!fresh && _leftRaised ? 0.075f : 0.105f);
        _rightRaised = right > (!fresh && _rightRaised ? 0.075f : 0.105f);
        if (fresh || !SoftStepsMod.AutoSlide.Value)
        {
            _sliding = false;
            _elapsed = 0f;
        }
        if (!SoftStepsMod.AutoSlide.Value) return (false, _leftRaised, _rightRaised);

        // Use different entry and exit thresholds so breathing or a shifting
        // foot near the boundary doesn't restart a step every few frames.
        bool low = !controller.IsStandingUpright() || upright < (_sliding ? 0.85f : 0.80f);
        bool elevated = Mathf.Min(left, right) > (_sliding ? 0.12f : 0.17f);
        bool slide = low || elevated;
        if (slide == _sliding)
            _elapsed = 0f;
        else
        {
            _elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float delay = _sliding ? 0.18f : low ? 0.12f : 0.25f;
            if (fresh || _elapsed >= delay)
            {
                _sliding = slide;
                _elapsed = 0f;
            }
        }
        return (_sliding, _leftRaised, _rightRaised);
    }
}
