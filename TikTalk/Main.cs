using ABI_RC.Systems.Communications.Audio.TTS;
using MelonLoader;

namespace Astro.TikTalk;

public class TikTalk : MelonMod {

    public override void OnInitializeMelon() {
        MelonLogger.Msg($"Initializing {nameof(TikTalk)}...");
        Comms_TTSHandler.AddModule<TikTalkModule>(nameof(TikTalk), nameof(TikTalk));
    }

}