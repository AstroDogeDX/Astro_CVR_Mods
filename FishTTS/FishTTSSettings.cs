using System.ComponentModel;
using MelonLoader;
using MelonLoader.Preferences;
using MelonLoader.Utils;

namespace Astro.FishTTS;

// The Description attributes are what UI Expansion Kit shows in its dropdowns

public enum FishModel {
    [Description("S2.1 Pro (Free)")] S21ProFree,
    [Description("S2.1 Pro (Paid)")] S21Pro,
    [Description("S2 Pro (Paid)")] S2Pro,
    [Description("Drama 3 (Paid)")] Drama3,
}

public enum FishLatency {
    [Description("Balanced")] Balanced,
    [Description("Normal (best quality)")] Normal,
    [Description("Low (fastest)")] Low,
}

internal static class FishTTSSettings {

    public const string CategoryId = "FishTTS";

    public static MelonPreferences_Category Category { get; private set; }
    public static MelonPreferences_Entry<string> ApiKey { get; private set; }
    public static MelonPreferences_Entry<FishModel> Model { get; private set; }
    public static MelonPreferences_Entry<FishLatency> Latency { get; private set; }
    public static MelonPreferences_Entry<float> Speed { get; private set; }
    public static MelonPreferences_Entry<float> Volume { get; private set; }
    public static MelonPreferences_Entry<float> Temperature { get; private set; }
    public static MelonPreferences_Entry<int> MaxCharacters { get; private set; }
    public static MelonPreferences_Entry<string> AddVoice { get; private set; }
    public static MelonPreferences_Entry<bool> StreamThroughMicrophone { get; private set; }
    public static MelonPreferences_Entry<int> StreamBufferMs { get; private set; }
    public static MelonPreferences_Entry<bool> HearYourself { get; private set; }

    public static void Init() {
        Category = MelonPreferences.CreateCategory(CategoryId, CategoryId);

        // Our own file, so the API key doesn't end up in the shared MelonPreferences.cfg
        Category.SetFilePath(Path.Combine(MelonEnvironment.UserDataDirectory, "FishTTS.cfg"), true, false);

        ApiKey = Category.CreateEntry("API Key", "", "API Key",
            description: "Your Fish Audio API key, from https://fish.audio/app/api-keys. Press the button below (or just submit the new key) to load your voices");
        Model = Category.CreateEntry("Model", FishModel.S21ProFree, "Model",
            description: "The free model is the same as S2.1 Pro, but has no latency or uptime guarantees and is subject to fair-use limits. The paid models need credit on your Fish Audio account. Drama 3 is built for directions in [brackets] and sounds like [sigh]");
        Latency = Category.CreateEntry("Latency", FishLatency.Balanced, "Latency",
            description: "Trades quality for speed on Fish Audio's side. It mostly changes how soon the first audio is ready, but a message is only played once all of it has been generated, so don't expect much of a difference");
        Speed = Category.CreateEntry("Speed", 1f, "Speed",
            description: "How fast the voice talks. 1 is normal speed",
            validator: new ValueRange<float>(0.5f, 2f));
        Volume = Category.CreateEntry("Volume", 0f, "Volume (dB)",
            description: "Louder or quieter than the voice normally is, in decibels. 0 is unchanged",
            validator: new ValueRange<float>(-20f, 20f));
        Temperature = Category.CreateEntry("Temperature", 0.7f, "Temperature",
            description: "Lower values sound more consistent, higher values more expressive (and more prone to oddities)",
            validator: new ValueRange<float>(0f, 1f));
        MaxCharacters = Category.CreateEntry("Max Characters", 500, "Max Characters",
            description: "Messages longer than this are not spoken",
            validator: new ValueRange<int>(1, 2000));
        AddVoice = Category.CreateEntry("Add Voice", "", "Add Voice by ID",
            description: "Paste the id (or fish.audio link) of any voice from the Fish Audio voice library and submit it. The voice is looked up, saved, and added to your voice list");

        StreamThroughMicrophone = Category.CreateEntry("Stream Through Microphone", false, "Stream Through Microphone",
            description: "Instead of the game's TTS, send the speech out through the voice chat as it is being generated, like it was said into your microphone. It starts sooner, and it goes out even while you're muted. The chat text is shown as usual");
        StreamBufferMs = Category.CreateEntry("Stream Buffer", 120, "Stream Buffer (ms)",
            description: "How much speech to collect before sending it out when streaming. More is smoother if your connection is jumpy, but it starts later by the same amount",
            validator: new ValueRange<int>(0, 1000));
        HearYourself = Category.CreateEntry("Hear Yourself", true, "Hear Yourself (Streaming)",
            description: "Also play the streamed speech to you, through the game's TTS volume. Turn this off if you already hear it twice");

        // Write the file out now so it's there to be found with the defaults in it
        Category.SaveToFile(false);
    }

    /// <summary>The value of the model header the API expects.</summary>
    public static string ModelHeader => Model.Value switch {
        FishModel.S21Pro => "s2.1-pro",
        FishModel.S2Pro => "s2-pro",
        FishModel.Drama3 => "drama-3",
        _ => "s2.1-pro-free",
    };

    public static string LatencyValue => Latency.Value switch {
        FishLatency.Normal => "normal",
        FishLatency.Low => "low",
        _ => "balanced",
    };
}
