using System;
using ABI_RC.Core;
using ABI_RC.Core.Player;
using ABI_RC.Core.Savior;
using ABI_RC.Core.UI;
using ABI_RC.Systems.AvatarScaling;
using ABI_RC.Systems.GestureRecognition;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace Astro.SuperUniversalScaling
{
    // VR: the game's Universal Scaling gesture, plus stacked hands to copy the looked-at player's height (or reset
    // to default), with scaling paused while the hands are tilted toward that position.

    [HarmonyPatch(typeof(UniversalScaling), "OnGestureStay")]
    internal static class GestureStayPatch
    {
        private static bool _errorLogged;

        private static bool Prefix(float distance, Transform leftHand, Transform rightHand)
        {
            if (!VrSettings.Enabled.Value) return true;
            try
            {
                GestureScaler.Stay(distance, leftHand, rightHand);
                return false;
            }
            catch (Exception e)
            {
                if (!_errorLogged)
                {
                    _errorLogged = true;
                    SuperUniversalScalingMod.Log.Error("Gesture handling failed, falling back to the game's gesture (logged once): " + e);
                }
                return true;
            }
        }
    }

    // The recognizer normally drops the scaling gesture when looking up puts the midpoint of the
    // hands below the viewport. Relax only that gate for a stack, keeping the game's sign and span checks.
    [HarmonyPatch(typeof(CVRGestureRecognizer), "Update")]
    internal static class StackedHandsViewPatch
    {
        private struct ViewChecks
        {
            public CVRGesture ScaleIn, ScaleOut;
        }

        private static void Prefix(CVRGestureRecognizer __instance, out ViewChecks __state)
        {
            __state = default;
            if (!VrSettings.Enabled.Value || !VrSettings.CopyGesture.Value || MetaPort.Instance == null
                || !MetaPort.Instance.isUsingVr || UniversalScaling._gestureMode == 0
                || !UniversalScaling.ManualScalingAllowed || __instance.gestures == null
                || !GestureScaler.StackInFront(__instance.leftHand, __instance.rightHand)) return;

            foreach (CVRGesture gesture in __instance.gestures)
            {
                if (!gesture.needsToBeInView) continue;
                if (gesture.name == "universalScaleIn") __state.ScaleIn = gesture;
                else if (gesture.name == "universalScaleOut") __state.ScaleOut = gesture;
                else continue;
                gesture.needsToBeInView = false;
            }
        }

        // Restore the original flags even if a gesture listener throws.
        private static void Finalizer(ViewChecks __state)
        {
            if (__state.ScaleIn != null) __state.ScaleIn.needsToBeInView = true;
            if (__state.ScaleOut != null) __state.ScaleOut.needsToBeInView = true;
        }
    }

    internal static class GestureScaler
    {
        private const string HudCategory = "(Local) Client";
        private const string HudId = "SuperUniversalScaling.VR";

        // Hands count as "stacked" when the line between them is within 35 degrees of vertical, and as side by side
        // again once it is more than 55 degrees from vertical (the gap stops it flickering at the boundary).
        private const float StackEnterDot = 0.819f;  // cos 35
        private const float StackExitDot = 0.574f;   // cos 55
        // Regular scaling only while the hands are within 30 degrees of level.
        private const float LevelDot = 0.5f;         // sin 30

        private static bool _stacked;
        private static bool _paused;
        private static int _lastFrame = -1;
        private static float _shownHeight;

        private static Transform Headset(PlayerSetup local) =>
            local.vrCamera != null ? local.vrCamera.transform : local.activeCam?.transform;

        internal static bool StackInFront(Transform left, Transform right)
        {
            PlayerSetup local = PlayerSetup.Instance;
            if (local == null || left == null || right == null) return false;
            Transform head = Headset(local);
            if (head == null) return false;
            float vertical = StackAlignment(right.position - left.position, local.transform.up, head.up);
            if (vertical < (_stacked ? StackExitDot : StackEnterDot)) return false;

            // Accept hands raised into view as well as a lower stack held in front of the body.
            Vector3 hands = (left.position + right.position) * 0.5f - head.position;
            Vector3 ahead = Vector3.Cross(head.right, local.transform.up);
            return Vector3.Dot(hands, head.forward) > 0f || Vector3.Dot(hands, ahead) > 0f;
        }

        // A stack can be upright in the headset or relative to the floor. Use the same test
        // for the viewport exception and the hold so pitching the head doesn't drop a stack.
        private static float StackAlignment(Vector3 between, Vector3 bodyUp, Vector3 viewUp)
        {
            Vector3 direction = between.normalized;
            return Mathf.Max(Mathf.Abs(Vector3.Dot(direction, bodyUp)), Mathf.Abs(Vector3.Dot(direction, viewUp)));
        }

        // Mirrors UniversalScaling.OnGestureStay (game 2026.4.0). Both scaling gestures (in and out) can call this in
        // the same frame, so per-frame work is guarded.
        internal static void Stay(float distance, Transform leftHand, Transform rightHand)
        {
            if (UniversalScaling._gestureMode == 0 || !UniversalScaling.ManualScalingAllowed) return;
            if (!UniversalScaling.IsGripping() || (UniversalScaling._gestureMode == 2 && !UniversalScaling.AreTriggersDown()))
            {
                UniversalScaling._gestureHolding = false;
                _stacked = false;
                _paused = false;
                return;
            }
            if (!UniversalScaling._gestureHolding)
            {
                UniversalScaling._gestureHolding = true;
                _stacked = false;
                _paused = false;
                UniversalScaling.BeginHold(distance);
                return;
            }

            if (VrSettings.CopyGesture.Value && ScalingPaused(distance, leftHand, rightHand))
            {
                // Height is frozen while the hands are stacked or on their way there / back.
                float shown = _stacked && _shownHeight > 0f ? _shownHeight : PlayerSetup.Instance.DesiredHeight;
                CVRGestureRecognizer.Instance.Indicator.ShowHeight(leftHand.position, rightHand.position, shown, _stacked);
                return;
            }

            float ratio = UniversalScaling._gestureStartDistance / Mathf.Max(distance, 0.01f);
            float scale = Mathf.Pow(UniversalScaling._gestureInvert ? 1f / ratio : ratio, 0.35f);
            GetRange(out float min, out float max);
            float wanted = Mathf.Clamp(UniversalScaling._gestureStartHeight * scale, min, max);
            bool snapped = UniversalScaling.TryGetSnapHeight(distance, out float snapHeight);
            if (snapped) wanted = snapHeight;

            if (_lastFrame != Time.frameCount)
            {
                _lastFrame = Time.frameCount;
                UniversalScaling._smoothedHeight = Mathf.Lerp(UniversalScaling._smoothedHeight, wanted, 1f - Mathf.Exp(-12f * Time.deltaTime));
            }
            float height = Tidy(UniversalScaling._smoothedHeight);
            SetHeight(height);
            CVRGestureRecognizer.Instance.Indicator.ShowHeight(leftHand.position, rightHand.position, height, snapped);
        }

        // True when regular scaling must not run this frame. Scaling only runs while the hands are clearly side by
        // side (line between them within 30 degrees of level); anywhere steeper the height is frozen, so tracking
        // jitter or the change in hand distance while turning the hands can't nudge it. On the frame the hands become
        // stacked, copy the looked-at player's height (or reset to default); on the frame they're level again, restart
        // the hold from the current height so scaling carries on from there without a jump.
        private static bool ScalingPaused(float distance, Transform leftHand, Transform rightHand)
        {
            Vector3 between = rightHand.position - leftHand.position;
            if (between.sqrMagnitude < 1e-6f) return _stacked || _paused;
            PlayerSetup local = PlayerSetup.Instance;
            Transform head = Headset(local);
            Vector3 up = local.transform.up;
            float vertical = StackAlignment(between, up, head != null ? head.up : up);

            if (!_stacked && vertical >= StackEnterDot)
            {
                _stacked = true;
                CopyLookedAtPlayer();
            }
            else if (_stacked && vertical <= StackExitDot)
            {
                _stacked = false;
            }

            if (_stacked || vertical > LevelDot)
            {
                _paused = true;
                return true;
            }
            if (_paused)
            {
                _paused = false;
                UniversalScaling.BeginHold(distance);
                return true;
            }
            return false;
        }

        private static void CopyLookedAtPlayer()
        {
            PlayerSetup local = PlayerSetup.Instance;
            PlayerBase target = FindLookedAtPlayer(local);
            if (target == null)
            {
                // Nobody in view: quick reset to the avatar's default height.
                float initial = local.InitialHeight;
                SetHeight(initial);
                float reset = local.DesiredHeight;
                UniversalScaling._smoothedHeight = reset;
                _shownHeight = reset;
                Hud("Default height", Describe(reset) + (Mathf.Abs(reset - initial) > initial * 0.01f ? " (height limit)" : ""));
                return;
            }
            string name = string.IsNullOrEmpty(target.PlayerUsername) ? "Player" : target.PlayerUsername;
            if (!target.IsAvatarLoaded)
            {
                _shownHeight = 0f;
                Hud("Copy height", name + "'s avatar hasn't loaded yet");
                return;
            }
            float wanted = target.AvatarHeight;
            SetHeight(wanted);
            float now = local.DesiredHeight;
            UniversalScaling._smoothedHeight = now;
            _shownHeight = now;
            Hud("Copied " + name + "'s height", Describe(now) + (Mathf.Abs(now - wanted) > wanted * 0.01f ? " (height limit)" : ""));
        }

        // Use the tracked headset pose directly. PlayerSetup.GetPlayerForward flattens out pitch.
        private static PlayerBase FindLookedAtPlayer(PlayerSetup local)
        {
            Transform headset = Headset(local);
            if (headset == null || CVRPlayerManager.Instance == null) return null;
            Vector3 eye = headset.position;
            Vector3 forward = headset.forward;
            var controller = local.vrRayRight != null ? local.vrRayRight : local.vrRayLeft;
            PlayerBase direct = PlayerRaycast.Find(new Ray(eye, forward), controller);
            if (direct != null) return direct;

            // Preserve the angular tolerance for near misses and poses outside the player collider.
            float maxAngle = Mathf.Clamp(VrSettings.GazeAngle.Value, 2f, 45f);
            int blockMask = Physics.DefaultRaycastLayers & ~((1 << CVRLayers.PlayerLocal) | (1 << CVRLayers.PlayerClone)
                            | (1 << CVRLayers.PlayerNetwork) | (1 << CVRLayers.UI) | (1 << CVRLayers.UIInternal)
                            | (1 << CVRLayers.MirrorReflection));

            PlayerBase best = null;
            float bestAngle = maxAngle;
            float bestDistance = float.PositiveInfinity;
            foreach (CVRPlayerEntity entity in CVRPlayerManager.Instance.NetworkPlayers)
            {
                PuppetMaster puppet = entity?.PuppetMaster;
                if (puppet == null) continue;
                if (!puppet.IsAvatarLoaded)
                {
                    Consider(puppet, puppet.transform.position);
                    continue;
                }

                Vector3 head = puppet.GetViewWorldPosition();
                Animator animator = puppet.Animator;
                Transform hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
                Vector3 waist = hips != null ? hips.position : Vector3.Lerp(head, puppet.transform.position, 0.5f);
                Vector3 aim = ClosestToGaze(eye, forward, head, waist);
                Consider(puppet, aim);
                // A low wall can hide the torso while leaving the face visible, or vice versa.
                if (aim != head) Consider(puppet, head);
                if (aim != waist) Consider(puppet, waist);
            }
            return best;

            void Consider(PlayerBase player, Vector3 point)
            {
                Vector3 offset = point - eye;
                float distance = offset.magnitude;
                if (distance < 0.05f || distance > 100f) return;
                float angle = Vector3.Angle(forward, offset);
                if (angle > bestAngle || (Mathf.Approximately(angle, bestAngle) && distance >= bestDistance)) return;
                if (Physics.Linecast(eye, point, blockMask, QueryTriggerInteraction.Ignore)) return;
                best = player;
                bestAngle = angle;
                bestDistance = distance;
            }
        }

        // Project the head-to-hips segment onto a plane facing the headset. The point nearest its
        // centre follows the player's actual pose even when they're leaning or crouching.
        private static Vector3 ClosestToGaze(Vector3 eye, Vector3 forward, Vector3 head, Vector3 waist)
        {
            Vector3 span = Vector3.ProjectOnPlane(waist - head, forward);
            if (span.sqrMagnitude < 1e-10f) return head;
            float t = Vector3.Dot(eye - head, span) / span.sqrMagnitude;
            return Vector3.Lerp(head, waist, t);
        }

        private static void GetRange(out float min, out float max)
        {
            min = UniversalScaling.HeightMinimum;
            max = Mathf.Max(min, UniversalScaling.HeightMaximum);
            if (!VrSettings.ExtendedLimits.Value) return;
            if (min <= UniversalScaling.UserMinHeight) min = UniversalScaling.AbsoluteMinHeight;
            if (max >= UniversalScaling.UserMaxHeight) max = UniversalScaling.AbsoluteMaxHeight;
        }

        // Standard range: the game's "User" path, like the original gesture. Outside it (ExtendedLimits only): the
        // "External" path OSC uses, which still obeys a world's scaling rules and height limits.
        private static bool SetHeight(float meters)
        {
            float min = UniversalScaling.HeightMinimum;
            float max = Mathf.Max(min, UniversalScaling.HeightMaximum);
            bool standard = meters >= min && meters <= max;
            return UniversalScaling.TrySetHeight(meters,
                standard || !VrSettings.ExtendedLimits.Value ? HeightSource.User : HeightSource.External);
        }

        // The game rounds gesture heights to whole centimetres; keep that above 20 cm, finer below so tiny heights still move.
        private static float Tidy(float h) => h >= 0.2f ? Mathf.Round(h * 100f) / 100f : Mathf.Round(h * 10000f) / 10000f;

        private static string Describe(float height) =>
            height < 0.1f ? (height * 100f).ToString("0.0") + " cm"
            : height >= 100f ? height.ToString("0") + " m"
            : height.ToString("0.00") + " m";

        private static void Hud(string headline, string text)
        {
            if (!VrSettings.ShowHud.Value || CohtmlHud.Instance == null) return;
            CohtmlHud.Instance.ViewDropTextImmediate(HudCategory, headline, text, HudId, false);
        }
    }
}
