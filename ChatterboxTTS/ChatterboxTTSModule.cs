using System.Net.Http;
using System.Text;
using ABI_RC.Systems.Communications.TTS;
using MelonLoader;
using MelonLoader.Utils;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using Newtonsoft.Json;

namespace Astro.ChatterboxTTS;

public class ChatterboxTTSModule : Comms_TTSModule {

    // Local Chatterbox-Turbo server
    private const string BaseURL = "http://127.0.0.1:8004";
    private const int MaxCharacters = 500;

    private static readonly string VoicesCachePath = Path.Combine(MelonEnvironment.UserDataDirectory, "ChatterboxTTS_Voices.json");

    // Generation time scales with the length of the text, so give the synthesize requests some room
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(60) };

    public override void Initialize() {
        // The TTS handler calls this synchronously and discards the module if it has no voices afterwards,
        // so the voice list must be ready before we return. Fall back to the last fetched list if the server is down.
        List<VoiceInfo> voices = FetchVoices() ?? LoadCachedVoices();
        if (voices == null) {
            MelonLogger.Error($"Error: Could not fetch the voice list from {BaseURL} and there is no cached copy. ChatterboxTTS will be unavailable.");
            return;
        }

        // Built-in voices first, then the cloned ones
        foreach (VoiceInfo voice in voices.OrderByDescending(v => v.Builtin).ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)) {
            Voices[voice.Name] = voice.Name;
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
        catch (HttpRequestException e) {
            MelonLogger.Error($"Error: Could not reach the Chatterbox server at {BaseURL}, is it running? {e.Message}");
            return null;
        }
        catch (Exception e) {
            MelonLogger.Error(e);
            return null;
        }
    }

    /// <summary>
    /// Fetches the list of available voices from the server, and caches it to disk on success.
    /// </summary>
    private static List<VoiceInfo> FetchVoices() {
        try {
            // Run off the Unity main thread so the blocking wait can't deadlock on its synchronization context
            string json = Task.Run(async () => {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                using var response = await Client.GetAsync($"{BaseURL}/api/voices", cts.Token);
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

    private static List<VoiceInfo> LoadCachedVoices() {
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
    /// Get the synthesized audio file (wav) from the server
    /// </summary>
    private static byte[] GetAudioFromAPI(string voice, string text) {

        string json = JsonConvert.SerializeObject(new { text, voice, format = "wav" });
        using var request = new StringContent(json, Encoding.UTF8, "application/json");

        using var response = Client.PostAsync($"{BaseURL}/api/tts", request).GetAwaiter().GetResult();
        byte[] body = response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult();

        if (!response.IsSuccessStatusCode) {
            string error = Encoding.UTF8.GetString(body).Trim();
            if (error.Length > 200) error = error.Substring(0, 200);
            MelonLogger.Error($"Error: {(int)response.StatusCode} {response.ReasonPhrase} for voice '{voice}': {error}");
            return null;
        }

        return body;
    }

    /// <summary>
    /// Decodes a wav file into a mono 16 bit short array, resampled to a target sample rate.
    /// </summary>
    /// <param name="audio">The raw bytes of the wav file.</param>
    /// <param name="targetSampleRate">The target sample rate for resampling.</param>
    /// <returns>A short array containing the mono resampled audio data.</returns>
    private static short[] ConvertAudioToShortArray(byte[] audio, int targetSampleRate) {

        using var ms = new MemoryStream(audio);
        using var reader = new WaveFileReader(ms);

        // The server returns 24kHz mono pcm wav, but handle other layouts in case that changes
        ISampleProvider samples = reader.ToSampleProvider();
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
        [JsonProperty("voices")] public List<VoiceInfo> Voices { get; set; }
    }

    [Serializable]
    private class VoiceInfo {
        [JsonProperty("name")] public string Name { get; set; }
        [JsonProperty("builtin")] public bool Builtin { get; set; }
    }
}
