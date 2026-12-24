using MelonLoader;

namespace Astro.SuperPersonalPen
{
    internal static class Settings
    {
        internal static MelonPreferences_Entry<bool> ClearOnPenOff;
        internal static MelonPreferences_Entry<bool> ClickPenClears;
        internal static MelonPreferences_Entry<bool> ShowHud;
        internal static MelonPreferences_Entry<bool> Haptics;

        internal static MelonPreferences_Entry<string> Brush;
        internal static MelonPreferences_Entry<float> SprayRadius;
        internal static MelonPreferences_Entry<float> SprayDensity;
        internal static MelonPreferences_Entry<float> DashLength;

        internal static MelonPreferences_Entry<bool> Palette;
        internal static MelonPreferences_Entry<float> PaletteSize;
        internal static MelonPreferences_Entry<float> PaletteHeight;
        internal static MelonPreferences_Entry<float> PaletteForward;
        internal static MelonPreferences_Entry<float> RainbowLength;
        internal static MelonPreferences_Entry<float> EyedropperSmoothing;
        internal static MelonPreferences_Entry<float> EyedropperRange;
        internal static MelonPreferences_Entry<bool> EyedropperOwnAvatar;
        internal static MelonPreferences_Entry<string> PaletteColor;

        internal static MelonPreferences_Entry<bool> ShakeToUndo;
        internal static MelonPreferences_Entry<float> ShakeSpeed;
        internal static MelonPreferences_Entry<int> ShakeCount;
        internal static MelonPreferences_Entry<float> ShakeCooldown;
        internal static MelonPreferences_Entry<bool> DebugShake;

        internal static MelonPreferences_Entry<bool> Juggle;
        internal static MelonPreferences_Entry<int> JuggleBest;

        internal static void Create()
        {
            var general = MelonPreferences.CreateCategory("SuperPersonalPen_General", "Super Personal Pen (General)");
            var brushes = MelonPreferences.CreateCategory("SuperPersonalPen_Brushes", "Super Personal Pen (Brushes)");
            var palette = MelonPreferences.CreateCategory("SuperPersonalPen_Palette", "Super Personal Pen (Palette)");
            var shake = MelonPreferences.CreateCategory("SuperPersonalPen_Shake", "Super Personal Pen (Shake to Undo)");
            var juggling = MelonPreferences.CreateCategory("SuperPersonalPen_Juggling", "Super Personal Pen (Juggling)");

            // Read the original flat section only on the first run. Keep it hidden and leave it untouched.
            var imported = general.CreateEntry("ImportedOldSettings", false, "Imported old settings", null, true);
            var old = imported.Value ? null : MelonPreferences.CreateCategory("SuperPersonalPen", "Super Personal Pen", true, false);

            MelonPreferences_Entry<T> Add<T>(MelonPreferences_Category category, string id, T defaultValue,
                string label, string description)
            {
                var entry = category.CreateEntry(id, defaultValue, label, description);
                if (old != null)
                    entry.Value = old.CreateEntry(id, defaultValue, null, null, true).Value;
                return entry;
            }

            ClearOnPenOff = Add(general, "ClearOnPenOff", true, "Clear when the pen is turned off",
                "Turning your pen off (quick menu, throw-away gesture, walking away from it, changing worlds) clears your drawing.");
            ClickPenClears = Add(general, "ClickPenClears", true, "Click held pen to clear",
                "Point your other hand at the pen you're holding and pull the trigger to clear your drawing. When disabled, the trigger can pull the pen into that hand.");
            ShowHud = Add(general, "ShowHud", true, "Show HUD messages",
                "Show a HUD message when your drawing is cleared or a stroke is undone.");
            Haptics = Add(general, "Haptics", true, "Haptic feedback (VR)",
                "Buzz the hand holding the pen when your drawing is cleared or a stroke is undone.");

            Brush = Add(brushes, "Brush", "Pen", "Brush",
                "Pen (normal strokes), Spray (a spray can of tiny dots), Calligraphy (thick or thin depending on direction) or Dashed. Also pickable from the palette.");
            SprayRadius = Add(brushes, "SprayRadius", 0.04f, "Spray radius (m)",
                "How wide the spray brush sprays, in metres at normal scale (0.005 - 0.3).");
            SprayDensity = Add(brushes, "SprayDensity", 80f, "Spray dots per second",
                "How many dots the spray brush makes per second while you hold the trigger (5 - 300). Each dot uses 3 of your pen's ~131,000 trail points.");
            DashLength = Add(brushes, "DashLength", 0.03f, "Dash length (m)",
                "How long each dash of the dashed brush is, in metres at normal scale (0.005 - 0.5). The gaps are three quarters of that.");

            Palette = Add(palette, "Palette", true, "Dip-to-colour palette (VR)",
                "While you hold the pen, a colour palette floats above your other hand. Dip the pen tip into it to change the pen colour or thickness, or to switch on rainbow strokes.");
            PaletteSize = Add(palette, "PaletteSize", 0.12f, "Palette size (m)",
                "Width of the palette in metres at normal scale (0.05 - 0.4). It grows and shrinks with your avatar.");
            PaletteHeight = Add(palette, "PaletteHeight", 0.1f, "Palette height above hand (m)",
                "How far above your other hand the palette floats, in metres at normal scale (0 - 0.4).");
            PaletteForward = Add(palette, "PaletteForward", 0.03f, "Palette forward offset (m)",
                "How far in front of your other hand the palette floats, in metres at normal scale (-0.2 - 0.3).");
            RainbowLength = Add(palette, "RainbowLength", 0.5f, "Rainbow length (m)",
                "With rainbow strokes, how far the pen tip travels for one full trip through the rainbow, in metres at normal scale (0.05 - 5).");
            EyedropperSmoothing = palette.CreateEntry("EyedropperSmoothing", 75f, "Eyedropper smoothing (ms)",
                "Steady small hand movements while holding the trigger. Higher values smooth more. Set to 0 to turn it off (0 to 200 ms).");
            EyedropperRange = palette.CreateEntry("EyedropperRange", 100f, "Eyedropper beam range (m)",
                "Maximum beam length in world metres, independent of avatar size (1 to 500). The beam stops at the first surface or the camera's draw distance.");
            EyedropperOwnAvatar = Add(palette, "EyedropperOwnAvatar", false, "Eyedropper picks your own avatar",
                "Let the eyedropper pick colours from your own avatar (your hands and body). When disabled, it looks straight past you.");
            PaletteColor = Add(palette, "PaletteColor", "", "Saved pen colour",
                "The last colour you dipped, as #RRGGBB, or \"rainbow\". Empty = the pen follows your player colour (the game's default).");

            ShakeToUndo = Add(shake, "ShakeToUndo", true, "Shake to undo (VR)",
                "Shake the pen quickly back and forth while holding it (not drawing) to undo the last stroke.");
            ShakeSpeed = Add(shake, "ShakeSpeed", 400f, "Shake speed (deg/s)",
                "How fast each flick of the shake has to turn the pen, in degrees per second (200 - 1000). Higher = harder to trigger by accident.");
            ShakeCount = Add(shake, "ShakeCount", 3, "Direction changes",
                "How many times the shake has to change direction (2 - 8). 3 = left, right, left, right. Higher = harder to trigger by accident.");
            ShakeCooldown = Add(shake, "ShakeCooldown", 1f, "Undo cooldown (s)",
                "After a shake undoes a stroke, how long to wait before another shake can undo (0 - 3 seconds). Lower = undo several strokes faster by shaking repeatedly.");
            DebugShake = Add(shake, "DebugShake", false, "Debug shake detection",
                "Log every flick the shake detector sees (speed, angle, timing) to help tune the shake settings.");

            Juggle = Add(juggling, "PenJuggle", false, "Pen juggling (VR)",
                "Throw the pen away, then summon it back with the point gesture while it's still tumbling. Each summon restarts the throw's poof timer and scores a point. Catch it or let it poof to end the round.");
            JuggleBest = Add(juggling, "JuggleBest", 0, "Best score",
                "Your best pen juggling score. Set to 0 to reset it.");

            if (old == null) return;
            brushes.SaveToFile(false);
            palette.SaveToFile(false);
            shake.SaveToFile(false);
            juggling.SaveToFile(false);
            imported.Value = true;
            general.SaveToFile(false);
        }
    }
}
