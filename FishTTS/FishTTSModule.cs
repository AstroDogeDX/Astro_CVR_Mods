using System.Diagnostics;
using System.Runtime.ExceptionServices;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.Savior;
using ABI_RC.Systems.Communications.TTS;
using MelonLoader;
using MelonLoader.Utils;

namespace Astro.FishTTS;

public class FishTTSModule : Comms_TTSModule {

    /// <summary>The voice that is always there, so the module survives a missing key or voice list. Sends no voice to the API.</summary>
    internal const string DefaultVoiceId = "default";
    private const string DefaultVoiceName = "Fish Default (no voice)";

    private static readonly TimeSpan SynthesisTimeout = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan RefreshTimeout = TimeSpan.FromSeconds(30);

    // The game wants audio back for every message, and counts an empty clip as a failure. This is a single faint sample, which is too short to hear
    private static readonly short[] LiveEndClip = { 1 };

    // How much text Fish Audio works on at a time when streaming, 200 is what its own libraries use. Smaller gets the first audio out sooner
    private const int LiveChunkLength = 200;

    private bool warnedAboutLiveMode;

    internal static FishTTSModule Instance { get; private set; }

    /// <summary>Raised on the main thread whenever the list of voices changes.</summary>
    internal event Action VoicesChanged;

    // Only touched from the main thread, the background work hands its results over through MainThread
    private readonly VoiceLibrary library = new(
        Path.Combine(MelonEnvironment.UserDataDirectory, "FishTTS_Voices.json"),
        Path.Combine(MelonEnvironment.UserDataDirectory, "FishTTS_SavedVoices.json"),
        warning => MelonLogger.Warning(warning));

    private readonly object refreshLock = new();
    private bool refreshRunning;
    private bool refreshAgain;
    private bool refreshAgainNotify;

    public FishTTSModule() {
        Instance = this;
    }

    public override void Initialize() {
        // The TTS handler calls this synchronously while the game starts, and discards the module if it has no voices
        // afterwards, so we never wait on the network here. The default voice is always there, the voices from the last
        // run fill in the rest, and a fresh list is swapped in as soon as it arrives.
        library.Load();
        RebuildVoices(false);
        MelonLogger.Msg($"Loaded {library.Own.Count} account voices and {library.Saved.Count} saved voices from disk.");

        if (string.IsNullOrWhiteSpace(FishTTSSettings.ApiKey.Value)) {
            MelonLogger.Warning("No Fish Audio API key set yet, add it in the FishTTS mod settings.");
            return;
        }
        StartRefresh(false);
    }

    public override short[] Process(string msg) {

        try {

            string apiKey = FishTTSSettings.ApiKey.Value?.Trim();
            if (string.IsNullOrEmpty(apiKey)) {
                Fail("No API key set, add it in the mod settings.");
                return null;
            }

            int maxCharacters = FishTTSSettings.MaxCharacters.Value;
            if (string.IsNullOrWhiteSpace(msg) || msg.Length > maxCharacters) {
                Fail($"The text is either empty or longer than {maxCharacters} characters.");
                return null;
            }

            var request = new SynthesisRequest {
                Text = msg,
                ReferenceId = CurrentVoice == DefaultVoiceId ? null : CurrentVoice,
                Latency = FishTTSSettings.LatencyValue,
                Speed = FishTTSSettings.Speed.Value,
                VolumeDb = FishTTSSettings.Volume.Value,
                Temperature = FishTTSSettings.Temperature.Value,
            };
            string model = FishTTSSettings.ModelHeader;

            if (FishTTSSettings.StreamThroughMicrophone.Value) {
                if (LiveVoice.Available) return ProcessLive(msg, apiKey, model, request);
                WarnOnce(ref warnedAboutLiveMode, "Streaming through the microphone is turned on but not available (see the warning at startup), so the game's TTS is used instead.");
            }

            var stopwatch = Stopwatch.StartNew();
            SynthesisResult result = RunBlocking(ct => FishClient.SynthesizeAsync(apiKey, model, request, ct), SynthesisTimeout);
            if (result.Pcm.Length < 2) {
                Fail("Fish Audio returned no audio.");
                return null;
            }

            short[] audio = PcmConverter.ToShortArray(result.Pcm, FishClient.PcmSampleRate, SampleRate);

            // The model is in there because a name the API doesn't know isn't refused, it quietly serves S2.1 Pro instead
            MelonLogger.Msg($"Generated {msg.Length} characters with {model} ({request.Latency} latency) in {stopwatch.ElapsedMilliseconds}ms: " +
                            $"connected after {result.ConnectMs}ms, first audio after {result.FirstAudioMs}ms.");
            return audio;

        }
        catch (Exception e) {
            if (e is not (FishApiException or OperationCanceledException)) MelonLogger.Error(e);
            // The notification only gets the friendly version, so the details behind it go in the log
            else if (e is FishApiException) MelonLogger.Warning($"Fish Audio said: {e.Message}");
            Fail(Describe(e));
            return null;
        }
    }

    /// <summary>
    /// Speaks the message through the voice chat as it is being generated, instead of handing the game a clip to play when it's done.
    /// The game still goes through its usual steps for a message (so the text turns up in the chat box), and expects audio to come back
    /// from here in the end, so this only returns once the message has been said, and with a clip that is too short to hear.
    /// </summary>
    private short[] ProcessLive(string msg, string apiKey, string model, SynthesisRequest request) {
        request.SampleRate = LiveVoiceSession.InputSampleRate;
        request.ChunkLength = LiveChunkLength;

        LiveVoiceSession session = LiveVoice.Begin(FishTTSSettings.StreamBufferMs.Value, FishTTSSettings.HearYourself.Value);
        var stopwatch = Stopwatch.StartNew();

        try {
            SynthesisResult result = null;
            Exception failure = null;

            try {
                result = RunBlocking(ct => FishClient.StreamAsync(apiKey, model, request, session.Push, ct), SynthesisTimeout, session.Token);
            }
            catch (OperationCanceledException) when (session.Cancelled) {
                // Cut off by the next message, or by stopping the TTS. That's no failure
            }
            catch (Exception e) {
                failure = e;
            }

            // Whatever did come in gets said, even if the rest never came
            session.Finish();

            if (failure == null && !session.Cancelled && result.TotalBytes < 2) {
                Fail("Fish Audio returned no audio.");
                return null;
            }

            // The game goes on to the next thing once this returns, so hold it here until the message has been said: its TTS indicator
            // then stays on, and the microphone stays out of it, like for a clip
            session.WaitUntilDrained(TimeSpan.FromSeconds(session.DurationSeconds + 10));

            if (session.Cancelled) {
                // The game stops all audio once this returns, which should wait until the message that cut this one off is done.
                // It may not have got going yet (this is told about it a moment before the next message's turn), so give it a moment first
                Thread.Sleep(250);
                LiveVoice.WaitUntilIdle(TimeSpan.FromSeconds(60));
                return LiveEndClip;
            }

            if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();

            MelonLogger.Msg($"Streamed {msg.Length} characters with {model} ({request.Latency} latency): connected after {result.ConnectMs}ms, " +
                            $"first audio after {result.FirstAudioMs}ms, {session.DurationSeconds:0.0}s of speech generated in {stopwatch.ElapsedMilliseconds}ms.");
            return LiveEndClip;
        }
        finally {
            LiveVoice.End(session);
        }
    }

    #region Voices

    /// <summary>
    /// Fetches the account's voices again in the background, and swaps them in once they're all there. If a refresh is
    /// already running, another one follows it so the latest settings always win.
    /// </summary>
    /// <param name="notify">Whether to tell the user how it went with an in-game notification.</param>
    internal void StartRefresh(bool notify) {
        lock (refreshLock) {
            if (refreshRunning) {
                refreshAgain = true;
                refreshAgainNotify |= notify;
                return;
            }
            refreshRunning = true;
        }

        Task.Run(async () => {
            while (true) {
                await RefreshVoicesAsync(notify);

                lock (refreshLock) {
                    if (!refreshAgain) {
                        refreshRunning = false;
                        return;
                    }
                    refreshAgain = false;
                    notify = refreshAgainNotify;
                    refreshAgainNotify = false;
                }
            }
        });
    }

    private async Task RefreshVoicesAsync(bool notify) {
        try {

            string apiKey = FishTTSSettings.ApiKey.Value?.Trim();
            if (string.IsNullOrEmpty(apiKey)) {
                if (notify) Notify("Enter your Fish Audio API key in the mod settings first.");
                return;
            }

            using var cts = new CancellationTokenSource(RefreshTimeout);
            List<VoiceInfo> voices = await FishClient.ListOwnVoicesAsync(apiKey, cts.Token);

            MainThread.Enqueue(() => {
                library.SetOwn(voices);
                RebuildVoices();

                string summary = $"Loaded {voices.Count} of your voices, and {library.Saved.Count} saved ones.";
                MelonLogger.Msg(summary);
                if (notify) Notify(summary);
            });

        }
        catch (Exception e) {
            if (e is not (FishApiException or OperationCanceledException)) MelonLogger.Error(e);
            MelonLogger.Error($"Failed to refresh the voice list: {Describe(e)}");
            if (notify) Notify($"Could not refresh the voices: {Describe(e)}");
        }
    }

    /// <summary>
    /// Looks up the voices behind the ids (or fish.audio links) in the text, and saves them to the user's list.
    /// Any public voice can be used with just its id, the API hands back the name.
    /// </summary>
    internal void StartAddVoices(string text) {
        string[] ids = VoiceLibrary.ParseIds(text);
        if (ids.Length == 0) {
            Notify("Couldn't find a voice id in that, paste the voice's id or its fish.audio link.");
            return;
        }

        string apiKey = FishTTSSettings.ApiKey.Value?.Trim();
        if (string.IsNullOrEmpty(apiKey)) {
            Notify("Enter your Fish Audio API key in the mod settings first.");
            return;
        }

        Task.Run(async () => {
            try {
                using var cts = new CancellationTokenSource(RefreshTimeout);
                var found = new List<VoiceInfo>();
                string problem = null;

                foreach (string id in ids) {
                    try {
                        found.Add(await FishClient.GetVoiceAsync(apiKey, id, cts.Token));
                    }
                    catch (FishApiException e) when (e.StatusCode != 401) {
                        problem = Describe(e);
                        MelonLogger.Warning($"Could not add the voice {id}: {problem}");
                    }
                }

                MainThread.Enqueue(() => AddSavedVoices(found, ids.Length - found.Count, problem));
            }
            catch (Exception e) {
                if (e is not (FishApiException or OperationCanceledException)) MelonLogger.Error(e);
                MelonLogger.Error($"Failed to add the voice: {Describe(e)}");
                Notify($"Could not add the voice: {Describe(e)}");
            }
        });
    }

    /// <summary>Saves the voices that were found, and tells the user what came of it. Must run on the main thread.</summary>
    private void AddSavedVoices(List<VoiceInfo> found, int failed, string problem) {
        var (added, skipped) = library.AddSaved(found);
        if (added.Count > 0) RebuildVoices();

        var parts = new List<string>();
        if (added.Count > 0) parts.Add($"Added {string.Join(", ", added.Select(v => $"'{v.Title}'"))}");
        if (skipped > 0) parts.Add($"{skipped} already in your list");
        if (failed > 0) parts.Add($"couldn't add {failed}: {problem}");

        string summary = string.Join("; ", parts) + ".";
        MelonLogger.Msg(summary);
        Notify(summary);
    }

    /// <summary>
    /// Takes the voice that is selected in the game's TTS voice list off the user's saved list, if it is one of the
    /// saved ones. The voices of the account itself are managed on the Fish Audio website.
    /// </summary>
    internal void RemoveSelectedVoice() {
        MainThread.Enqueue(() => {
            // Our last selected voice sticks around while another TTS module is active, so make sure that isn't what's on screen
            if (!TTSHandlerAccess.IsActive(this)) {
                Notify("Select Fish Audio as your TTS module first.");
                return;
            }

            string id = CurrentVoice;
            if (id != null && library.Saved.Any(v => v.Id == id)) {
                RemoveSaved(id);
            }
            else if (id != null && library.IsOwn(id)) {
                Notify("That voice belongs to your Fish Audio account, delete it on the website instead.");
            }
            else {
                Notify("Select one of your saved voices in the TTS voice list first.");
            }
        });
    }

    /// <summary>Takes the saved voice with this id off the user's list.</summary>
    internal void RemoveSavedVoice(string id) {
        if (id == null) return;
        MainThread.Enqueue(() => RemoveSaved(id));
    }

    /// <summary>Must run on the main thread.</summary>
    private void RemoveSaved(string id) {
        if (!library.RemoveSaved(id, out VoiceInfo removed)) {
            Notify("That voice is no longer in your list.");
            return;
        }

        RebuildVoices();
        MelonLogger.Msg($"Removed the saved voice '{removed.Title}' ({removed.Id}).");
        Notify($"Removed '{removed.Title}'.");
    }

    /// <summary>The id of the voice in use, or null while another TTS module is the one selected.</summary>
    internal string SelectedVoiceId => TTSHandlerAccess.IsActive(this) ? CurrentVoice : null;

    /// <summary>The title of a voice we offer, for showing it to the user.</summary>
    internal string VoiceTitle(string id) => id != null && Voices.TryGetValue(id, out string title) ? title : null;

    /// <summary>
    /// The voices to offer in the menu: the default and the ones of the account, and the ones the user saved. Both alphabetical.
    /// </summary>
    internal (List<VoiceInfo> Account, List<VoiceInfo> Saved) GetVoiceLists() {
        var account = new List<VoiceInfo> { new() { Id = DefaultVoiceId, Title = DefaultVoiceName } };
        account.AddRange(library.Own.OrderBy(v => v.Title, StringComparer.OrdinalIgnoreCase));

        // A saved voice the account owns shows up with the account's, so don't list it twice
        var saved = library.Saved
            .Where(v => !library.IsOwn(v.Id))
            .OrderBy(v => v.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (account, saved);
    }

    /// <summary>
    /// Makes this the TTS voice, and Fish Audio the TTS module if it isn't already. This goes through the game's own settings,
    /// so the choice is remembered and the game's voice dropdown follows along. Must run on the main thread.
    /// </summary>
    internal void SelectVoice(string id) {
        CVRSettings settings = MetaPort.Instance.settings;
        if (settings.GetSettingsString("AudioTTSModule") != FishTTS.ModuleId) {
            settings.SetSettingsString("AudioTTSModule", FishTTS.ModuleId);
        }
        settings.SetSettingsString("AudioTTSVoice", id);
    }

    /// <summary>
    /// Puts the library's voices into the module's voice list, and has the game rebuild its voice dropdown.
    /// Must run on the main thread.
    /// </summary>
    private void RebuildVoices(bool notifyGame = true) {
        Voices.Clear();
        Voices[DefaultVoiceId] = DefaultVoiceName;
        foreach (VoiceInfo voice in library.All()) {
            Voices[voice.Id] = voice.Title;
        }

        if (notifyGame) TTSHandlerAccess.NotifyVoicesChanged(this);
        RaiseVoicesChanged();
    }

    private void RaiseVoicesChanged() {
        try {
            VoicesChanged?.Invoke();
        }
        catch (Exception e) {
            // A hiccup in the menu must never get in the way of the voice list itself
            MelonLogger.Warning($"Could not update the quick menu with the new voices: {e.Message}");
        }
    }

    #endregion

    #region Helpers

    /// <summary>
    /// Blocks until the async operation is done. We're on a worker thread so that is fine, but the operation is run
    /// on the thread pool anyway so the wait can't deadlock on any synchronization context.
    /// </summary>
    private static T RunBlocking<T>(Func<CancellationToken, Task<T>> operation, TimeSpan timeout, CancellationToken cancelWith = default) {
        using var timeoutSource = new CancellationTokenSource(timeout);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(timeoutSource.Token, cancelWith);
        try {
            return Task.Run(() => operation(cts.Token), cts.Token).GetAwaiter().GetResult();
        }
        finally {
            // Also covers this job being aborted while we wait, so the request doesn't carry on in the background
            cts.Cancel();
        }
    }

    private static void WarnOnce(ref bool warned, string message) {
        if (warned) return;
        warned = true;
        MelonLogger.Warning(message);
    }

    private static string Describe(Exception e) {
        return e switch {
            FishApiException { StatusCode: 401 } => "your API key was rejected.",
            FishApiException { StatusCode: 402 } => "the account doesn't have the credit for this model.",
            FishApiException { StatusCode: 404 } => "that voice doesn't exist, or isn't shared.",
            FishApiException { StatusCode: 429 } => "too many requests, try again in a moment.",
            FishApiException { StatusCode: 503 } => "Fish Audio is under high load, try again in a moment.",
            OperationCanceledException => "the request timed out.",
            _ => e.Message,
        };
    }

    /// <summary>Logs the problem, and lets the user know in-game as TTS otherwise fails silently.</summary>
    private static void Fail(string message) {
        MelonLogger.Error($"Error: {message}");
        Notify(message);
    }

    /// <summary>Shows a notification in the game's UI. Safe to call from any thread.</summary>
    private static void Notify(string message) {
        MainThread.Enqueue(() => ViewManager.Instance?.TriggerPushNotification($"FishTTS: {message}", 4f));
    }

    #endregion
}
