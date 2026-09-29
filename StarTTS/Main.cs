using ABI_RC.Systems.Communications.Audio.TTS;
using MelonLoader;

namespace Astro.StarTTS;

public class StarTTS : MelonMod {

    public override void OnInitializeMelon() {
        MelonLogger.Msg($"Initializing {nameof(StarTTS)}...");
        Comms_TTSHandler.AddModule<StarTTSModule>(nameof(StarTTS), nameof(StarTTS));
    }

}
