using System;
using ABI_RC.Core;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.Player;
using ABI_RC.Core.Savior;
using ABI_RC.Core.UI;
using ABI_RC.Core.UI.UIRework.Managers;
using ABI_RC.Systems.AvatarScaling;
using ABI_RC.Systems.InputManagement;
using HarmonyLib;
using MelonLoader;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Astro.DesktopScaling
{
    /// <summary>
    /// Desktop mode: Shift + scroll wheel changes your avatar height, and Shift + middle click copies the height of the
    /// player under the crosshair (or resets to default when there is none), all through the game's
    /// Universal Scaling system (the same path as the height setting and the VR scaling gesture),
    /// so world rules (scaling disabled, min/max height) and the "smooth scaling" setting all apply.
    /// </summary>
    public sealed class DesktopScalingMod : MelonMod
    {
        internal static MelonPreferences_Entry<bool> Enabled;
        internal static MelonPreferences_Entry<float> StepPercent;
        internal static MelonPreferences_Entry<bool> InvertScroll;
        internal static MelonPreferences_Entry<bool> SnapToDefault;
        internal static MelonPreferences_Entry<bool> ShowHud;
        internal static MelonPreferences_Entry<bool> ExtendedLimits;
        internal static MelonPreferences_Entry<bool> MiddleClickCopy;
        internal static MelonPreferences_Entry<bool> DebugLog;
        internal static MelonLogger.Instance Log;

        public override void OnUpdate() => ScrollScaler.CheckAfterStep();

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            var cat = MelonPreferences.CreateCategory("DesktopScaling", "Desktop Scaling");
            Enabled = cat.CreateEntry("Enabled", true, "Enabled",
                "Shift + scroll wheel changes your avatar height in desktop mode.");
            StepPercent = cat.CreateEntry("StepPercent", 5f, "Step (%)",
                "How much each scroll notch changes your height, in percent (0.5 - 50).");
            InvertScroll = cat.CreateEntry("InvertScroll", false, "Invert scroll",
                "Off: scroll up = taller. On: scroll up = shorter.");
            SnapToDefault = cat.CreateEntry("SnapToDefault", true, "Snap to default height",
                "Stop at the avatar's own height when scrolling past it.");
            ShowHud = cat.CreateEntry("ShowHud", true, "Show height on HUD",
                "Show the new height as a HUD message while scaling.");
            ExtendedLimits = cat.CreateEntry("ExtendedLimits", false, "Extended height limits",
                "Lift the standard 0.2 m - 5 m range to the one the game allows OSC (1 cm - 10 km). A world that disables " +
                "scaling or sets its own height limits still wins. Heights outside 0.2 m - 5 m apply instantly (no smoothing).");
            MiddleClickCopy = cat.CreateEntry("MiddleClickCopy", true, "Shift + middle click copies height",
                "Shift + middle click on a player (aimed with the crosshair, or with the mouse pointer while holding Ctrl to release the cursor) copies their height; on anything else it resets to your default height. Zoom ignores Shift + middle click.");
            DebugLog = cat.CreateEntry("DebugLog", false, "Debug log",
                "Log every scaling step to the MelonLoader console/log (for troubleshooting).");

            try
            {
                HarmonyInstance.PatchAll(typeof(InputManagerPatch));
                Log.Msg("Desktop mode: Shift + scroll wheel scales your avatar; Shift + middle click copies a player's height (or resets to default).");
            }
            catch (Exception e)
            {
                Log.Error("Could not hook the game's input update; Shift + scroll scaling is off. " + e);
            }
        }
    }

    [HarmonyPatch(typeof(CVRInputManager), "Update")]
    internal static class InputManagerPatch
    {
        // Runs right after the game has gathered this frame's input and before anything
        // (zoom, third-person distance, held-object push/pull, menus) reads the scroll value.
        private static void Postfix(CVRInputManager __instance) => ScrollScaler.Process(__instance);
    }

    internal static class ScrollScaler
    {
        private const string HudCategory = "(Local) Client";
        private const string HudId = "DesktopScaling.Height";
        private static float _nextBlockedNotice;
        private static bool _errorLogged;

        private static bool _blockZoomUntilRelease;
        private static readonly RaycastHit[] _hits = new RaycastHit[32];

        internal static void Process(CVRInputManager input)
        {
            try
            {
                if (!DesktopScalingMod.Enabled.Value) { _blockZoomUntilRelease = false; return; }
                Mouse mouse = Mouse.current;

                // A middle press that started with Shift held never reaches zoom, for as long as the button stays
                // down (even if Shift is let go first), so neither hold-to-zoom nor toggle zoom reacts to it.
                if (_blockZoomUntilRelease)
                {
                    if (mouse != null && mouse.middleButton.isPressed) input.zoom = false;
                    else _blockZoomUntilRelease = false;
                }

                if (!CanAct(input, out PlayerSetup player, out bool freeCursor)) return;

                if (DesktopScalingMod.MiddleClickCopy.Value && mouse != null && mouse.middleButton.wasPressedThisFrame)
                {
                    _blockZoomUntilRelease = true;
                    input.zoom = false;
                    // Ctrl-released cursor: pick the player under the mouse pointer instead of the crosshair.
                    Vector2? pointer = freeCursor ? mouse.position.ReadValue() : (Vector2?)null;
                    HandleMiddleClick(player, pointer);
                }

                // Scroll scaling stays crosshair-mode only: with the cursor free the wheel belongs to whatever it points at.
                float scroll = input.scrollValue;
                if (!freeCursor && scroll != 0f && !input.zoom) HandleScroll(input, player, scroll);   // not while middle-mouse zooming
            }
            catch (Exception e)
            {
                if (_errorLogged) return;
                _errorLogged = true;
                DesktopScalingMod.Log.Error("DesktopScaling input handling failed (logged once): " + e);
            }
        }

        // Shift held, desktop mode, playing (cursor locked, or released with the game's hold-Ctrl "unlock mouse"),
        // no menu or on-screen keyboard, avatar loaded.
        private static bool CanAct(CVRInputManager input, out PlayerSetup player, out bool freeCursor)
        {
            player = null;
            freeCursor = false;
            if (!input.inputEnabled) return false;
            MetaPort meta = MetaPort.Instance;
            if (meta == null || meta.isUsingVr) return false;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.shiftKey.isPressed) return false;
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (!input.unlockMouse) return false;
                freeCursor = true;
            }
            if (ViewManager.Instance != null && ViewManager.Instance.IsAnyMenuOpen) return false;
            if (KeyboardManager.Instance != null && KeyboardManager.Instance.IsViewShown) return false;
            player = PlayerSetup.Instance;
            return player != null && player.IsAvatarLoaded;
        }

        private static bool ScalingBlocked()
        {
            if (UniversalScaling.ManualScalingAllowed) return false;
            if (Time.unscaledTime >= _nextBlockedNotice)
            {
                _nextBlockedNotice = Time.unscaledTime + 2f;
                Hud("Avatar scaling", "This world doesn't allow avatar scaling");
            }
            return true;
        }

        // Shift + middle click: on a player = copy their height (same as the quick menu's "Copy Height"),
        // on anything else = back to your avatar's default height.
        private static void HandleMiddleClick(PlayerSetup player, Vector2? pointer)
        {
            if (ScalingBlocked()) return;
            float initial = player.InitialHeight;
            PlayerBase target = FindPlayerUnderCrosshair(player, pointer);

            if (target != null)
            {
                string name = string.IsNullOrEmpty(target.PlayerUsername) ? "Player" : target.PlayerUsername;
                if (!target.IsAvatarLoaded)
                {
                    Hud("Copy height", name + "'s avatar hasn't loaded yet");
                    return;
                }
                float wanted = target.AvatarHeight;
                bool ok = SetHeight(wanted);
                float now = player.DesiredHeight;
                Debug($"copy from {name}: theirs={wanted:0.#####} ok={ok} -> desired={now:0.#####}");
                if (ok)
                    Hud("Copied " + name + "'s height", Describe(now, initial) + (Mathf.Abs(now - wanted) > wanted * 0.01f ? " (height limit)" : ""));
                return;
            }

            bool reset = SetHeight(initial);
            Debug($"reset to default: initial={initial:0.####} ok={reset} -> desired={player.DesiredHeight:0.####}");
            if (reset) Hud("Default height", Describe(player.DesiredHeight, initial));
        }

        // The game's own ray only picks players while a menu is open or the cursor is free, so cast our own
        // from the crosshair. Remote players count; your own avatar and non-solid triggers are passed through;
        // anything solid in front of a player blocks it.
        private static PlayerBase FindPlayerUnderCrosshair(PlayerSetup local, Vector2? pointer)
        {
            Camera cam = local.activeCam;
            if (cam == null) return null;
            int mask = (local.desktopRay != null ? (int)local.desktopRay.generalMask : Physics.DefaultRaycastLayers)
                       | (1 << CVRLayers.PlayerNetwork);
            mask &= ~((1 << CVRLayers.IgnoreRaycast) | (1 << CVRLayers.UI) | (1 << CVRLayers.PlayerLocal)
                      | (1 << CVRLayers.MirrorReflection) | (1 << CVRLayers.UIInternal));

            // Crosshair (screen centre) normally; the mouse pointer when the cursor is released with Ctrl.
            Ray ray = pointer.HasValue ? cam.ScreenPointToRay(pointer.Value)
                                       : new Ray(cam.transform.position, cam.transform.forward);
            int count = Physics.RaycastNonAlloc(ray, _hits, 100f, mask, QueryTriggerInteraction.Collide);
            Array.Sort(_hits, 0, count, HitDistance.Instance);
            for (int i = 0; i < count; i++)
            {
                Collider collider = _hits[i].collider;
                if (collider == null) continue;
                PlayerBase hitPlayer = collider.GetComponentInParent<PlayerBase>();
                if (hitPlayer != null)
                {
                    if (hitPlayer.IsLocalPlayer) continue;
                    return hitPlayer;
                }
                if (!collider.isTrigger) return null;
            }
            return null;
        }

        private sealed class HitDistance : System.Collections.Generic.IComparer<RaycastHit>
        {
            internal static readonly HitDistance Instance = new HitDistance();
            public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
        }

        private static void HandleScroll(CVRInputManager input, PlayerSetup player, float scroll)
        {
            // Shift + scroll is ours: keep third-person distance and held-object push/pull from also reacting.
            input.scrollValue = 0f;
            input.objectPushPull = 0f;

            if (ScalingBlocked()) return;

            int direction = scroll > 0f ? 1 : -1;
            if (DesktopScalingMod.InvertScroll.Value) direction = -direction;
            float factor = 1f + Mathf.Clamp(DesktopScalingMod.StepPercent.Value, 0.5f, 50f) / 100f;

            float current = player.DesiredHeight;
            float initial = player.InitialHeight;
            GetRange(out float min, out float max);

            // Already at (or past) the limit in the direction of travel: say so instead of jumping back into range.
            if ((direction > 0 && current >= max * 0.999f) || (direction < 0 && current <= min * 1.001f))
            {
                Debug($"step dir={direction} current={current:0.#####} range={min:0.###}-{max:0.###} -> at limit, nothing set");
                Hud("Avatar height", Describe(current, initial) + (direction > 0 ? " (maximum)" : " (minimum)"));
                return;
            }

            float target = direction > 0 ? current * factor : current / factor;
            // Keep numbers tidy (0.1 mm), but never let rounding swallow a step at tiny heights.
            float rounded = Mathf.Round(target * 10000f) / 10000f;
            if (Mathf.Abs(rounded - current) > current * 0.002f) target = rounded;

            // Stop on the avatar's own height when scrolling across it. "At default" is judged with a
            // tolerance (0.5% of the default): the game ignores changes under 0.1% of the current height,
            // so snapping from a height a hair off the default would be a no-op and the detent would never release.
            bool atDefault = initial > 0f && Mathf.Abs(current - initial) <= initial * 0.005f;
            bool snapped = false;
            if (DesktopScalingMod.SnapToDefault.Value && initial > 0f && !atDefault
                && (current - initial) * (target - initial) < 0f)
            {
                target = initial;
                snapped = true;
            }

            target = Mathf.Clamp(target, min, max);
            bool ok = SetHeight(target);
            float now = player.DesiredHeight;
            Debug($"step dir={direction} scroll={scroll:0.###} current={current:0.#####} initial={initial:0.####} atDefault={atDefault} snapped={snapped} target={target:0.#####} range={min:0.###}-{max:0.###} " +
                  $"set={ok} -> desired={now:0.#####} actual={player.AvatarHeight:0.#####} mode={player.CurrentScalingMode} smooth={UniversalScaling.SmoothScaling}");
            if (ok)
            {
                Hud("Avatar height", Describe(now, initial));
                _checkAt = Time.unscaledTime + 1.5f;
                _checkTarget = target;
            }
        }

        // The height range this mod scales within. Standard: the game's user range (0.2 - 5 m, or the world's limits).
        // ExtendedLimits: the range the game allows OSC (0.01 m - 10 km); a world's own limits still apply.
        private static void GetRange(out float min, out float max)
        {
            min = UniversalScaling.HeightMinimum;
            max = Mathf.Max(min, UniversalScaling.HeightMaximum);
            if (!DesktopScalingMod.ExtendedLimits.Value) return;
            if (min <= UniversalScaling.UserMinHeight) min = UniversalScaling.AbsoluteMinHeight;
            if (max >= UniversalScaling.UserMaxHeight) max = UniversalScaling.AbsoluteMaxHeight;
        }

        // Inside the standard range: the game's "User" path (same as the height slider; honours smooth scaling).
        // Outside it (ExtendedLimits only): the game's "External" path used by OSC, which applies instantly and
        // still refuses when the world disallows scaling and clamps to the world's own limits.
        private static bool SetHeight(float meters)
        {
            float min = UniversalScaling.HeightMinimum;
            float max = Mathf.Max(min, UniversalScaling.HeightMaximum);
            bool inStandardRange = meters >= min && meters <= max;
            return UniversalScaling.TrySetHeight(meters,
                inStandardRange || !DesktopScalingMod.ExtendedLimits.Value ? HeightSource.User : HeightSource.External);
        }

        private static float _checkAt = -1f;
        private static float _checkTarget;

        // 1.5 s after the last step: did the game keep the height we asked for?
        internal static void CheckAfterStep()
        {
            if (_checkAt < 0f || Time.unscaledTime < _checkAt) return;
            _checkAt = -1f;
            PlayerSetup player = PlayerSetup.Instance;
            if (player == null) return;
            float desired = player.DesiredHeight;
            Debug($"settled: asked={_checkTarget:0.####} desired={desired:0.####} actual={player.AvatarHeight:0.####} initial={player.InitialHeight:0.####} mode={player.CurrentScalingMode}" +
                  (Mathf.Abs(desired - _checkTarget) > _checkTarget * 0.01f ? "  <-- CHANGED BY SOMETHING ELSE" : ""));
        }

        private static void Debug(string message)
        {
            if (DesktopScalingMod.DebugLog.Value) DesktopScalingMod.Log.Msg(message);
        }

        private static string Describe(float height, float initial)
        {
            string text = height < 0.1f ? (height * 100f).ToString("0.0") + " cm"
                        : height >= 100f ? height.ToString("0") + " m"
                        : height.ToString("0.00") + " m";
            if (initial > 0f)
            {
                float percent = height / initial * 100f;
                text += Mathf.Abs(percent - 100f) < 0.05f ? " (default)" : " (" + percent.ToString("0") + "% of default)";
            }
            return text;
        }

        private static void Hud(string headline, string text)
        {
            if (!DesktopScalingMod.ShowHud.Value || CohtmlHud.Instance == null) return;
            CohtmlHud.Instance.ViewDropTextImmediate(HudCategory, headline, text, HudId, false);
        }
    }
}
