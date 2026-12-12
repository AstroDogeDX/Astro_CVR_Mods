using System;
using ABI_RC.Core.Player;
using ABI_RC.Core.Savior;
using ABI_RC.Systems.PersonalPen;
using UnityEngine;

namespace Astro.SuperPersonalPen
{
    /// <summary>
    /// VR: shake the held pen quickly back and forth (twisting or wagging it, like loosening ink) to undo a stroke.
    ///
    /// The pen's rotation is measured relative to your player, so turning (snap or smooth) and moving around don't
    /// count. A shake is a run of fast "flicks" that keep reversing around roughly the same axis:
    ///  - each flick must reach ShakeSpeed and turn the pen at least MinFlickAngle;
    ///  - the next reversal must come within MaxGap seconds;
    ///  - after ShakeCount reversals it undoes once, then waits ShakeCooldown seconds (0 - 3) before detecting another shake.
    /// Ordinary pointing and drawing are slow or one-directional, so they never build up a run of reversals.
    /// Nothing is detected while drawing (trigger held), in the first moment after grabbing, or with the pen menu open.
    /// </summary>
    internal static class ShakeToUndo
    {
        private const float MinFlickAngle = 12f;     // degrees each flick has to turn the pen
        private const float MaxGap = 0.35f;          // seconds allowed between reversals
        private const float FirstFlickTimeout = 0.5f;
        private const float AxisAgreement = 0.6f;    // a fast motion must be mostly around the shake's axis (cos ~53 deg)

        private const float GrabSettle = 0.3f;

        private static bool _havePrev;
        private static Quaternion _prevRot;
        private static float _grabbedAt = -1f;

        private static bool _inShake;
        private static Vector3 _axis;
        private static int _sign;
        private static float _flickAngle;
        private static float _flickPeak;
        private static int _reversals;
        private static float _lastEventTime;
        private static float _cooldownUntil;
        private static bool _errorLogged;

        internal static void Update()
        {
            try { Tick(); }
            catch (Exception e)
            {
                Reset(true);
                if (_errorLogged) return;
                _errorLogged = true;
                SuperPersonalPenMod.Log.Error("Shake detection failed (logged once): " + e);
            }
        }

        private static void Tick()
        {
            if (!Settings.ShakeToUndo.Value || MetaPort.Instance == null || !MetaPort.Instance.isUsingVr) { Reset(true); return; }
            PenController pen = PenManager.Instance?.LocalPen;
            PlayerSetup player = PlayerSetup.Instance;
            if (pen == null || player == null || !pen.Pickup.IsGrabbedByMe) { Reset(true); _grabbedAt = -1f; return; }

            float now = Time.time;
            if (_grabbedAt < 0f) _grabbedAt = now;
            float dt = Time.deltaTime;
            if (pen.IsDrawing || PenManager.UsePenAsUnityUiStylus || now - _grabbedAt < GrabSettle || dt <= 0f)
            {
                Reset(true);
                return;
            }

            // Pen rotation relative to the player, so turning and moving don't look like shaking.
            Quaternion rel = Quaternion.Inverse(player.transform.rotation) * pen.transform.rotation;
            if (!_havePrev) { _prevRot = rel; _havePrev = true; return; }
            Quaternion delta = rel * Quaternion.Inverse(_prevRot);
            _prevRot = rel;
            delta.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            if (float.IsNaN(axis.x) || float.IsInfinity(axis.x)) return;
            Vector3 omega = axis * (angle / dt);   // angular velocity, deg/s
            float speed = omega.magnitude;
            float threshold = Mathf.Clamp(Settings.ShakeSpeed.Value, 200f, 1000f);

            if (now < _cooldownUntil) return;

            if (!_inShake)
            {
                if (speed < threshold) return;
                _inShake = true;
                _axis = omega / speed;
                _sign = 1;
                _flickAngle = speed * dt;
                _flickPeak = speed;
                _reversals = 0;
                _lastEventTime = now;
                return;
            }

            // Give up if the shake stalls.
            if (now - _lastEventTime > (_reversals == 0 ? FirstFlickTimeout : MaxGap)) { Reset(false, "timed out"); return; }

            float along = Vector3.Dot(omega, _axis);
            if (speed > threshold * 0.5f && Mathf.Abs(along) < speed * AxisAgreement) { Reset(false, "off-axis motion"); return; }

            int sign = along >= 0f ? 1 : -1;
            if (sign == _sign || Mathf.Abs(along) < threshold * 0.25f)
            {
                _flickAngle += Mathf.Abs(along) * dt;
                _flickPeak = Mathf.Max(_flickPeak, Mathf.Abs(along));
                return;
            }

            // Direction reversed: the flick that just ended has to have been fast and big enough.
            if (_flickPeak < threshold || _flickAngle < MinFlickAngle)
            {
                Reset(false, $"weak flick (peak {_flickPeak:0} deg/s, {_flickAngle:0} deg)");
                return;
            }
            _reversals++;
            Debug($"flick {_reversals}: peak {_flickPeak:0} deg/s, {_flickAngle:0} deg, {now - _lastEventTime:0.00} s");
            _lastEventTime = now;
            _sign = sign;
            _flickAngle = Mathf.Abs(along) * dt;
            _flickPeak = Mathf.Abs(along);

            if (_reversals >= Mathf.Clamp(Settings.ShakeCount.Value, 2, 8))
            {
                Debug("shake recognised: undo");
                Reset(true);
                _cooldownUntil = now + Mathf.Clamp(Settings.ShakeCooldown.Value, 0f, 3f);
                PenActions.Undo();
            }
        }

        private static void Reset(bool forgetRotation, string why = null)
        {
            if (why != null && _inShake && _reversals > 0) Debug($"shake dropped after {_reversals} flick(s): {why}");
            _inShake = false;
            _reversals = 0;
            if (forgetRotation) _havePrev = false;
        }

        private static void Debug(string msg)
        {
            if (Settings.DebugShake.Value) SuperPersonalPenMod.Log.Msg("[shake] " + msg);
        }
    }
}
