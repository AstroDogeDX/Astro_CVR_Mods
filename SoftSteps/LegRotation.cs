using RootMotion.FinalIK;
using UnityEngine;

namespace Astro.SoftSteps;

// Previous rendered leg, expressed relative to the player so turning the
// playspace doesn't leave the knees facing the old direction.
internal struct LegRotation
{
    private Quaternion _thigh, _calf, _ankle;
    private Vector3 _axis, _bend;
    private bool _valid;

    internal void Capture(Transform root, Transform thigh, Transform calf, Transform ankle)
    {
        _valid = thigh && calf && ankle;
        if (!_valid) return;

        var inverse = Quaternion.Inverse(root.rotation);
        _thigh = inverse * thigh.rotation;
        _calf = inverse * calf.rotation;
        _ankle = inverse * ankle.rotation;
        _axis = inverse * (ankle.position - thigh.position);
        _bend = Vector3.ProjectOnPlane(inverse * (calf.position - thigh.position), _axis);
    }

    internal void Apply(IKSolverVR.VirtualBone[] bones, Quaternion root, float step)
    {
        if (!_valid || bones.Length < 3) return;
        var thigh = bones[0];
        var calf = bones[1];
        var ankle = bones[2];
        var axis = ankle.solverPosition - thigh.solverPosition;
        var upper = calf.solverPosition - thigh.solverPosition;
        var bend = Vector3.ProjectOnPlane(upper, axis);

        // Rotate the knee around the hip-to-ankle line. This keeps both bone
        // lengths and the ankle fixed. Near extension the bend is undefined.
        if (axis.sqrMagnitude > 1e-10f && _axis.sqrMagnitude > 1e-10f &&
            bend.sqrMagnitude > axis.sqrMagnitude * 1e-5f &&
            _bend.sqrMagnitude > _axis.sqrMagnitude * 1e-5f)
        {
            var previous = Quaternion.FromToRotation(root * _axis, axis) * (root * _bend);
            float turn = Vector3.SignedAngle(bend, previous, axis) * (1f - step);
            calf.solverPosition = thigh.solverPosition + Quaternion.AngleAxis(turn, axis) * upper;
        }

        // Ease twist separately, aiming each bone back at its solved child.
        // On rigs with toes the ankle has an additional twist degree of freedom.
        Aim(thigh, calf, root * _thigh, step);
        Aim(calf, ankle, root * _calf, step);
        if (bones.Length > 3) Aim(ankle, bones[3], root * _ankle, step);
    }

    private static void Aim(IKSolverVR.VirtualBone bone, IKSolverVR.VirtualBone child,
        Quaternion previous, float step)
    {
        var direction = child.solverPosition - bone.solverPosition;
        if (direction.sqrMagnitude < 1e-10f || bone.axis.sqrMagnitude < 1e-10f) return;
        var rotation = Quaternion.Slerp(previous, bone.solverRotation, step);
        bone.solverRotation = Quaternion.FromToRotation(rotation * bone.axis, direction) * rotation;
    }
}
