using System;
using MelonLoader;

namespace Astro.SuperUniversalScaling
{
    /// <summary>
    /// Avatar height controls built on the game's Universal Scaling system, so world rules (scaling disabled,
    /// min/max height) and the smooth scaling setting all apply.
    ///  - Desktop: Shift + scroll to scale, Shift + middle click to copy a player's height or reset (see DesktopScaling.cs).
    ///  - VR: the scaling gesture, plus stacked hands to copy the looked-at player's height or reset (see VrScaling.cs).
    /// </summary>
    public sealed class SuperUniversalScalingMod : MelonMod
    {
        internal static MelonLogger.Instance Log;

        public override void OnInitializeMelon()
        {
            Log = LoggerInstance;
            DesktopSettings.Create();
            VrSettings.Create();
            Settings.ImportOldModSettings();

            try
            {
                HarmonyInstance.PatchAll(typeof(InputManagerPatch));
                Log.Msg("Desktop: Shift + scroll wheel scales your avatar; Shift + middle click copies a player's height (or resets to default).");
            }
            catch (Exception e)
            {
                Log.Error("Could not hook the game's input update; desktop scaling is off. " + e);
            }

            try
            {
                HarmonyInstance.PatchAll(typeof(GestureStayPatch));
                HarmonyInstance.PatchAll(typeof(StackedHandsViewPatch));
                Log.Msg("VR: stack your hands vertically during the scaling gesture to copy the height of the player you're looking at (or reset to default with nobody in view).");
            }
            catch (Exception e)
            {
                Log.Error("Could not hook the VR scaling gesture; the game's own gesture stays in use. " + e);
            }
        }

        public override void OnUpdate() => ScrollScaler.CheckAfterStep();
    }
}
