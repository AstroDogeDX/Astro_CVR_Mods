using System.Text;
using ABI_RC.Systems.Communications.TTS;
using MelonLoader;
using NAudio.Wave;
using Newtonsoft.Json;
using UnityEngine.Networking;

namespace Astro.TikTalk;

public class TikTalkModule : Comms_TTSModule {

    private const string URL = "https://tiktok-tts.weilnet.workers.dev/api/generation";
    private const int MaxCharacters = 300;

    private static readonly Dictionary<string, string> TikTokVoices = new() {
            // Default TikTok voice
            { "TikTok Lady", "en_us_001" },
            
            // DISNEY VOICES
            { "Ghostface", "en_us_ghostface" },
            { "Chewbacca", "en_us_chewbacca" },
            { "C3PO", "en_us_c3po" },
            { "Stitch", "en_us_stitch" },
            { "Stormtrooper", "en_us_stormtrooper" },
            { "Rocket", "en_us_rocket" },
            { "Madam Leota", "en_female_madam_leota" },
            { "Ghost Host", "en_male_ghosthost" },
            { "Pirate", "en_male_pirate" },

            // ENGLISH VOICES - Special Characters
            { "Jomboy", "en_male_jomboy" },
            { "Cody", "en_male_cody" },
            { "Sam C", "en_female_samc" },
            { "Makeup", "en_female_makeup" },
            { "Rich Girl", "en_female_richgirl" },
            { "Grinch", "en_male_grinch" },
            { "Deadpool", "en_male_deadpool" },
            { "Jarvis", "en_male_jarvis" },
            { "Ashmagic", "en_male_ashmagic" },
            { "Olan Tekkers", "en_male_olantekkers" },
            { "UK Neighbor", "en_male_ukneighbor" },
            { "UK Butler", "en_male_ukbutler" },
            { "Shenna", "en_female_shenna" },
            { "Pansino", "en_female_pansino" },
            { "Trevor", "en_male_trevor" },
            { "Betty", "en_female_betty" },
            { "Cupid", "en_male_cupid" },
            { "Grandma", "en_female_grandma" },

            // OTHER VOICES
            { "Narration", "en_male_narration" },
            { "Funny", "en_male_funny" },
            { "Emotional", "en_female_emotional" },

            // ENGLISH VOICES - Holiday/Seasonal
            { "Christmas Male", "en_male_m2_xhxs_m03_christmas" },
            { "Santa Narration", "en_male_santa_narration" },
            { "Santa Effect", "en_male_santa_effect" },
            { "Wizard", "en_male_wizard" }, 
            
            // ENGLISH VOICES - Australia
            { "[AU] Female", "en_au_001" },
            { "[AU] Male", "en_au_002" },
            
            // ENGLISH VOICES - UK
            { "[UK] Male 1", "en_uk_001" },
            { "[UK] Male 2", "en_uk_003" },
            
            // ENGLISH VOICES - US
            { "[US] Female 1", "en_us_001" },
            { "[US] Female 2", "en_us_002" },
            { "[US] Male 1", "en_us_006" },
            { "[US] Male 2", "en_us_007" },
            { "[US] Male 3", "en_us_009" },
            { "[US] Male 4", "en_us_010" },
            
            // EUROPE VOICES
            { "[FR] Male 1", "fr_001" },
            { "[FR] Male 2", "fr_002" },
            { "[DE] Female", "de_001" },
            { "[DE] Male", "de_002" },
            { "[ES] Male", "es_002" },
            
            // AMERICA VOICES
            { "[MX] Male", "es_mx_002" },
            { "[BR] Female 1", "br_001" },
            { "[BR] Female 2", "br_003" },
            { "[BR] Female 3", "br_004" },
            { "[BR] Male", "br_005" },
            { "[PT] Female 1", "bp_female_ivete" },
            { "[PT] Female 2", "bp_female_ludmilla" },
            { "[PT] Female 3", "pt_female_lhays" },
            { "[PT] Female 4", "pt_female_laizza" },
            { "[PT] Male", "pt_male_bueno" },
            
            // ASIA VOICES
            { "[ID] Female", "id_001" },
            
            // Japanese Voices
            { "[JP] Female 1", "jp_001" },
            { "[JP] Female 2", "jp_003" },
            { "[JP] Female 3", "jp_005" },
            { "[JP] Male", "jp_006" },
            { "[JP] Fujico-chan", "jp_female_fujicochan" },
            { "[JP] Hasegawariona", "jp_female_hasegawariona" },
            { "[JP] Keiichinakano", "jp_male_keiichinakano" },
            { "[JP] Oomaeaika", "jp_female_oomaeaika" },
            { "[JP] Yujinchigusa", "jp_male_yujinchigusa" },
            { "[JP] Shirou", "jp_female_shirou" },
            { "[JP] Tamawakazuki", "jp_male_tamawakazuki" },
            { "[JP] Kaorishoji", "jp_female_kaorishoji" },
            { "[JP] Yagishaki", "jp_female_yagishaki" },
            { "[JP] Hikakin", "jp_male_hikakin" },
            { "[JP] Rei", "jp_female_rei" },
            { "[JP] Shuichiro", "jp_male_shuichiro" },
            { "[JP] Matsudake", "jp_male_matsudake" },
            { "[JP] Machikoriiita", "jp_female_machikoriiita" },
            { "[JP] Matsuo", "jp_male_matsuo" },
            { "[JP] Osada", "jp_male_osada" },
            
            // Korean Voices
            { "[KR] Male 1", "kr_002" },
            { "[KR] Female", "kr_003" },
            { "[KR] Male 2", "kr_004" },
            
            // SINGING VOICES
            { "Singing Alto", "en_female_f08_salut_damour" },
            { "Singing Tenor", "en_male_m03_lobby" },
            { "Singing Warmy Breeze", "en_female_f08_warmy_breeze" },
            { "Singing Sunshine Soon", "en_male_m03_sunshine_soon" },
            { "Singing Glorious", "en_female_ht_f08_glorious" },
            { "Singing It Goes Up", "en_male_sing_funny_it_goes_up" },
            { "Singing Chipmunk", "en_male_m2_xhxs_m03_silly" },
            { "Singing Wonderful World", "en_female_ht_f08_wonderful_world" },
            { "Singing Thanksgiving", "en_male_sing_funny_thanksgiving" },
            { "Singing Santa Jingle", "en_male_sing_deep_jingle" },
            { "Singing New Year Female", "en_female_ht_f08_newyear" },
            { "Singing Halloween Female", "en_female_ht_f08_halloween" }
        };

    public override void Initialize() {
        foreach (var tikTokVoice in TikTokVoices) {
            Voices[tikTokVoice.Key] = tikTokVoice.Key;
        }
    }

    public override short[] Process(string msg) {

        try {

            if (string.IsNullOrEmpty(msg) || msg.Length > MaxCharacters) {
                MelonLogger.Error("Error: The text is either empty or longer than 300 characters.");
                return null;
            }

            string base64Mp3 = GetAudioFromAPIBase64(CurrentVoice, msg);
            if (base64Mp3 == null) {
                MelonLogger.Error("Error: Failed to retrieve audio data from API.");
                return null;
            }

            short[] result = ConvertBase64ToShortArray(base64Mp3);

            return result;

        }
        catch (Exception e) {
            MelonLogger.Error(e);
            throw;
        }
    }

    /// <summary>
    /// Converts a base64 encoded MP4 audio file to a short array, resampled to a target sample rate.
    /// </summary>
    /// <param name="base64">The base64 encoded string of the MP4 audio file.</param>
    /// <param name="targetSampleRate">The target sample rate for resampling (default is 48000 Hz).</param>
    /// <returns>A short array containing the resampled audio data.</returns>
    private static short[] ConvertBase64ToShortArray(string base64, int targetSampleRate = 48000)
    {
        // Convert the base64 string to a byte array
        byte[] audioBytes = Convert.FromBase64String(base64);

        // Initialize a memory stream with the audio byte array
        using var ms = new MemoryStream(audioBytes);

        // Create an MP3 file reader to read the audio data from the memory stream
        using var reader = new Mp3FileReader(ms);

        // Define the target wave format with the desired sample rate and number of channels
        var outFormat = new WaveFormat(targetSampleRate, reader.WaveFormat.Channels);

        // Create a resampler to convert the audio to the target format
        using var resampler = new MediaFoundationResampler(reader, outFormat);

        // Create a memory stream to hold the resampled audio data
        using var convertedStream = new MemoryStream();

        // Write the resampled audio data to the memory stream in WAV format
        WaveFileWriter.WriteWavFileToStream(convertedStream, resampler);

        // Reset the position of the converted stream to the beginning
        convertedStream.Position = 0;

        // Create a WAV file reader to read the resampled audio data from the memory stream
        using var waveReader = new WaveFileReader(convertedStream);

        // Calculate the number of samples in the WAV file
        int sampleCount = (int)(waveReader.Length / (waveReader.WaveFormat.BitsPerSample / 8));

        // Initialize a short array to hold the audio samples
        short[] shortBuffer = new short[sampleCount];

        // Buffer to hold bytes read from the WAV file
        byte[] buffer = new byte[waveReader.WaveFormat.BlockAlign];
        int bytesRead = 0;
        int index = 0;

        // Read the WAV file data and convert it to the short array
        while ((bytesRead = waveReader.Read(buffer, 0, buffer.Length)) > 0)
        {
            for (int i = 0; i < bytesRead; i += 2)
            {
                // Convert the byte pair to a short and store it in the short array
                shortBuffer[index++] = BitConverter.ToInt16(buffer, i);
            }
        }

        // Return the short array containing the resampled audio data
        return shortBuffer;
    }


    /// <summary>
    /// Get the mp3 from the api in base64 format
    /// </summary>
    private static string GetAudioFromAPIBase64(string voice, string text) {

        // Prepare the json payload as raw bytes
        var payload = new TikTokTTSRequest { Text = text, Voice = TikTokVoices[voice] };
        string jsonData = JsonConvert.SerializeObject(payload);
        byte[] bodyRaw = Encoding.UTF8.GetBytes(jsonData);

        // Send the request
        using var www = new UnityWebRequest(URL, "POST");
        www.uploadHandler = new UploadHandlerRaw(bodyRaw);
        www.downloadHandler = new DownloadHandlerBuffer();
        www.SetRequestHeader("Content-Type", "application/json");
        var operation = www.SendWebRequest();

        // Wait for the request to complete
        while (!operation.isDone) { }

        if (www.result == UnityWebRequest.Result.Success) {

            try
            {
                var response = JsonConvert.DeserializeObject<TikTokTTSResponse>(www.downloadHandler.text);
                if (response != null && !string.IsNullOrEmpty(response.Data))
                {
                    return response.Data;
                }
                else
                {
                    MelonLogger.Error("Error: Expected 'data' field in JSON response.");
                    return null;
                }
            }
            catch (JsonException ex)
            {
                MelonLogger.Error($"JSON deserialization error: {ex.Message}");
                return null;
            }

        }
        else {
            MelonLogger.Error($"Error: {www.responseCode} {www.error}");
            return null;
        }
    }

    [Serializable]
    private class TikTokTTSResponse {
        [JsonProperty("data")] public string Data { get; set; }
    }

    [Serializable]
    private class TikTokTTSRequest {
        [JsonProperty("text")] public string Text { get; set; }
        [JsonProperty("voice")] public string Voice { get; set; }
    }
}