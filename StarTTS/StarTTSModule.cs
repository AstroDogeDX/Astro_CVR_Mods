using System.Net.Http;
using ABI_RC.Systems.Communications.TTS;
using MelonLoader;
using MelonLoader.Utils;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Newtonsoft.Json;

namespace Astro.StarTTS;

public class StarTTSModule : Comms_TTSModule {

    private const string BaseURL = "https://speech.seedy.cc";
    private const int MaxCharacters = 500;

    private static readonly string VoicesCachePath = Path.Combine(MelonEnvironment.UserDataDirectory, "StarTTS_Voices.json");

    // Dead voices take ~10s to fail with a 502, so give the synthesize requests some room
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30) };

    public override void Initialize() {
        // The TTS handler calls this synchronously and discards the module if it has no voices afterwards,
        // so the voice list must be ready before we return. Fall back to the last fetched list if the API is down.
        List<string> voices = FetchVoices() ?? LoadCachedVoices();
        if (voices == null) {
            MelonLogger.Error("Error: Could not fetch the voice list and there is no cached copy. StarTTS will be unavailable.");
            return;
        }

        foreach (string voice in voices.OrderBy(v => v, StringComparer.OrdinalIgnoreCase)) {
            Voices[voice] = voice;
        }
        MelonLogger.Msg($"Loaded {Voices.Count} voices.");
    }

    public override short[] Process(string msg) {

        try {

            if (string.IsNullOrWhiteSpace(msg) || msg.Length > MaxCharacters) {
                MelonLogger.Error($"Error: The text is either empty or longer than {MaxCharacters} characters.");
                return null;
            }

            byte[] audio = GetAudioFromAPI(CurrentVoice, msg);
            if (audio == null) {
                MelonLogger.Error("Error: Failed to retrieve audio data from API.");
                return null;
            }

            return ConvertAudioToShortArray(audio, SampleRate);

        }
        catch (Exception e) {
            MelonLogger.Error(e);
            return null;
        }
    }

    /// <summary>
    /// Fetches the list of available voices from the API, and caches it to disk on success.
    /// </summary>
    private static List<string> FetchVoices() {
        try {
            // Run off the Unity main thread so the blocking wait can't deadlock on its synchronization context
            string json = Task.Run(async () => {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                using var response = await Client.GetAsync($"{BaseURL}/voices", cts.Token);
                response.EnsureSuccessStatusCode();
                return await response.Content.ReadAsStringAsync();
            }).GetAwaiter().GetResult();

            var voices = JsonConvert.DeserializeObject<VoicesResponse>(json)?.Voices;
            if (voices == null || voices.Count == 0) {
                MelonLogger.Error("Error: Expected a non-empty 'voices' field in JSON response.");
                return null;
            }

            try {
                File.WriteAllText(VoicesCachePath, json);
            }
            catch (Exception e) {
                MelonLogger.Warning($"Failed to cache the voice list: {e.Message}");
            }

            return voices;
        }
        catch (Exception e) {
            MelonLogger.Error($"Error: Failed to fetch the voice list: {e.Message}");
            return null;
        }
    }

    private static List<string> LoadCachedVoices() {
        try {
            if (!File.Exists(VoicesCachePath)) return null;
            var voices = JsonConvert.DeserializeObject<VoicesResponse>(File.ReadAllText(VoicesCachePath))?.Voices;
            if (voices is { Count: > 0 }) {
                MelonLogger.Warning("Using the cached voice list, it may be out of date.");
                return voices;
            }
        }
        catch (Exception e) {
            MelonLogger.Error($"Error: Failed to read the cached voice list: {e.Message}");
        }
        return null;
    }

    /// <summary>
    /// Get the synthesized audio file (wav or mp3, depending on the voice) from the api
    /// </summary>
    private static byte[] GetAudioFromAPI(string voice, string text) {

        string url = $"{BaseURL}/synthesize?voice={Uri.EscapeDataString(voice)}&text={Uri.EscapeDataString(text)}";

        using var response = Client.GetAsync(url).GetAwaiter().GetResult();
        byte[] body = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();

        if (!response.IsSuccessStatusCode) {
            string error = System.Text.Encoding.UTF8.GetString(body).Trim();
            if (error.Length > 200) error = error.Substring(0, 200);
            MelonLogger.Error($"Error: {(int)response.StatusCode} {response.ReasonPhrase} for voice '{voice}': {error}");
            return null;
        }

        return body;
    }

    /// <summary>
    /// Decodes a wav or mp3 file into a mono 16 bit short array, resampled to a target sample rate.
    /// </summary>
    /// <param name="audio">The raw bytes of the wav or mp3 file.</param>
    /// <param name="targetSampleRate">The target sample rate for resampling.</param>
    /// <returns>A short array containing the mono resampled audio data.</returns>
    private static short[] ConvertAudioToShortArray(byte[] audio, int targetSampleRate) {

        using var ms = new MemoryStream(audio);

        // The voices come from many different engines, most return wav but some return mp3
        bool isWav = audio.Length >= 12 && audio[0] == 'R' && audio[1] == 'I' && audio[2] == 'F' && audio[3] == 'F';
        using WaveStream reader = isWav ? new WaveFileReader(ms) : new Mp3FileReader(ms);

        // Compressed wav encodings (mu-law, adpcm, etc) need converting to pcm before we can read samples
        bool isPcm = reader.WaveFormat.Encoding is WaveFormatEncoding.Pcm or WaveFormatEncoding.IeeeFloat or WaveFormatEncoding.Extensible;
        using WaveStream pcmStream = isPcm ? null : WaveFormatConversionStream.CreatePcmStream(reader);

        ISampleProvider samples = (pcmStream ?? reader).ToSampleProvider();
        if (samples.WaveFormat.Channels == 2) {
            samples = samples.ToMono();
        }
        if (samples.WaveFormat.SampleRate != targetSampleRate) {
            samples = new WdlResamplingSampleProvider(samples, targetSampleRate);
        }

        var result = new List<short>();
        float[] buffer = new float[targetSampleRate];
        int samplesRead;
        while ((samplesRead = samples.Read(buffer, 0, buffer.Length)) > 0) {
            for (int i = 0; i < samplesRead; i++) {
                result.Add((short)(Math.Clamp(buffer[i], -1f, 1f) * short.MaxValue));
            }
        }

        return result.ToArray();
    }

    [Serializable]
    private class VoicesResponse {
        [JsonProperty("voices")] public List<string> Voices { get; set; }
    }
}
