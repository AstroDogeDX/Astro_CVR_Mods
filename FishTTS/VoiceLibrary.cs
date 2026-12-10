using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace Astro.FishTTS;

/// <summary>
/// Keeps track of the voices we offer: the ones that belong to the user's Fish Audio account (refreshed from the API),
/// and the ones the user saved by id from the public voice library. Both lists are kept on disk, so the voice list is
/// there instantly on the next start, even without a connection.
/// </summary>
internal class VoiceLibrary {

    /// <summary>Caps how many voices one pasted text can add, so pasting a wall of text can't fire off a wall of requests.</summary>
    public const int MaxIdsPerSubmit = 20;

    // Voice ids are 32 character hex strings, found in the voice's fish.audio/m/<id> link
    private static readonly Regex VoiceIdRegex = new("(?<![0-9a-fA-F])[0-9a-fA-F]{32}(?![0-9a-fA-F])", RegexOptions.Compiled);

    private readonly string ownPath;
    private readonly string savedPath;
    private readonly Action<string> warn;

    /// <summary>The voices owned by the account the API key belongs to.</summary>
    public List<VoiceInfo> Own { get; private set; } = new();

    /// <summary>The voices the user added by id, in the order they were added.</summary>
    public List<VoiceInfo> Saved { get; private set; } = new();

    public VoiceLibrary(string ownPath, string savedPath, Action<string> warn) {
        this.ownPath = ownPath;
        this.savedPath = savedPath;
        this.warn = warn;
    }

    /// <summary>Loads both lists from disk, whatever can't be read is just left empty.</summary>
    public void Load() {
        Own = ReadFile(ownPath);
        Saved = ReadFile(savedPath);
    }

    /// <summary>Replaces the account's voices with a fresh list from the API.</summary>
    public void SetOwn(List<VoiceInfo> voices) {
        Own = voices;
        WriteFile(ownPath, Own);
    }

    /// <summary>
    /// Saves voices to the user's list. Voices that are already in there, or that the account owns anyway, are skipped.
    /// </summary>
    /// <returns>The voices that were actually added, and how many were skipped.</returns>
    public (List<VoiceInfo> Added, int Skipped) AddSaved(IEnumerable<VoiceInfo> voices) {
        var added = new List<VoiceInfo>();
        int skipped = 0;

        foreach (VoiceInfo voice in voices) {
            if (Saved.Any(v => v.Id == voice.Id) || Own.Any(v => v.Id == voice.Id)) {
                skipped++;
                continue;
            }
            Saved.Add(voice);
            added.Add(voice);
        }

        if (added.Count > 0) WriteFile(savedPath, Saved);
        return (added, skipped);
    }

    /// <summary>Takes a voice off the user's saved list. Voices owned by the account can't be removed from here.</summary>
    public bool RemoveSaved(string id, out VoiceInfo removed) {
        removed = Saved.FirstOrDefault(v => v.Id == id);
        if (removed == null) return false;

        Saved.Remove(removed);
        WriteFile(savedPath, Saved);
        return true;
    }

    public bool IsOwn(string id) => Own.Any(v => v.Id == id);

    /// <summary>Every voice we offer, alphabetically. A voice that is in both lists is only there once.</summary>
    public List<VoiceInfo> All() {
        return Own.Concat(Saved)
            .GroupBy(v => v.Id)
            .Select(g => g.First())
            .OrderBy(v => v.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Digs the voice ids out of pasted text, so ids, fish.audio links, and a bunch of either all work.</summary>
    public static string[] ParseIds(string text) {
        return VoiceIdRegex.Matches(text ?? "")
            .Cast<Match>()
            .Select(m => m.Value.ToLowerInvariant())
            .Distinct()
            .Take(MaxIdsPerSubmit)
            .ToArray();
    }

    private List<VoiceInfo> ReadFile(string path) {
        try {
            if (!File.Exists(path)) return new List<VoiceInfo>();
            var voices = JsonConvert.DeserializeObject<VoiceFile>(File.ReadAllText(path))?.Voices;
            return voices?.Where(v => !string.IsNullOrEmpty(v?.Id)).ToList() ?? new List<VoiceInfo>();
        }
        catch (Exception e) {
            warn($"Failed to read {Path.GetFileName(path)}: {e.Message}");
            return new List<VoiceInfo>();
        }
    }

    private void WriteFile(string path, List<VoiceInfo> voices) {
        try {
            File.WriteAllText(path, JsonConvert.SerializeObject(new VoiceFile { Voices = voices }, Formatting.Indented));
        }
        catch (Exception e) {
            warn($"Failed to save {Path.GetFileName(path)}: {e.Message}");
        }
    }

    private class VoiceFile {
        [JsonProperty("voices")] public List<VoiceInfo> Voices { get; set; }
    }
}
