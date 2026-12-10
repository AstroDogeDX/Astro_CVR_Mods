using System.Runtime.CompilerServices;
using UIExpansionKit.API;

namespace Astro.FishTTS;

/// <summary>
/// Adds the extras that UI Expansion Kit can give our settings page. Kept in its own class, and only called inside
/// a try/catch, so the mod keeps working (minus the buttons) when UI Expansion Kit isn't installed.
/// </summary>
internal static class UixIntegration {

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Register(Action onApply, Action onRemoveVoice) {
        var menu = ExpansionKitApi.GetSettingsCategory(FishTTSSettings.CategoryId);
        menu.AddSimpleButton("Apply and Refresh Voices", onApply);
        menu.AddSimpleButton("Remove Selected Saved Voice", onRemoveVoice);

        // Sliders instead of number boxes for the ranged values
        ExpansionKitApi.RegisterSettingsRange(FishTTSSettings.CategoryId, FishTTSSettings.Speed.Identifier, (0.5, 2.0), 0.05);
        ExpansionKitApi.RegisterSettingsRange(FishTTSSettings.CategoryId, FishTTSSettings.Volume.Identifier, (-20.0, 20.0), 1.0);
        ExpansionKitApi.RegisterSettingsRange(FishTTSSettings.CategoryId, FishTTSSettings.Temperature.Identifier, (0.0, 1.0), 0.05);
    }
}
