using MelonLoader;

namespace Astro.SuperUniversalScaling
{
    internal static class DesktopSettings
    {
        internal const string CategoryId = "SuperUniversalScaling_Desktop";

        internal static MelonPreferences_Category Category;
        internal static MelonPreferences_Entry<bool> Enabled;
        internal static MelonPreferences_Entry<float> StepPercent;
        internal static MelonPreferences_Entry<bool> InvertScroll;
        internal static MelonPreferences_Entry<bool> SnapToDefault;
        internal static MelonPreferences_Entry<bool> ShowHud;
        internal static MelonPreferences_Entry<bool> ExtendedLimits;
        internal static MelonPreferences_Entry<bool> MiddleClickCopy;
        internal static MelonPreferences_Entry<bool> DebugLog;

        internal static void Create()
        {
            var cat = Category = MelonPreferences.CreateCategory(CategoryId, "Super Universal Scaling (Desktop)");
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
        }
    }

    internal static class VrSettings
    {
        internal const string CategoryId = "SuperUniversalScaling_VR";

        internal static MelonPreferences_Category Category;
        internal static MelonPreferences_Entry<bool> Enabled;
        internal static MelonPreferences_Entry<bool> CopyGesture;
        internal static MelonPreferences_Entry<float> GazeAngle;
        internal static MelonPreferences_Entry<bool> ExtendedLimits;
        internal static MelonPreferences_Entry<bool> ShowHud;

        internal static void Create()
        {
            var cat = Category = MelonPreferences.CreateCategory(CategoryId, "Super Universal Scaling (VR)");
            Enabled = cat.CreateEntry("Enabled", true, "Enabled",
                "Use this mod's version of the VR scaling gesture. Off: the game's own gesture, unchanged.");
            CopyGesture = cat.CreateEntry("CopyGesture", true, "Stacked hands copy height",
                "During the scaling gesture, turn your hands so one is above the other to copy the height of the player you're looking at; with nobody in view it resets you to your default height.");
            GazeAngle = cat.CreateEntry("GazeAngle", 12f, "Look-at angle (degrees)",
                "How close your headset must point to a player's head or torso (2 to 45 degrees). Smaller angles help pick one player in a crowd.");
            ExtendedLimits = cat.CreateEntry("ExtendedLimits", false, "Extended height limits",
                "Lift the standard 0.2 m - 5 m range to the one the game allows OSC (1 cm - 10 km). A world that disables " +
                "scaling or sets its own height limits still wins.");
            ShowHud = cat.CreateEntry("ShowHud", true, "Show HUD messages",
                "Show a HUD message when a height is copied or reset.");
        }
    }

    internal static class Settings
    {
        // Older separate mods whose settings are carried over once.
        private const string OldDesktopId = "DesktopScaling";
        private const string OldVrId = "BetterUniversalScaling";

        // One-time import of the settings saved by the old DesktopScaling and BetterUniversalScaling mods, so
        // switching to this mod keeps your choices. A hidden flag makes sure it only happens on the first run.
        // Old entries that were never saved just come back as defaults, which are the same as this mod's.
        internal static void ImportOldModSettings()
        {
            var flag = DesktopSettings.Category.CreateEntry("ImportedOldSettings", false, "Imported old settings", null, true);
            if (flag.Value) return;

            var desktop = OldCategory(OldDesktopId);
            Copy(desktop, DesktopSettings.Enabled);
            Copy(desktop, DesktopSettings.StepPercent);
            Copy(desktop, DesktopSettings.InvertScroll);
            Copy(desktop, DesktopSettings.SnapToDefault);
            Copy(desktop, DesktopSettings.ShowHud);
            Copy(desktop, DesktopSettings.ExtendedLimits);
            Copy(desktop, DesktopSettings.MiddleClickCopy);
            Copy(desktop, DesktopSettings.DebugLog);

            var vr = OldCategory(OldVrId);
            Copy(vr, VrSettings.Enabled);
            Copy(vr, VrSettings.CopyGesture);
            Copy(vr, VrSettings.GazeAngle);
            Copy(vr, VrSettings.ExtendedLimits);
            Copy(vr, VrSettings.ShowHud);

            flag.Value = true;
            DesktopSettings.Category.SaveToFile(false);
            VrSettings.Category.SaveToFile(false);
            SuperUniversalScalingMod.Log.Msg("Carried over any settings saved by the old DesktopScaling / BetterUniversalScaling mods.");
        }

        // The old mods are no longer loaded, so their saved sections are only read here: a hidden category that is
        // never written back.
        private static MelonPreferences_Category OldCategory(string id) =>
            MelonPreferences.GetCategory(id) ?? MelonPreferences.CreateCategory(id, id, true, false);

        // Creating an entry loads its saved value from the preferences file (or the default if there is none).
        private static void Copy<T>(MelonPreferences_Category old, MelonPreferences_Entry<T> target)
        {
            var entry = old.GetEntry<T>(target.Identifier) ?? old.CreateEntry(target.Identifier, target.DefaultValue, null, null, true);
            target.Value = entry.Value;
        }
    }
}
