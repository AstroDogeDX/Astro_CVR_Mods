using ABI_RC.Core.Savior;
using ABI_RC.Systems.PlayerColors;
using UnityEngine;

namespace Astro.SwiftKeys;

internal sealed class KeyboardTheme
{
    internal readonly Color Background, Tile, Modifier, Accent, Highlight, Selection;
    internal readonly Color Hover, LeftHover, Press, Correction;

    // Match CVR's ViewColourHandler brightness limits while keeping white
    // legends readable even with a very bright player colour.
    private static Color Limit(Color color, float maximum)
    {
        float luma = 255*(.2126f*color.r + .7152f*color.g + .0722f*color.b);
        if (luma > maximum) color *= maximum/luma;
        color.a = 1;
        return color;
    }

    internal KeyboardTheme()
    {
        var port = MetaPort.Instance;
        var settings = port ? port.settings : null;
        bool enabled = settings?.GetSettingsBool(PlayerColorsManager.ColourizeMenuSettingKey,false) == true;
        var colors = PlayerColorsManager.CurrentColors;
        Color primary = enabled ? colors.PrimaryColor : new Color32(34,34,34,255);
        Color secondary = enabled ? colors.SecondaryColor : new Color32(169,40,0,255);
        float maximum = settings?.GetSettingsFloat("GeneralUIPrimaryColourMaxLuma",40) ?? 40;
        Background = Limit(primary,Mathf.Clamp(maximum,0,80));
        Modifier = Background.maxColorComponent < .12f
            ? Color.Lerp(Background,Color.white,.1f) : Color.Lerp(Background,Color.black,.3f);
        Tile = Color.Lerp(Background,Color.white,.10f);
        Accent = Limit(secondary,120);
        if (Math.Abs(Accent.r-Background.r)+Math.Abs(Accent.g-Background.g)+Math.Abs(Accent.b-Background.b) < .25f)
            Accent = Limit(Color.Lerp(Accent,Color.white,.24f),120);
        Highlight = Color.Lerp(Accent,Color.white,.62f);
        Selection = new Color(Highlight.r,Highlight.g,Highlight.b,.42f);
        Correction = Color.Lerp(Accent,Color.black,.46f);
        Hover = Limit(Color.Lerp(Tile,Highlight,.42f),120);
        LeftHover = Color.Lerp(Tile,Color.white,.22f);
        Press = Color.Lerp(Accent,Color.black,.36f);
    }
}
