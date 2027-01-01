using System.Reflection;
using System.Reflection.Emit;
using ABI.CCK.Components;
using ABI_RC.Core.Player;
using ABI_RC.Systems.NetworkIK;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace Astro.DitheredLookalikes;

public sealed class DitheredLookalikesMod : MelonMod
{
    internal const string Version = "0.6.1";
    private MelonPreferences_Category prefs;
    private AssetBundle bundle;
    private static MelonPreferences_Entry<bool> enabled, skipDefault;
    private static readonly FieldInfo HasSettings = AccessTools.Field(typeof(PuppetMaster), "_aasHasValues");
    private static MelonPreferences_Entry<float> duration, lightingStrength;
    private static Shader shader, composite;
    private static MelonPreferences_Entry<bool> originalMaterials, preserveFinish, logFinishes;
    private static readonly Dictionary<PuppetMaster, Blend> Active = new();
    private static readonly List<PuppetMaster> Finished = new();
    private static FieldInfo remote, asset, shown, root;

    public override void OnInitializeMelon()
    {
        // Keep the internal preference ID so existing installations retain their settings.
        prefs = MelonPreferences.CreateCategory("SoftSwap", "Dithered Lookalikes");
        enabled = prefs.CreateEntry("Enabled", true, "Enable avatar crossfades");
        skipDefault = prefs.CreateEntry("SkipDefaultProfile", true, "Skip default AAS profiles",
            "Only fade when a synced AAS menu value differs from its published default.");
        originalMaterials = prefs.CreateEntry("OriginalMaterials", true, "Use original avatar shaders",
            "Layer original shading over the base dither. Turn off to use the simpler texture-only effect.");
        preserveFinish = prefs.CreateEntry("ReflectiveMaterials", true, "Preserve reflective finishes",
            "Approximate metallic surfaces and matcaps on the full avatar during swaps.");
        logFinishes = prefs.CreateEntry("LogFinishes", false, "Log shader details",
            "Write shader and texture property names for full avatar transitions to Player.log.");
        lightingStrength = prefs.CreateEntry("EnvironmentLighting", 1f, "Environment lighting",
            "Blend lighting strength from 0 (previous brightness) to 1 (strongest correction).");
        duration = prefs.CreateEntry("DurationMs", 300f, "Blend duration (ms)", "Range 50 to 1000 ms.");

        // These types are newer than the repository's stripped game references.
        remote = AccessTools.Field(typeof(PuppetMaster), "_lookalike");
        if (remote != null)
        {
            shown = AccessTools.Field(remote.FieldType, "_shown");
            asset = AccessTools.Field(remote.FieldType, "_asset");
        }
        if (shown != null) root = AccessTools.Field(shown.FieldType, "Root");
        var hide = AccessTools.Method(typeof(NetworkPlayerSystem), "UpdatePlayers");
        var show = AccessTools.Method(typeof(NetworkPlayerSystem), "ShowPosedAvatars");
        if (root == null || asset == null || hide == null || show == null)
        {
            LoggerInstance.Warning("Unrecognized lookalike API. Leaving visibility unchanged.");
            return;
        }

        using var stream = typeof(DitheredLookalikesMod).Assembly.GetManifestResourceStream("ditheredlookalikes.bundle");
        using var reader = new BinaryReader(stream);
        bundle = AssetBundle.LoadFromMemory(reader.ReadBytes((int)stream.Length));
        if (!bundle)
        {
            LoggerInstance.Warning($"Unity {Application.unityVersion} rejected the embedded shader bundle. DitheredLookalikes disabled.");
            return;
        }
        shader = bundle.LoadAsset<Shader>("Assets/DitheredLookalikes.shader");
        composite = bundle.LoadAsset<Shader>("Assets/Composite.shader");
        if (!shader)
        {
            LoggerInstance.Warning("DitheredLookalikes.shader missing from the loaded bundle. DitheredLookalikes disabled.");
            return;
        }
        if (!shader.isSupported)
        {
            LoggerInstance.Warning($"Dither shader unsupported on {SystemInfo.graphicsDeviceType}. DitheredLookalikes disabled.");
            return;
        }
        shader.hideFlags = HideFlags.HideAndDontSave;
        if (composite && composite.isSupported && SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Direct3D11)
            composite.hideFlags = HideFlags.HideAndDontSave;
        else
        {
            composite = null;
            LoggerInstance.Warning("Original material rendering unavailable. Using texture-only dithering.");
        }
        var patch = new HarmonyMethod(typeof(DitheredLookalikesMod), nameof(WrapVisibility));
        Camera.onPreCull += BeforeCamera;
        HarmonyInstance.Patch(hide, transpiler: patch);
        HarmonyInstance.Patch(show, transpiler: patch);
        LoggerInstance.Msg($"Dither shader loaded on {SystemInfo.graphicsDeviceType}. Distance blend hooks installed.");
        try
        {
            var setup = AccessTools.Method(typeof(PlayerBase), "SetupAvatar");
            if (setup == null) throw new MissingMethodException("PlayerBase.SetupAvatar");
            HarmonyInstance.Patch(setup, transpiler: new HarmonyMethod(typeof(DitheredLookalikesMod), nameof(InterceptLoad)));
            LoggerInstance.Msg("First-load blending enabled.");
        }
        catch (Exception ex)
        {
            LoggerInstance.Warning($"First-load blending unavailable. Distance blending remains enabled. {ex.Message}");
        }
    }

    // Patch just the two network LOD call sites. Other callers include manual blocks.
    private static IEnumerable<CodeInstruction> WrapVisibility(IEnumerable<CodeInstruction> instructions)
    {
        var original = AccessTools.Method(typeof(PuppetMaster), nameof(PuppetMaster.SetAvatarVisibility));
        var wrapper = AccessTools.Method(typeof(DitheredLookalikesMod), nameof(Switch));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(original))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = wrapper;
            }
            yield return instruction;
        }
    }

    internal static GameObject Lookalike(PuppetMaster player)
    {
        var instance = remote.GetValue(player);
        var body = instance == null ? null : shown.GetValue(instance);
        return body == null ? null : root.GetValue(body) as GameObject;
    }

    internal static bool HasAsset(PuppetMaster player)
    {
        var instance = remote.GetValue(player);
        return instance != null && asset.GetValue(instance) != null;
    }

    // SetupBody has installed the new avatar here, but UpdateShownBody has
    // not yet released the visible lookalike. OnRemoteAvatarLoad is too late.
    private static IEnumerable<CodeInstruction> InterceptLoad(IEnumerable<CodeInstruction> instructions)
    {
        var update = AccessTools.Method(typeof(PlayerBase), "UpdateShownBody");
        var capture = AccessTools.Method(typeof(DitheredLookalikesMod), nameof(BeforeFirstShow));
        int matches = 0;
        foreach (var instruction in instructions)
        {
            if (update != null && instruction.Calls(update))
            {
                ++matches;
                // Leave the original receiver on the stack for the virtual call.
                yield return new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(instruction);
                yield return new CodeInstruction(OpCodes.Call, capture);
            }
            yield return instruction;
        }
        if (matches != 1) throw new InvalidOperationException("Unexpected avatar setup sequence");
    }

    private static void BeforeFirstShow(PlayerBase instance)
    {
        if (instance is PuppetMaster player && player.IsAvatarLoaded && !player.IsAvatarHidden)
            BeginTransition(player, true);
    }

    private static void Switch(PuppetMaster player, bool visible)
    {
        if (player.IsAvatarHidden == visible) BeginTransition(player, visible);
        player.SetAvatarVisibility(visible);
    }

    private static void BeginTransition(PuppetMaster player, bool visible)
    {
        try
        {
            float start = 0;
            if (Active.Remove(player, out var old))
            {
                if (old.Visible != visible) start = 1 - old.Progress;
                old.Dispose();
            }
            if (!enabled.Value || !shader || !player.IsInView || !player.IsAvatarLoaded ||
                !player.AvatarObject || !HasAsset(player)) return;

            var source = visible ? Lookalike(player) : player.AvatarObject;
            if (!source || !source.activeInHierarchy) return;
            if (!visible && skipDefault.Value && !HasAasDifference(player)) return;

            var blend = new Blend(player, visible, shader, start, originalMaterials.Value ? composite : null,
                Mathf.Clamp01(lightingStrength.Value), preserveFinish.Value);
            blend.LogFinishes = logFinishes.Value;
            // CVR restores buffered settings during SetAvatarVisibility or OnAttachAvatar.
            blend.PendingProfileCheck = visible && skipDefault.Value;
            Active.Add(player, blend);
            blend.Capture(source);
        }
        catch (Exception ex)
        {
            if (Active.Remove(player, out var blend)) blend.Dispose();
            MelonLogger.Warning($"Dithered Lookalikes skipped a transition: {ex.Message}");
        }
    }

    private static bool HasAasDifference(PuppetMaster player)
    {
        try
        {
            var manager = player.AnimatorManager;
            if (manager == null || !manager.IsInitialized || !manager.Avatar) return false;
            var avatar = manager.Avatar;
            if (!avatar.avatarUsesAdvancedSettings || avatar.avatarSettings?.settings == null) return false;
            if (HasSettings?.GetValue(player) is not true || !manager.Animator ||
                !manager.Animator.isInitialized) return false;
            var defaults = avatar.avatarSettings.GetDefaultProfileValues();
            if (defaults == null || defaults.Count == 0) return false;

            var streamed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var stream in avatar.GetComponentsInChildren<CVRParameterStream>(true))
            {
                if (!stream || stream.entries == null) continue;
                foreach (var entry in stream.entries)
                    if (entry != null) streamed.Add(entry.parameterName);
            }

            foreach (var setting in defaults)
            {
                // CVR's CanSaveToProfile requires IsAAS and excludes core and read-only inputs.
                if (string.IsNullOrEmpty(setting.name) || streamed.Contains(setting.name) ||
                    !manager.Parameters.TryGetValue(setting.name, out var parameter) ||
                    !parameter.CanSaveToProfile || !parameter.IsSynced) continue;
                if (manager.GetParameter(setting.name, out float current) &&
                    float.IsFinite(current) && float.IsFinite(setting.value) &&
                    Mathf.Abs(current - setting.value) > .0001f) return true;
            }
            return false;
        }
        catch (Exception ex)
        {
            MelonLogger.Warning($"Dithered Lookalikes could not compare AAS defaults: {ex.Message}");
            return false;
        }
    }

    private static void BeforeCamera(Camera camera)
    {
        foreach (var pair in Active)
        {
            try
            {
                if (pair.Value.PendingProfileCheck)
                {
                    pair.Value.PendingProfileCheck = false;
                    if (!HasAasDifference(pair.Key))
                    {
                        Finished.Add(pair.Key);
                        continue;
                    }
                }
                pair.Value.Render(camera);
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"Dithered Lookalikes skipped a transition: {ex.Message}");
                Finished.Add(pair.Key);
            }
        }
        CleanUp();
    }

    public override void OnUpdate()
    {
        if (Active.Count == 0) return;
        float seconds = Mathf.Clamp(duration.Value, 50, 1000) * .001f;
        foreach (var pair in Active)
            if (!enabled.Value || !pair.Value.Advance(Time.unscaledDeltaTime / seconds))
                Finished.Add(pair.Key);
        CleanUp();
    }

    private static void CleanUp()
    {
        foreach (var player in Finished)
            if (Active.Remove(player, out var blend)) blend.Dispose();
        Finished.Clear();
    }

    public override void OnDeinitializeMelon()
    {
        Camera.onPreCull -= BeforeCamera;
        foreach (var blend in Active.Values)
            TryCleanup("restore avatar", blend.Dispose);
        Active.Clear();
        Finished.Clear();

        // Release both bundled shaders before the next copy loads in this frame.
        shader = composite = null;
        if (bundle) TryCleanup("unload shaders", () => bundle.Unload(true));
        bundle = null;

        if (prefs != null)
        {
            TryCleanup("save settings", () => prefs.SaveToFile(false));
            MelonPreferences.Categories.Remove(prefs);
            prefs = null;
        }
    }

    private void TryCleanup(string action, Action cleanup)
    {
        try { cleanup(); }
        catch (Exception ex) { LoggerInstance.Warning($"Failed to {action}: {ex.Message}"); }
    }
}
