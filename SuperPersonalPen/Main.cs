using System;
using ABI_RC.Core;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.InteractionSystem.Base;
using ABI_RC.Core.UI;
using ABI_RC.Systems.InputManagement;
using ABI_RC.Systems.PersonalPen;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace Astro.SuperPersonalPen
{
    /// <summary>
    /// Quicker ways to clear or undo your Personal Pen drawing:
    ///  - turning the pen off (any way: quick menu, throw-away gesture, walking away from it) clears your drawing;
    ///  - pointing the other hand at the pen you're holding and pulling the trigger clears your drawing;
    ///  - in VR, shaking the pen back and forth undoes the last stroke (see ShakeToUndo.cs).
    /// Plus two optional VR extras: pen juggling (PenJuggle.cs) and a dip-to-colour palette (PenPalette.cs)
    /// with brushes (PenBrushes.cs).
    /// </summary>
    public sealed class SuperPersonalPenMod : MelonMod
    {
        internal static MelonLogger.Instance Log;

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            Settings.Create();
            Patch(typeof(PenOffPatch), "clear on pen off");
            Patch(typeof(ClickHeldPenPatch), "click held pen to clear");
            Patch(typeof(EraserClickPatch), "eraser click clear");
            Patch(typeof(JuggleSummonPatch), "pen juggling (summon)");
            Patch(typeof(JuggleThrowTimerPatch), "pen juggling (throw timer)");
            Patch(typeof(PaletteSpawnPatch), "palette colour on pen spawn");
            Patch(typeof(BrushDrawPatch), "brushes");
            Patch(typeof(EyedropperUseDownPatch), "eyedropper (trigger)");
            Patch(typeof(EyedropperUseUpPatch), "eyedropper (trigger release)");
            try { PenPalette.Init(); }
            catch (Exception e) { Log.Error("Pen palette setup failed: " + e); }
            Log.Msg("Pen off clears your drawing, clicking your held pen with the other hand clears it, and shaking the pen (VR) undoes a stroke. Each can be turned off in the settings.");
        }

        private void Patch(Type patch, string what)
        {
            try { HarmonyInstance.PatchAll(patch); }
            catch (Exception e) { Log.Error($"Could not hook {what}; that feature is off. " + e); }
        }

        public override void OnUpdate()
        {
            ShakeToUndo.Update();
            PenJuggle.Update();
            PenBrushes.Update();
            PenPalette.Update();
        }
    }

    // Every way of turning the personal pen off ends up here: the quick menu toggle, the throw-away gesture, leaving
    // the pen more than 20 m away, and world changes.
    [HarmonyPatch(typeof(PenManager), nameof(PenManager.TogglePersonalPen), new[] { typeof(bool) })]
    internal static class PenOffPatch
    {
        private static void Prefix(PenManager __instance, bool state)
        {
            if (state || !__instance.IsOwnPenActive || !Settings.ClearOnPenOff.Value) return;
            try { PenActions.Clear("Pen put away"); }
            catch (Exception e) { SuperPersonalPenMod.Log.Error("Clearing on pen off failed: " + e); }
        }
    }

    // Point your other hand's ray at the pen you're holding and pull the trigger: your drawing is cleared.
    // The ray only sees the first collider it hits, and that's the pen's own pickup collider, so this hooks the ray's
    // pickup check. While the trigger is held on your own held pen the check reports nothing, which stops the trigger
    // from pulling the pen into the other hand. Passing the pen over by grip or by touch still works.
    [HarmonyPatch(typeof(ControllerRay), "CheckPickupDirect")]
    internal static class ClickHeldPenPatch
    {
        private static bool Prefix(ControllerRay __instance, Transform ___hitTransform, bool ____interactDown, bool ____interact,
            ref Pickupable __result)
        {
            if (!Settings.ClickPenClears.Value || ___hitTransform == null) return true;
            PenController pen = PenManager.Instance?.LocalPen;
            if (pen == null || !pen.Pickup.IsGrabbedByMe || pen.Pickup.ControllerRay == __instance) return true;
            if (___hitTransform.GetComponentInParent<PenController>() != pen) return true;
            if (!____interactDown && !____interact) return true;   // just pointing: game behaviour (highlight etc.)

            if (____interactDown)
            {
                try { PenActions.Clear("Pen clicked"); }
                catch (Exception e) { SuperPersonalPenMod.Log.Error("Pen click clear failed: " + e); }
            }
            __result = null;
            return false;
        }
    }

    // The eraser point on the back of the pen normally toggles erase mode (flipping the pen already does that).
    // If a ray does reach it on your own pen, it clears your drawing too.
    [HarmonyPatch(typeof(PenEraseInteractable), "OnInteractDown")]
    internal static class EraserClickPatch
    {
        private static bool Prefix(PenController ____penController)
        {
            if (!Settings.ClickPenClears.Value) return true;
            PenController local = PenManager.Instance?.LocalPen;
            if (local == null || ____penController != local) return true;   // someone else's pen: leave it alone
            try
            {
                PenActions.Clear("Eraser clicked");
                return false;
            }
            catch (Exception e)
            {
                SuperPersonalPenMod.Log.Error("Eraser click clear failed, using the game's erase toggle: " + e);
                return true;
            }
        }
    }

    internal static class PenActions
    {
        private const string HudCategory = "(Local) Client";
        private const string HudId = "SuperPersonalPen";

        // Same as the quick menu's "Clear Pen" (single click): clears your own drawing for everyone.
        internal static void Clear(string why)
        {
            PenTrailManager trails = PenTrailManager.Instance;
            if (trails == null) return;
            bool hadDrawing = trails.GetOrCreateLocalPenTrail().PointCount > 0;
            if (!hadDrawing) return;   // nothing to clear (also skips the extra network message on world changes)
            trails.ClearLocalTrail();
            Hud("Pen cleared", why);
            Buzz(0.12f, 0.7f);
        }

        // Same as the quick menu's "Undo Segment".
        internal static void Undo()
        {
            PenTrailManager trails = PenTrailManager.Instance;
            if (trails == null) return;
            trails.QueueOutboundUndo();
            Hud("Pen undo", "Shake");
            Buzz(0.08f, 0.5f);
        }

        internal static void Hud(string headline, string text)
        {
            if (!Settings.ShowHud.Value || CohtmlHud.Instance == null) return;
            CohtmlHud.Instance.ViewDropTextImmediate(HudCategory, headline, text, HudId, false);
        }

        // A short pulse on the hand holding the pen (VR only; does nothing on desktop).
        internal static void Buzz(float duration, float amplitude)
        {
            if (!Settings.Haptics.Value || CVRInputManager.Instance == null) return;
            PenController pen = PenManager.Instance?.LocalPen;
            if (pen == null || !pen.Pickup.IsGrabbedByMe || pen.Pickup.ControllerRay == null) return;
            CVRHand hand = pen.Pickup.ControllerRay.hand;
            CVRInputManager.Instance.Vibrate(0f, duration, 160f, amplitude, hand);
        }
    }
}
