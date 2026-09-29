using ABI_RC.Systems.Communications.Audio.TTS;
using MelonLoader;

namespace Astro.ChatterboxTTS;

public class ChatterboxTTS : MelonMod {

    public override void OnInitializeMelon() {
        MelonLogger.Msg($"Initializing {nameof(ChatterboxTTS)}...");
        Comms_TTSHandler.AddModule<ChatterboxTTSModule>(nameof(ChatterboxTTS), nameof(ChatterboxTTS));
    }

}
