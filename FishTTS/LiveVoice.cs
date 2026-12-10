using System.Reflection;
using ABI_RC.Core;
using ABI_RC.Systems.Communications.Audio.TTS;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace Astro.FishTTS;

/// <summary>
/// Streams a message into the game's voice chat as it is being generated, as if it were being said into the microphone.
///
/// The game's voice chat has a loop that, every 20 ms, asks <c>Comms_AudioCapture.ReadPacket</c> for the next bit of audio: that is
/// the TTS clip while one is playing, and the microphone the rest of the time. While a <see cref="LiveVoiceSession"/> is active, we
/// answer that call ourselves. Like TTS, it goes out whether or not the microphone is muted, and the real microphone is left out.
/// </summary>
internal static class LiveVoice {

    private static readonly object Gate = new();
    private static volatile LiveVoiceSession current;
    private static bool warnedAboutFailure;

    /// <summary>Whether the game's voice chat could be hooked into. If it couldn't, there is no live mode.</summary>
    public static bool Available { get; private set; }

    /// <summary>The message being spoken right now, or null.</summary>
    public static LiveVoiceSession Current => current;

    public static void Install(HarmonyLib.Harmony harmony) {
        try {
            Type capture = AccessTools.TypeByName("ABI_RC.Systems.Communications.Audio.Comms_AudioCapture");
            MethodInfo readPacket = capture == null ? null : AccessTools.Method(capture, "ReadPacket", new[] { typeof(short[]) });
            if (readPacket == null || readPacket.ReturnType != typeof((bool, bool))) {
                MelonLogger.Warning("Could not find the game's voice chat input, so streaming through the microphone isn't available. The game has probably changed.");
                return;
            }

            harmony.Patch(readPacket, prefix: new HarmonyMethod(typeof(LiveVoice), nameof(ReadPacketPrefix)));
            Available = true;
        }
        catch (Exception e) {
            MelonLogger.Warning($"Could not hook into the game's voice chat, so streaming through the microphone isn't available: {e.Message}");
            return;
        }

        // Without this a message that is already being spoken only stops when the next one starts making sound, rather than at once
        try {
            MethodInfo processMessage = AccessTools.Method(typeof(Comms_TTSHandler), "ProcessMessage", new[] { typeof(string) });
            if (processMessage != null) harmony.Patch(processMessage, prefix: new HarmonyMethod(typeof(LiveVoice), nameof(ProcessMessagePrefix)));
        }
        catch (Exception e) {
            MelonLogger.Warning($"Could not hook into the game's TTS messages, a message in progress will not be cut off by the next one right away: {e.Message}");
        }
    }

    /// <summary>
    /// Starts a new message. Whatever was being spoken before is cut off.
    /// </summary>
    public static LiveVoiceSession Begin(int prebufferMs, bool hearYourself) {
        var session = new LiveVoiceSession(prebufferMs);

        LiveVoiceSession previous;
        lock (Gate) {
            previous = current;
            current = session;
        }
        previous?.Cancel();

        if (hearYourself) LiveMonitor.Start(session);
        return session;
    }

    /// <summary>The message is over, one way or another.</summary>
    public static void End(LiveVoiceSession session) {
        lock (Gate) {
            if (current == session) current = null;
        }
    }

    /// <summary>Cuts off whatever is being spoken, if anything.</summary>
    public static void CancelCurrent() {
        LiveVoiceSession session;
        lock (Gate) {
            session = current;
            current = null;
        }
        session?.Cancel();
    }

    /// <summary>
    /// Waits until nothing is being spoken. A message that got cut off wants to know about this: when it gets back to the game
    /// the game stops all audio, which isn't what the message that cut it off is waiting for.
    /// </summary>
    public static void WaitUntilIdle(TimeSpan timeout) {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (current != null && DateTime.UtcNow < deadline) Thread.Sleep(20);
    }

    // Harmony prefix for Comms_AudioCapture.ReadPacket(short[] data), which returns (isTTS, gotAudio). It runs on the voice chat's own thread, about 50 times a second.
    internal static bool ReadPacketPrefix(short[] data, ref (bool, bool) __result) {
        LiveVoiceSession session = current;
        if (session == null || data == null) return true;

        try {
            // True as the first part says it's a TTS frame, which is sent at full volume and without regard for the mute
            bool gotAudio = session.Read(session.Transmit, data, 0, data.Length, requireFull: true) > 0;
            __result = (true, gotAudio);
            return false;
        }
        catch (Exception e) {
            if (!warnedAboutFailure) {
                warnedAboutFailure = true;
                MelonLogger.Error($"Feeding the live voice into the voice chat failed, falling back to the game's own input: {e}");
            }
            return true;
        }
    }

    // Harmony prefix for Comms_TTSHandler.ProcessMessage, which is called for every new message, and with nothing to stop the current one
    internal static void ProcessMessagePrefix() {
        CancelCurrent();
    }
}

/// <summary>
/// Plays a <see cref="LiveVoiceSession"/> on this machine as it comes in, through the game's own TTS speaker so that the TTS volume applies.
/// Everything here is for the main thread, except for the audio callback.
/// </summary>
internal static class LiveMonitor {

    // How long the speaker is left on after the last of the audio was handed over, as the game plays what it was given with a little delay
    private const float TailSeconds = 0.8f;

    private static LiveVoiceSession session;
    private static AudioSource source;
    private static AudioClip clip;
    private static float stopAt;

    public static void Start(LiveVoiceSession toPlay) {
        MainThread.Enqueue(() => StartNow(toPlay));
    }

    /// <summary>Call this every frame.</summary>
    public static void Tick() {
        if (session == null) return;

        if (session.Cancelled || source == null || source.clip != clip) {
            // Cut off, or something else took the speaker over (the game stops its speaker for every new message)
            StopNow();
            return;
        }

        if (session.IsDrained(session.Monitor)) {
            if (stopAt <= 0f) stopAt = Time.unscaledTime + TailSeconds;
            else if (Time.unscaledTime >= stopAt) StopNow();
        }
    }

    private static void StartNow(LiveVoiceSession toPlay) {
        try {
            StopNow();
            if (toPlay.Cancelled) return;

            AudioSource speaker = TTSHandlerAccess.GetAudioSource();
            if (speaker == null) {
                MelonLogger.Warning("Could not find the game's TTS speaker, so you won't hear yourself while streaming.");
                return;
            }

            session = toPlay;
            source = speaker;
            stopAt = 0f;

            // The game's own speaker, set up like it does for its TTS clips. Its volume setting for TTS is on the mixer group
            speaker.outputAudioMixerGroup = RootLogic.Instance != null ? RootLogic.Instance.ttsSfx : null;
            speaker.enabled = true;
            speaker.loop = false;
            speaker.volume = 1f;
            speaker.mute = false;
            speaker.pitch = 1f;

            // As long as the longest message could be, it's stopped long before that. Audio is asked for as it plays
            clip = AudioClip.Create("FishTTSLive", LiveVoiceSession.SampleRate * 180, 1, LiveVoiceSession.SampleRate, true, ReadAudio);
            speaker.clip = clip;
            speaker.time = 0f;
            speaker.Play();
        }
        catch (Exception e) {
            MelonLogger.Warning($"Could not play the live voice on this machine: {e.Message}");
            StopNow();
        }
    }

    private static void StopNow() {
        // Only ours to stop, the speaker may have gone back to playing a TTS clip
        if (source != null && clip != null && source.clip == clip) {
            source.Stop();
            source.clip = null;
            source.enabled = false;
        }
        if (clip != null) UnityEngine.Object.Destroy(clip);

        clip = null;
        source = null;
        session = null;
        stopAt = 0f;
    }

    // Runs on the audio thread
    private static void ReadAudio(float[] data) {
        LiveVoiceSession playing = session;
        if (playing == null) {
            Array.Clear(data, 0, data.Length);
            return;
        }
        playing.ReadFloats(playing.Monitor, data);
    }
}
