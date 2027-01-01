using System.Collections;
using System.Reflection;
using MelonLoader;
using UnityEngine;

namespace Astro.SwiftKeys;

// Menu mods can outlive the MelonPreferences entries captured by their controls.
// Resolve optional integrations only after MelonLoader has registered this copy.
internal sealed class PreferenceMenus
{
    private readonly MelonPreferences_Category prefs;
    private readonly MelonLogger.Instance log;
    private bool started;
    private MethodInfo getPage;
    private float retryAt;

    internal PreferenceMenus(MelonPreferences_Category prefs, MelonLogger.Instance log)
    {
        this.prefs = prefs;
        this.log = log;
    }

    internal void Refresh()
    {
        if (!started)
        {
            started = true;
            foreach (var mod in MelonBase.RegisteredMelons)
            {
                var assembly = mod.GetType().Assembly;
                var name = assembly.GetName();
                try
                {
                    if (name.Name == "BTKUILib")
                        getPage = assembly.GetType("BTKUILib.QuickMenuAPI")?.GetMethod("GetMLPrefsPageByIdentifier");
                    // This version caches its generated pages and has no public refresh API.
                    if (name.Name == "Mowods" && name.Version == new Version(1,0,1,0))
                        RefreshMowods(assembly);
                }
                catch (Exception ex) { log.Warning($"Could not refresh {name.Name}: {ex.GetBaseException().Message}"); }
            }
        }
        if (getPage == null || Time.unscaledTime < retryAt) return;
        try
        {
            retryAt = Time.unscaledTime + 1;
            var page = getPage.Invoke(null,new object[] { prefs.Identifier });
            if (page == null) return; // The quick menu hasn't been generated yet.
            getPage = null;
            var type = page.GetType();
            var add = type.GetMethod("AddCategory",new[] { typeof(string) });
            var toggle = add.ReturnType.GetMethod("AddMelonToggle");
            var number = add.ReturnType.GetMethod("AddMelonNumberInput");
            if (toggle == null || number == null) return;
            type.GetMethod("ClearChildren").Invoke(page,null);
            var controls = add.Invoke(page,new object[] { "Preferences" });
            foreach (var entry in prefs.Entries.Where(e => !e.IsHidden))
            {
                if (entry is MelonPreferences_Entry<bool>) toggle.Invoke(controls,new object[] { entry });
                if (entry is MelonPreferences_Entry<float>) number.Invoke(controls,new object[] { entry,"Pencil",Type.Missing });
            }
            log.Msg("Refreshed SwiftKeys toggles and numeric inputs in BTKUI.");
        }
        catch (Exception ex)
        {
            getPage = null;
            log.Warning($"Could not refresh BTKUI: {ex.GetBaseException().Message}");
        }
    }

    private void RefreshMowods(Assembly assembly)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type Model(string name) => assembly.GetType("NAK.Mowods."+name,true);
        var menu = Model("Menu");
        if (menu.GetField("_pages",flags).GetValue(null) is not IList pages) return;
        var page = pages.Cast<object>().SingleOrDefault(p =>
            (string)Model("Page").GetProperty("Name",flags).GetValue(p) == prefs.Identifier);
        if (page == null) return;
        var sections = (IList)Model("Page").GetField("_sections",flags).GetValue(page);
        if (sections.Count != 1) return;
        var items = (IList)Model("Section").GetField("_items",flags).GetValue(sections[0]);
        var nodes = (IList)menu.GetField("Nodes",flags).GetValue(null);
        var id = Model("Node").GetField("Id",flags);
        var create = Model("MelonIngest").GetMethod("CreateSetting",flags);
        var register = menu.GetMethod("Register",flags);
        var previous = new Dictionary<string,int>();
        foreach (var item in items)
        {
            var binding = Model("Setting").GetProperty("Binding",flags).GetValue(item);
            var entry = (MelonPreferences_Entry)Model("Binding").GetProperty("Entry",flags).GetValue(binding);
            if (entry?.Category?.Identifier != prefs.Identifier || entry.Category == prefs) return;
            int index = (int)id.GetValue(item);
            if (nodes[index] != item) return;
            previous.Add(entry.Identifier,index);
        }
        var updated = prefs.Entries.Where(e => !e.IsHidden)
            .Select(e => (e.Identifier, item:create.Invoke(null,new object[] { e }))).ToArray();
        if (updated.Any(pair => pair.item == null)) return;
        // Keep existing IDs valid for an open menu. Never rebuild another mod's nodes.
        foreach (var (key,item) in updated)
        {
            if (previous.TryGetValue(key,out int index))
            {
                id.SetValue(item,index);
                nodes[index] = item;
            }
            else register.Invoke(null,new[] { item });
        }
        items.Clear();
        foreach (var pair in updated) items.Add(pair.item);
        Model("Page").GetField("_assembly",flags).SetValue(page,typeof(SwiftKeysMod).Assembly);
        log.Msg($"Refreshed {updated.Length} SwiftKeys controls in Mowods.");
    }
}
