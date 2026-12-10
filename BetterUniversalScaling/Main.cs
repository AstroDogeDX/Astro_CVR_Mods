using System;
using ABI_RC.Core;
using ABI_RC.Core.Player;
using ABI_RC.Core.UI;
using ABI_RC.Systems.AvatarScaling;
using ABI_RC.Systems.GestureRecognition;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace Astro.BetterUniversalScaling
{
    /// <summary>
    /// VR: keeps the game's Universal Scaling hand gesture (grip, or grip + trigger, then move hands in/out), and adds:
    ///  - turn your hands from side-by-side to one-above-the-other mid-gesture to copy the height of the player you're looking at;
    ///  - optional extended height limits (1 cm - 10 km, the range the game allows OSC).
    /// Implemented as a replacement for UniversalScaling.OnGestureStay that follows the game's own code, so gesture
    /// settings, snapping, the hand-span indicator, world rules and other mods hooking IsGripping keep working.
    /// </summary>
    public sealed class BetterUniversalScalingMod : MelonMod
    {
        internal static MelonPreferences_Entry<bool> Enabled;
        internal static MelonPreferences_Entry<bool> CopyGesture;
        internal static MelonPreferences_Entry<float> GazeAngle;
        internal static MelonPreferences_Entry<bool> ExtendedLimits;
        internal static MelonPreferences_Entry<bool> ShowHud;
        internal static MelonLogger.Instance Log;

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            var cat = MelonPreferences.CreateCategory("BetterUniversalScaling", "Better Universal Scaling");
            Enabled = cat.CreateEntry("Enabled", true, "Enabled",
                "Use this mod's version of the VR scaling gesture. Off: the game's own gesture, unchanged.");
            CopyGesture = cat.CreateEntry("CopyGesture", true, "Stacked hands copy height",
                "During the scaling gesture, turn your hands so one is above the other to copy the height of the player you're looking at; with nobody in view it resets you to your default height.");
            GazeAngle = cat.CreateEntry("GazeAngle", 12f, "Look-at angle (degrees)",
                "How close to the centre of your view a player has to be to count as 'looked at' (2 - 45).");
            ExtendedLimits = cat.CreateEntry("ExtendedLimits", false, "Extended height limits",
                "Lift the standard 0.2 m - 5 m range to the one the game allows OSC (1 cm - 10 km). A world that disables " +
                "scaling or sets its own height limits still wins.");
            ShowHud = cat.CreateEntry("ShowHud", true, "Show HUD messages",
                "Show a HUD message when a height is copied or reset.");

            try
            {
                HarmonyInstance.PatchAll(typeof(GestureStayPatch));
                Log.Msg("VR scaling gesture: stack your hands vertically to copy the height of the player you're looking at; with nobody in view it resets you to your default height.");
            }
            catch (Exception e)
            {
                Log.Error("Could not hook the VR scaling gesture; the game's own gesture stays in use. " + e);
            }
        }
    }

    [HarmonyPatch(typeof(UniversalScaling), "OnGestureStay")]
    internal static class GestureStayPatch
    {
        private static bool _errorLogged;

        private static bool Prefix(float distance, Transform leftHand, Transform rightHand)
        {
            if (!BetterUniversalScalingMod.Enabled.Value) return true;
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
                    BetterUniversalScalingMod.Log.Error("Gesture handling failed, falling back to the game's gesture (logged once): " + e);
                }
                return true;
            }
        }
    }

    internal static class GestureScaler
    {
        private const string HudCategory = "(Local) Client";
        private const string HudId = "BetterUniversalScaling.Copy";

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

            if (BetterUniversalScalingMod.CopyGesture.Value && ScalingPaused(distance, leftHand, rightHand))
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
            Vector3 up = PlayerSetup.Instance.transform.up;
            float vertical = Mathf.Abs(Vector3.Dot(between.normalized, up));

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

        // The remote player whose head is closest to the centre of your view, within GazeAngle and not behind a wall.
        private static PlayerBase FindLookedAtPlayer(PlayerSetup local)
        {
            Camera cam = local.activeCam;
            if (cam == null || CVRPlayerManager.Instance == null) return null;
            Vector3 eye = cam.transform.position;
            Vector3 forward = cam.transform.forward;
            float maxAngle = Mathf.Clamp(BetterUniversalScalingMod.GazeAngle.Value, 2f, 45f);
            int blockMask = Physics.DefaultRaycastLayers & ~((1 << CVRLayers.PlayerLocal) | (1 << CVRLayers.PlayerClone)
                            | (1 << CVRLayers.PlayerNetwork) | (1 << CVRLayers.UI) | (1 << CVRLayers.UIInternal)
                            | (1 << CVRLayers.MirrorReflection));

            PlayerBase best = null;
            float bestAngle = maxAngle;
            foreach (CVRPlayerEntity entity in CVRPlayerManager.Instance.NetworkPlayers)
            {
                PuppetMaster puppet = entity?.PuppetMaster;
                if (puppet == null) continue;
                Vector3 head = puppet.IsAvatarLoaded ? puppet.GetViewWorldPosition() : puppet.transform.position;
                Vector3 toHead = head - eye;
                float dist = toHead.magnitude;
                if (dist < 0.05f || dist > 100f) continue;
                float angle = Vector3.Angle(forward, toHead);
                if (angle > bestAngle) continue;
                if (Physics.Linecast(eye, head, blockMask, QueryTriggerInteraction.Ignore)) continue;
                best = puppet;
                bestAngle = angle;
            }
            return best;
        }

        private static void GetRange(out float min, out float max)
        {
            min = UniversalScaling.HeightMinimum;
            max = Mathf.Max(min, UniversalScaling.HeightMaximum);
            if (!BetterUniversalScalingMod.ExtendedLimits.Value) return;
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
                standard || !BetterUniversalScalingMod.ExtendedLimits.Value ? HeightSource.User : HeightSource.External);
        }

        // The game rounds gesture heights to whole centimetres; keep that above 20 cm, finer below so tiny heights still move.
        private static float Tidy(float h) => h >= 0.2f ? Mathf.Round(h * 100f) / 100f : Mathf.Round(h * 10000f) / 10000f;

        private static string Describe(float height) =>
            height < 0.1f ? (height * 100f).ToString("0.0") + " cm"
            : height >= 100f ? height.ToString("0") + " m"
            : height.ToString("0.00") + " m";

        private static void Hud(string headline, string text)
        {
            if (!BetterUniversalScalingMod.ShowHud.Value || CohtmlHud.Instance == null) return;
            CohtmlHud.Instance.ViewDropTextImmediate(HudCategory, headline, text, HudId, false);
        }
    }
}
