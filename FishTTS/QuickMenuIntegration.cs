using System.Text.RegularExpressions;
using ABI_RC.Systems.UI.UILib;
using ABI_RC.Systems.UI.UILib.UIObjects;
using ABI_RC.Systems.UI.UILib.UIObjects.Components;
using MelonLoader;

namespace Astro.FishTTS;

/// <summary>
/// The Fish Audio page in the quick menu, where the voices can be switched, added and removed. UILib (the game's quick menu
/// API) keeps the page as a model that is generated into the menu as it's opened, so the lists can simply be rebuilt whenever
/// the voices change. Kept in its own class, and only called inside a try/catch, so an older game without UILib can't break the mod.
/// </summary>
internal static class QuickMenuIntegration {

    // How many of the menu's 12 columns a voice button takes up, so two fit next to each other
    private const int VoiceButtonColumns = 6;
    private const int MaxTitleLength = 30;

    private static FishTTSModule module;
    private static TextBlock status;
    private static ToggleButton streamToggle;
    private static Category accountCategory;
    private static Category savedCategory;

    public static void Register(FishTTSModule fishModule) {
        module = fishModule;
        PrepareIcons();

        Page page = Page.GetOrCreatePage(FishTTS.ModuleId, "Fish Audio", true, "FishIcon");
        page.MenuTitle = "Fish Audio";
        page.MenuSubtitle = "Pick a text to speech voice, or add one by its ID";

        Category actions = page.AddCategory("Fish Audio", true, false, false);
        actions.AddButton("Add Voice", "AddIcon", "Add a voice by its ID, or by the link to it on fish.audio", ButtonStyle.TextWithIcon).OnPress = OpenAddVoiceKeyboard;
        actions.AddButton("Refresh", "RefreshIcon", "Load your voices from Fish Audio again", ButtonStyle.TextWithIcon).OnPress = () => module.StartRefresh(true);

        // The same setting as in the mod settings, so changing it in either place shows in the other
        streamToggle = actions.AddToggle("Stream Through Mic", "Send the speech out through the voice chat as it is being generated, instead of using the game's TTS",
            FishTTSSettings.StreamThroughMicrophone.Value);
        streamToggle.OnValueUpdated = enabled => {
            FishTTSSettings.StreamThroughMicrophone.Value = enabled;
            FishTTSSettings.Category.SaveToFile(false);
        };
        FishTTSSettings.StreamThroughMicrophone.OnEntryValueChanged.Subscribe((_, enabled) => streamToggle.ToggleValue = enabled);

        status = actions.AddTextBlock("");

        accountCategory = page.AddCategory("Your Voices", true, true, false);
        savedCategory = page.AddCategory("Saved Voices", true, true, false);

        // The voices can change behind our back (the TTS settings in the main menu), so look again whenever the page is opened
        page.OnVisibilityChanged += (visible, _) => {
            if (visible) Refresh();
        };
        module.VoicesChanged += Refresh;

        Refresh();
    }

    /// <summary>
    /// Rebuilds what the page shows: which voice is in use, and the buttons for all the voices.
    /// </summary>
    private static void Refresh() {
        try {
            var (account, saved) = module.GetVoiceLists();
            string selected = module.SelectedVoiceId;

            status.Text = selected != null
                ? $"Using: {module.VoiceTitle(selected) ?? selected}"
                : "Fish Audio isn't your TTS module right now. Picking a voice switches to it.";

            string keyHint = string.IsNullOrWhiteSpace(FishTTSSettings.ApiKey.Value)
                ? "Add your Fish Audio API key in the mod settings, then press Refresh."
                : null;

            Populate(accountCategory, account, selected, false, keyHint, null);
            Populate(savedCategory, saved, selected, true, null,
                "Nothing saved yet. Use Add Voice with the ID of any voice on fish.audio.");
        }
        catch (Exception e) {
            MelonLogger.Warning($"Could not update the Fish Audio quick menu page: {e.Message}");
        }
    }

    /// <param name="headerHint">Shown above the voices when there's something to point out, or null.</param>
    /// <param name="emptyHint">Shown in place of the voices when there are none, or null.</param>
    private static void Populate(Category category, List<VoiceInfo> voices, string selectedId, bool removable, string headerHint, string emptyHint) {
        category.ClearChildren();

        if (headerHint != null) category.AddTextBlock(headerHint);
        if (voices.Count == 0) {
            if (emptyHint != null) category.AddTextBlock(emptyHint);
            return;
        }

        foreach (VoiceInfo voice in voices) {
            string id = voice.Id;
            string title = voice.Title;

            string tooltip = removable
                ? "Click to use this voice. Hold to remove it from your saved voices."
                : "Click to use this voice.";

            Button button = category.AddButton(Shorten(title), id == selectedId ? "CheckIcon" : "VoiceIcon", tooltip, ButtonStyle.TextWithIcon);
            button.ColumnCount = VoiceButtonColumns;
            button.OnPress = () => SelectVoice(id);
            if (removable) button.OnHeld = () => ConfirmRemove(id, title);
        }
    }

    private static void SelectVoice(string id) {
        try {
            module.SelectVoice(id);
            Refresh();
        }
        catch (Exception e) {
            MelonLogger.Warning($"Could not switch the voice: {e.Message}");
        }
    }

    private static void ConfirmRemove(string id, string title) {
        QuickMenuAPI.ShowConfirm("Remove voice", $"Remove '{title}' from your saved voices?",
            () => module.RemoveSavedVoice(id), null, "Remove", "Keep");
    }

    private static void OpenAddVoiceKeyboard() {
        QuickMenuAPI.OpenKeyboard("", text => module.StartAddVoices(text), "Voice ID or fish.audio link", 300, false, "Add a voice");
    }

    /// <summary>
    /// UILib looks icons up by name in the game's folder for the mod, so ours have to be put there first.
    /// </summary>
    private static void PrepareIcons() {
        try {
            var assembly = typeof(QuickMenuIntegration).Assembly;
            foreach (string resource in assembly.GetManifestResourceNames()) {
                if (!resource.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;

                // Resource names look like FishTTS.Resources.FishIcon.png
                string name = resource.Substring(0, resource.Length - ".png".Length);
                name = name.Substring(name.LastIndexOf('.') + 1);

                using var stream = assembly.GetManifestResourceStream(resource);
                QuickMenuAPI.PrepareIcon(FishTTS.ModuleId, name, stream);
            }
        }
        catch (Exception e) {
            MelonLogger.Warning($"Could not prepare the icons for the quick menu page, it will show without them: {e.Message}");
        }
    }

    private static string Shorten(string title) {
        // Titles are user written, keep them to a single tidy line that fits the button
        string line = Regex.Replace(title ?? "", @"\s+", " ").Trim();
        return line.Length <= MaxTitleLength ? line : line.Substring(0, MaxTitleLength - 1).TrimEnd() + "…";
    }
}
