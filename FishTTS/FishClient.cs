using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace Astro.FishTTS;

/// <summary>
/// A failure reported by (or while talking to) the Fish Audio API, with the HTTP status when we know it.
/// </summary>
internal class FishApiException : Exception {
    public int StatusCode { get; }

    public FishApiException(string message, int statusCode = 0, Exception inner = null) : base(message, inner) {
        StatusCode = statusCode;
    }
}

internal class VoiceInfo {
    [JsonProperty("id")] public string Id { get; set; }
    [JsonProperty("title")] public string Title { get; set; }
}

internal class SynthesisRequest {
    public string Text;
    /// <summary>The voice model id, or null to let the model pick its default voice.</summary>
    public string ReferenceId;
    /// <summary>One of "low", "normal" or "balanced".</summary>
    public string Latency = "balanced";
    public float Speed = 1f;
    public float VolumeDb;
    public float Temperature = 0.7f;
    /// <summary>The sample rate of the raw pcm audio to ask for, mono 16 bit pcm supports 8, 16, 24, 32 and 44.1 kHz.</summary>
    public int SampleRate = FishClient.PcmSampleRate;
    /// <summary>How much text the server works on at a time, 100 to 300. Smaller gets the first audio out sooner. Null leaves it to the server.</summary>
    public int? ChunkLength;
}

/// <summary>What came of a synthesis, and how long the server took to get going.</summary>
internal class SynthesisResult {
    /// <summary>The raw mono 16 bit pcm, or null when the audio was streamed to a callback instead of being kept.</summary>
    public readonly byte[] Pcm;
    /// <summary>How many bytes of audio there were in all.</summary>
    public readonly long TotalBytes;
    /// <summary>Milliseconds until the realtime connection was open.</summary>
    public readonly long ConnectMs;
    /// <summary>Milliseconds (counted from the start, so including the connection) until the first audio arrived, or -1 if none did.</summary>
    public readonly long FirstAudioMs;

    public SynthesisResult(byte[] pcm, long totalBytes, long connectMs, long firstAudioMs) {
        Pcm = pcm;
        TotalBytes = totalBytes;
        ConnectMs = connectMs;
        FirstAudioMs = firstAudioMs;
    }
}

/// <summary>
/// Talks to the Fish Audio API: voice lookups over REST, and speech synthesis over the realtime WebSocket.
/// Deliberately has no dependency on the game, so it can be exercised outside of it.
/// </summary>
internal static class FishClient {

    // Not constants so they can be pointed at a local server when testing
    internal static string RestUrl = "https://api.fish.audio";
    internal static string LiveUrl = "wss://api.fish.audio/v1/tts/live";

    /// <summary>The sample rate of the raw audio we ask for. Mono 16 bit pcm supports 8, 16, 24, 32 and 44.1 kHz.</summary>
    public const int PcmSampleRate = 44100;

    private const int VoicePageSize = 100;
    private const int MaxVoicePages = 5;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    #region Voices

    /// <summary>
    /// Lists the usable text to speech voices owned by the account the API key belongs to.
    /// </summary>
    public static async Task<List<VoiceInfo>> ListOwnVoicesAsync(string apiKey, CancellationToken ct) {
        var voices = new List<VoiceInfo>();

        for (int page = 1; page <= MaxVoicePages; page++) {
            string json = await GetAsync(apiKey, $"/model?self=true&page_size={VoicePageSize}&page_number={page}&sort_by=created_at", ct).ConfigureAwait(false);
            var response = JsonConvert.DeserializeObject<ModelListResponse>(json);
            if (response?.Items == null) throw new FishApiException("The voice list response had no 'items' field.");

            // Voices that are still training (or failed to) can't be used for synthesis
            voices.AddRange(response.Items
                .Where(m => m.Type == "tts" && m.State == "trained")
                .Select(m => new VoiceInfo { Id = m.Id, Title = string.IsNullOrWhiteSpace(m.Title) ? m.Id : m.Title.Trim() }));

            if (response.Items.Count < VoicePageSize || response.HasMore == false) break;
        }

        return voices;
    }

    /// <summary>
    /// Looks up a single voice by id, this works for any public voice from the Fish Audio voice library.
    /// </summary>
    public static async Task<VoiceInfo> GetVoiceAsync(string apiKey, string voiceId, CancellationToken ct) {
        string json = await GetAsync(apiKey, $"/model/{Uri.EscapeDataString(voiceId)}", ct).ConfigureAwait(false);
        var model = JsonConvert.DeserializeObject<ModelEntity>(json);
        if (model?.Id == null) throw new FishApiException("The voice response had no '_id' field.");

        // The id could just as well belong to a singing voice conversion model, or one that is still training
        if (model.Type != null && model.Type != "tts") throw new FishApiException("That isn't a text-to-speech voice.");
        if (model.State != null && model.State != "trained") throw new FishApiException("That voice isn't ready to use yet.");

        return new VoiceInfo { Id = model.Id, Title = string.IsNullOrWhiteSpace(model.Title) ? model.Id : model.Title.Trim() };
    }

    private static async Task<string> GetAsync(string apiKey, string path, CancellationToken ct) {
        using var request = new HttpRequestMessage(HttpMethod.Get, RestUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        try {
            using var response = await Http.SendAsync(request, ct).ConfigureAwait(false);
            string body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw FromHttpError((int)response.StatusCode, body);
            return body;
        }
        catch (HttpRequestException e) {
            throw new FishApiException($"Could not reach Fish Audio: {e.Message}", 0, e);
        }
    }

    private static FishApiException FromHttpError(int status, string body) {
        return new FishApiException(ExtractServerMessage(body), status);
    }

    /// <summary>Errors come back as { "status": 401, "message": "..." }, anything else is passed on as it is.</summary>
    private static string ExtractServerMessage(string body) {
        string message = null;
        try {
            message = JsonConvert.DeserializeAnonymousType(body, new { message = "" })?.message;
        }
        catch (JsonException) { /* not json, fall through to the raw body */ }

        if (string.IsNullOrWhiteSpace(message)) message = body?.Trim() ?? "";
        return message.Length > 200 ? message.Substring(0, 200) : message;
    }

    #endregion

    #region Synthesis

    /// <summary>
    /// Synthesizes the text over the realtime WebSocket, and returns the whole raw audio (mono 16 bit pcm at <see cref="PcmSampleRate"/>).
    /// The protocol is MessagePack frames: a "start" event with the request settings, "text" events with the text,
    /// and a "stop" event once there's nothing more to say. The server answers with "audio" events, and a final "finish" event.
    /// </summary>
    public static async Task<SynthesisResult> SynthesizeAsync(string apiKey, string model, SynthesisRequest request, CancellationToken ct) {
        var audio = new MemoryStream();
        SynthesisResult result = await StreamAsync(apiKey, model, request, chunk => audio.Write(chunk, 0, chunk.Length), ct).ConfigureAwait(false);
        return new SynthesisResult(audio.ToArray(), result.TotalBytes, result.ConnectMs, result.FirstAudioMs);
    }

    /// <summary>
    /// The same as <see cref="SynthesizeAsync"/>, but hands each piece of audio to <paramref name="onAudio"/> the moment it arrives instead of
    /// keeping it, so it can be played while the rest is still being made. The pieces are raw pcm and can end half way through a sample.
    /// </summary>
    public static async Task<SynthesisResult> StreamAsync(string apiKey, string model, SynthesisRequest request, Action<byte[]> onAudio, CancellationToken ct) {

        var stopwatch = Stopwatch.StartNew();

        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Authorization", "Bearer " + apiKey);
        ws.Options.SetRequestHeader("model", model);

        try {
            await ws.ConnectAsync(new Uri(LiveUrl), ct).ConfigureAwait(false);
        }
        catch (WebSocketException e) {
            throw FromHandshakeError(e);
        }
        long connectMs = stopwatch.ElapsedMilliseconds;
        long firstAudioMs = -1;

        await SendAsync(ws, BuildStartEvent(request), ct).ConfigureAwait(false);
        await SendAsync(ws, new Dictionary<string, object> { ["event"] = "text", ["text"] = request.Text }, ct).ConfigureAwait(false);
        await SendAsync(ws, new Dictionary<string, object> { ["event"] = "stop" }, ct).ConfigureAwait(false);

        long totalBytes = 0;
        string lastServerText = null;

        while (true) {
            var (type, payload) = await ReceiveMessageAsync(ws, ct).ConfigureAwait(false);

            if (type == WebSocketMessageType.Close) {
                throw new FishApiException(lastServerText ?? "The connection was closed before the audio finished.");
            }
            if (type == WebSocketMessageType.Text) {
                // Not part of the documented protocol, but hang on to it in case it explains a failure
                lastServerText = System.Text.Encoding.UTF8.GetString(payload);
                continue;
            }

            if (MsgPack.Unpack(payload) is not Dictionary<string, object> message) continue;
            message.TryGetValue("event", out object eventName);

            if (eventName as string == "audio") {
                if (message.TryGetValue("audio", out object chunk) && chunk is byte[] bytes) {
                    if (firstAudioMs < 0) firstAudioMs = stopwatch.ElapsedMilliseconds;
                    totalBytes += bytes.Length;
                    onAudio(bytes);
                }
            }
            else if (eventName as string == "finish") {
                message.TryGetValue("reason", out object reason);
                if (reason as string == "error") throw new FishApiException(lastServerText ?? "Fish Audio reported an error while generating the speech.");
                break;
            }
            // Anything else is a future extension, the docs say to ignore those
        }

        return new SynthesisResult(null, totalBytes, connectMs, firstAudioMs);
    }

    private static Dictionary<string, object> BuildStartEvent(SynthesisRequest request) {
        var settings = new Dictionary<string, object> {
            ["text"] = "",
            ["format"] = "pcm",
            ["sample_rate"] = request.SampleRate,
            ["latency"] = request.Latency,
            ["reference_id"] = request.ReferenceId,
            ["temperature"] = Math.Round(request.Temperature, 3),
            ["prosody"] = new Dictionary<string, object> {
                ["speed"] = Math.Round(request.Speed, 3),
                ["volume"] = Math.Round(request.VolumeDb, 3),
            },
        };
        if (request.ChunkLength.HasValue) settings["chunk_length"] = request.ChunkLength.Value;

        return new Dictionary<string, object> { ["event"] = "start", ["request"] = settings };
    }

    private static Task SendAsync(ClientWebSocket ws, object message, CancellationToken ct) {
        return ws.SendAsync(new ArraySegment<byte>(MsgPack.Pack(message)), WebSocketMessageType.Binary, true, ct);
    }

    /// <summary>
    /// Receives one complete message, stitching it back together if the server split it over several frames.
    /// </summary>
    private static async Task<(WebSocketMessageType Type, byte[] Payload)> ReceiveMessageAsync(ClientWebSocket ws, CancellationToken ct) {
        byte[] buffer = new byte[16 * 1024];
        using var message = new MemoryStream();

        WebSocketReceiveResult result;
        do {
            result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), ct).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close) return (WebSocketMessageType.Close, null);
            message.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        return (result.MessageType, message.ToArray());
    }

    /// <summary>
    /// Works out why the connection was refused. Which runtime we're on decides how that is reported: .NET puts the status in the
    /// message ("The server returned status code '401' when status code '101' was expected."), but Unity's Mono only says
    /// "Unable to connect to the remote server" and keeps the real answer in an inner WebException.
    /// </summary>
    internal static FishApiException FromHandshakeError(WebSocketException e) {
        int status = 0;
        string detail = null;

        for (Exception ex = e; ex != null; ex = ex.InnerException) {
            if (ex is WebException { Response: HttpWebResponse response }) {
                status = (int)response.StatusCode;
                detail ??= ReadErrorBody(response);
            }
            if (status == 0) status = StatusFromMessage(ex.Message);
        }

        // Everything that was said along the way, so even an unexpected failure explains itself in the log
        string chain = string.Join(" -> ", ExceptionMessages(e).Distinct());
        string reason = !string.IsNullOrWhiteSpace(detail) ? detail : chain;
        string prefix = status != 0 ? $"Could not open the realtime connection (HTTP {status})" : "Could not open the realtime connection";
        return new FishApiException($"{prefix}: {reason}", status, e);
    }

    private static int StatusFromMessage(string message) {
        // "...status code '401'...", "HTTP/1.1 402 ...", or "The remote server returned an error: (402) Payment Required."
        var match = Regex.Match(message ?? "", @"(?:status code '?|HTTP/\d\.\d |\()([45]\d\d)\b");
        return match.Success ? int.Parse(match.Groups[1].Value) : 0;
    }

    private static IEnumerable<string> ExceptionMessages(Exception e) {
        for (; e != null; e = e.InnerException) {
            if (!string.IsNullOrWhiteSpace(e.Message)) yield return e.Message.Trim();
        }
    }

    /// <summary>The message Fish Audio put in the body of a rejection, if the response still lets us read it.</summary>
    private static string ReadErrorBody(HttpWebResponse response) {
        try {
            using var reader = new StreamReader(response.GetResponseStream());
            char[] buffer = new char[2000];
            int read = reader.Read(buffer, 0, buffer.Length);
            return read > 0 ? ExtractServerMessage(new string(buffer, 0, read)) : null;
        }
        catch (Exception) {
            return null;
        }
    }

    #endregion

    #region Response models

    private class ModelListResponse {
        [JsonProperty("items")] public List<ModelEntity> Items { get; set; }
        [JsonProperty("has_more")] public bool? HasMore { get; set; }
    }

    private class ModelEntity {
        [JsonProperty("_id")] public string Id { get; set; }
        [JsonProperty("title")] public string Title { get; set; }
        [JsonProperty("type")] public string Type { get; set; }
        [JsonProperty("state")] public string State { get; set; }
    }

    #endregion
}
