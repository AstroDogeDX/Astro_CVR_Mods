using ABI_RC.Systems.Communications.Audio.TTS;
using MelonLoader;

namespace Astro.FishTTS;

public class FishTTS : MelonMod {

    /// <summary>The id of our module, which is also what the game saves as the selected TTS module.</summary>
    internal const string ModuleId = nameof(FishTTS);

    public override void OnInitializeMelon() {
        MelonLogger.Msg($"Initializing {nameof(FishTTS)}...");

        FishTTSSettings.Init();

        // Submitting a new key in the settings is as good as pressing the button
        FishTTSSettings.ApiKey.OnEntryValueChanged.Subscribe((_, _) => FishTTSModule.Instance?.StartRefresh(true));

        // The box is only there to receive ids, so it's emptied once they've been picked up (which also lets the same id be submitted again)
        FishTTSSettings.AddVoice.OnEntryValueChanged.Subscribe((_, text) => {
            if (string.IsNullOrWhiteSpace(text)) return;
            FishTTSModule.Instance?.StartAddVoices(text);
            FishTTSSettings.AddVoice.Value = "";
        });

        Comms_TTSHandler.AddModule<FishTTSModule>(ModuleId, "Fish Audio");
    }

    public override void OnLateInitializeMelon() {
        FishTTSModule module = FishTTSModule.Instance;
        if (module == null) return;

        // Late, so UI Expansion Kit is guaranteed to have been loaded already if it's there
        try {
            UixIntegration.Register(() => module.StartRefresh(true), () => module.RemoveSelectedVoice());
        }
        catch (Exception e) {
            MelonLogger.Warning($"Could not add the buttons to the mod settings page, is UI Expansion Kit installed? Changing the API key still refreshes the voices. ({e.GetType().Name})");
        }

        LiveVoice.Install(HarmonyInstance);

        try {
            QuickMenuIntegration.Register(module);
        }
        catch (Exception e) {
            MelonLogger.Warning($"Could not add the Fish Audio page to the quick menu, is the game up to date? ({e.GetType().Name}: {e.Message})");
        }
    }

    public override void OnUpdate() {
        MainThread.Drain();
        LiveMonitor.Tick();
    }

}
