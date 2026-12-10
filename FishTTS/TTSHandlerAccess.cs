using System.Reflection;
using ABI_RC.Systems.Communications.Audio.TTS;
using ABI_RC.Systems.Communications.TTS;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace Astro.FishTTS;

/// <summary>
/// The bits of the game's TTS handler we need to tell it that our voices changed are internal, and the stripped libraries
/// we compile against don't always expose them (or are from an older game version), so go in through reflection.
/// </summary>
internal static class TTSHandlerAccess {

    private static readonly PropertyInfo InstanceProperty = AccessTools.Property(typeof(Comms_TTSHandler), "Instance");
    private static readonly PropertyInfo CurrentModuleProperty = AccessTools.Property(typeof(Comms_TTSHandler), "CurrentModule");
    private static readonly MethodInfo ChangeVoiceMethod = AccessTools.Method(typeof(Comms_TTSHandler), "ChangeVoice", new[] { typeof(string) });
    private static readonly PropertyInfo CurrentVoiceProperty = AccessTools.Property(typeof(Comms_TTSModule), nameof(Comms_TTSModule.CurrentVoice));

    private static readonly FieldInfo AudioSourceField = AccessTools.Field(typeof(Comms_TTSHandler), "_audioSource");

    private static bool warned;

    /// <summary>The speaker the game plays its TTS clips on, or null if it can't be found.</summary>
    public static AudioSource GetAudioSource() {
        try {
            object handler = InstanceProperty?.GetValue(null);
            return handler == null ? null : AudioSourceField?.GetValue(handler) as AudioSource;
        }
        catch (Exception e) {
            WarnOnce($"Could not get the game's TTS speaker: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// Whether the module is the TTS module the user currently has selected. If the handler can't be inspected we
    /// assume it is, as that's the usual case.
    /// </summary>
    public static bool IsActive(Comms_TTSModule module) {
        try {
            object handler = InstanceProperty?.GetValue(null);
            if (handler == null || CurrentModuleProperty == null) return true;
            return ReferenceEquals(CurrentModuleProperty.GetValue(handler), module);
        }
        catch (Exception e) {
            WarnOnce($"Could not check the active TTS module: {e.Message}");
            return true;
        }
    }

    /// <summary>
    /// Makes the game pick up the module's changed voice list: the UI gets sent the new voices, and if the module is the
    /// active one the selected voice falls back to the first one when it's gone.
    /// </summary>
    public static void NotifyVoicesChanged(Comms_TTSModule module) {
        try {
            object handler = InstanceProperty?.GetValue(null);
            if (handler == null || module.CurrentVoice == null) return;

            if (ChangeVoiceMethod == null || CurrentModuleProperty == null || CurrentVoiceProperty == null) {
                WarnOnce("The game's TTS handler looks different than expected");
                return;
            }

            if (ReferenceEquals(CurrentModuleProperty.GetValue(handler), module)) {
                ChangeVoiceMethod.Invoke(handler, new object[] { module.CurrentVoice });
            }
            else if (!module.Voices.ContainsKey(module.CurrentVoice)) {
                CurrentVoiceProperty.SetValue(module, module.Voices.Keys.First());
            }
        }
        catch (Exception e) {
            WarnOnce($"Could not tell the game about the new voices: {e.Message}");
        }
    }

    private static void WarnOnce(string message) {
        if (warned) return;
        warned = true;
        MelonLogger.Warning($"{message}, the new voices will show up after reopening the TTS settings or restarting the game.");
    }
}
