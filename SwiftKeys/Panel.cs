using UnityEngine;

namespace Astro.SwiftKeys;

internal sealed class Panel : IDisposable
{
    internal const int Width = 1200, Height = 660, StripHeight = 200;
    internal readonly int VisibleHeight;
    internal readonly PanelMode Mode;
    private float fadeStart, opacity = 1, closingOpacity;
    private readonly Surface surface;
    internal readonly float Scale;
    private readonly GameObject anchor;
    internal readonly KeyboardPose Pose;
    private readonly List<(Rect rect, string key, Visual image, Visual label, Color color, Visual hint)> keys = new();
    private readonly Visual draft, count;
    private readonly Preview preview = new();
    private Editor draftEdit;
    private static readonly Rect DraftBounds = new(35,58,1130,66);
    private readonly Visual[,] handles = new Visual[8,4];
    private int visibleCorner = -1;
    private bool resizing;
    private readonly string hint;
    private readonly KeyboardTheme theme = new();
    private bool correcting;
    internal readonly SwipeTrail Trail;

    internal Panel(MeshRenderer mesh, Transform plane, string title, string placeholder, string submit,
        bool multiline, float scale, bool toolkit, bool mainMenu, bool comms, PanelMode mode)
    {
        hint = placeholder;
        Scale = scale;
        Mode = mode;
        bool compact = mode == PanelMode.Compact;
        VisibleHeight = compact ? StripHeight : Height;
        anchor = new GameObject("SwiftKeys placement");
        Pose = new KeyboardPose(plane,anchor.transform,scale,mainMenu,comms,mode);
        try
        {
            surface = toolkit ? new ToolkitSurface(mesh,anchor.transform,Scale,VisibleHeight,theme)
                : new CanvasSurface(mesh,anchor.transform,Scale,VisibleHeight,theme);
            surface.Box(new Rect(0,0,Width,VisibleHeight), theme.Background);
            surface.Label(new Rect(48,5,490,46), string.IsNullOrEmpty(title) ? "SwiftKeys" : title, 24, TextAnchor.MiddleLeft).Color = theme.Highlight;
            count = surface.Label(new Rect(550,5,132,46), "", 21);
            if (mode != PanelMode.VR)
                Key("ToggleLayout",690,4,162,50,theme.Accent,compact ? "Expand" : "Collapse");
            Key("Clear",852,4,115,50);
            Key("Stock",967,4,115,50);
            Key("Close",1082,4,82,50,caption:"X");
            surface.Box(new Rect(19,58,1162,66), theme.Modifier);
            draft = surface.Label(DraftBounds, "", 34, TextAnchor.MiddleLeft, draft:true);
            surface.LayoutReady = UpdateDraft;
            for (int i = 0; i < 3; i++) Key("pick"+i, 15+i*390, 129, 390, 64, theme.Accent);

            if (!compact)
            {
                AddTypingKeys(multiline,comms,submit);
                Trail = new SwipeTrail(Scale,theme.Highlight);
                surface.Attach(Trail);
            }
            AddHandles();
        }
        catch { Dispose(); throw; }
    }

    private void AddTypingKeys(bool multiline, bool comms, string submit)
    {
        for (int row = 0; row < Layout.Rows.Length; row++)
        {
            float x = Layout.Indent[row];
            foreach (char c in Layout.Rows[row]) Unit(c.ToString(), row, x++, c == '\\' ? 1.5f : 1);
        }
        Unit("Back",0,13,2,"Backspace");
        Unit("Tab",1,0,1.5f);
        Unit("Caps Lock",2,0,1.75f);
        Unit(multiline ? "New line" : "Enter",2,12.75f,2.25f,"Enter");
        Unit("Shift",3,0,2.25f);
        Unit("Shift",3,12.25f,2.75f);
        Unit("Copy",4,0,1.5f);
        Unit("Paste",4,1.5f,1.5f);
        Unit("Delete",4,3,1.25f,"Del");
        Unit("Space",4,4.25f,6.25f,"Space");
        Unit(comms ? "Older" : "Left",4,10.5f,1.125f,comms ? "↑" : "←");
        Unit(comms ? "Newer" : "Right",4,11.625f,1.125f,comms ? "↓" : "→");
        Unit("Submit",4,12.75f,2.25f,comms ? "Send" : string.IsNullOrEmpty(submit) || submit == "Success" ? "Submit" : submit,theme.Accent);
    }

    private void AddHandles()
    {
        for (int i = 0; i < 4; i++)
        {
            // Mirror the same bracket into each corner without relying on font glyphs.
            Visual Part(float x, float y, float w, float h) => surface.Box(new Rect(
                (i & 1) == 0 ? x : Width-x-w, i < 2 ? y : VisibleHeight-y-h,w,h), Color.clear);
            handles[i,0] = Part(1,1,37,37);
            handles[i,1] = Part(6,6,26,5);
            handles[i,2] = Part(6,6,5,26);
            handles[i,3] = Part(17,17,8,8);
        }
        for (int i = 4; i < 8; i++)
        {
            float x = i == 4 ? 9 : i == 5 ? Width-9 : Width/2;
            float y = i == 6 ? 9 : i == 7 ? VisibleHeight-9 : VisibleHeight/2;
            Visual Bar(float a, float b, float w, float h) => surface.Box(i < 6
                ? new Rect(x+a,y+b,w,h) : new Rect(x+b,y+a,h,w),Color.clear);
            handles[i,0] = Bar(-9,-54,18,108);
            for (int j = 1; j <= 3; j++) handles[i,j] = Bar(-3,(j-2)*25-10,6,20);
        }
    }

    internal void Place(Placement placement) => Pose.Sync(placement);

    internal void StartFade(bool closing)
    {
        fadeStart = Time.unscaledTime;
        if (closing) closingOpacity = opacity;
        else surface.Opacity = opacity = 0;
    }

    internal bool Fade(bool closing)
    {
        if (!closing && opacity >= 1) return true;
        float t = Placement.Fade((Time.unscaledTime-fadeStart)/(closing ? .10f : .14f));
        surface.Opacity = opacity = closing ? closingOpacity*(1-t) : t;
        return t >= 1;
    }

    internal void ShowCorner(int corner, bool active = false)
    {
        if (visibleCorner == corner && resizing == active) return;
        if (visibleCorner >= 0)
            for (int j = 0; j < 4; j++) handles[visibleCorner,j].Color = Color.clear;
        visibleCorner = corner;
        resizing = active;
        if (corner < 0) return;
        handles[corner,0].Color = active ? theme.Accent : theme.Background;
        for (int j = 1; j < 4; j++) handles[corner,j].Color = active ? Color.white : theme.Highlight;
    }

    private void Unit(string id, int row, float x, float width, string caption = null, Color? color = null)
    {
        Key(id,15+x*Layout.Pitch,195+row*Layout.RowHeight,width*Layout.Pitch,Layout.RowHeight,color,caption);
    }

    private void Key(string id, float x, float y, float width, float height = 75, Color? color = null, string caption = null)
    {
        var area = new Rect(x,y,width,height);
        var inner = new Rect(x+4,y+4,width-8,height-8);
        var tint = color ?? (id.Length == 1 || id == "Space" ? theme.Tile : theme.Modifier);
        var box = surface.Box(inner,tint);
        Visual hint = null;
        if (Layout.SymbolHint(id,false) is string symbol)
        {
            hint = surface.Label(new Rect(x+width-33,y+8,26,25),symbol,20);
            hint.Color = theme.Highlight;
        }
        var label = surface.Label(inner, caption ?? id, id.Length == 1 || id is "Left" or "Right" or "Older" or "Newer" ? 36 : 25);
        keys.Add((area,id,box,label,tint,hint));
    }

    internal string Hit(float x, float y)
    {
        if (y >= DraftBounds.yMin && y <= DraftBounds.yMax && x >= 19 && x <= Width-19) return "Preview";
        foreach (var k in keys) if (k.rect.Contains(new Vector2(x,y))) return k.key;
        return null;
    }

    internal int TextHit(float x) => preview.Hit((x-DraftBounds.x)*Scale);

    internal int DragText(float x, KeyPointer hand)
    {
        if (x >= DraftBounds.xMin && x <= DraftBounds.xMax) return TextHit(x);
        int direction = x < DraftBounds.xMin ? -1 : 1;
        if (Time.unscaledTime < hand.Repeat) return direction < 0 ? preview.Start : preview.End;
        hand.Repeat = Time.unscaledTime+.07f;
        return preview.Scroll(direction);
    }

    internal void Highlight(KeyPointer left, KeyPointer right, KeyPointer desktop)
    {
        foreach (var k in keys)
        {
            bool pressed = left?.Held == k.key || right?.Held == k.key || desktop?.Held == k.key;
            bool hover = right?.Hover == k.key || desktop?.Hover == k.key;
            k.image.Color = pressed ? theme.Press : left?.Hover == k.key ? theme.LeftHover :
                hover ? theme.Hover : correcting && k.key == "pick0" ? theme.Correction : k.color;
        }
    }

    private void UpdateDraft()
    {
        var edit = draftEdit;
        if (edit == null || surface.Measure == null) return;
        string visible = preview.Display(edit,DraftBounds.width*Scale-4,surface.Measure);
        draft.Text = edit.Value.Length == 0 ? hint ?? "" : visible;
        draft.Color = edit.Value.Length == 0 ? Color.Lerp(theme.Modifier,Color.white,.67f) : Color.white;
        surface.Mark(preview,edit);
    }

    internal void Refresh(Editor edit, bool shift, bool caps)
    {
        draftEdit = edit;
        UpdateDraft();
        correcting = edit.HasCorrection;
        count.Text = edit.Limit > 0 ? $"{edit.Value.Length} / {edit.Limit}" : edit.Value.Length.ToString();
        bool capitalize = caps || edit.SentenceStart;
        foreach (var k in keys)
        {
            if (k.key.StartsWith("pick",StringComparison.Ordinal))
            {
                int i = k.key[4]-'0';
                k.label.Text = i < edit.Choices.Length ? edit.Choices[i] : "";
                k.label.Color = i == 0 && correcting ? theme.Highlight : Color.white;
                if (i == 0) k.image.Color = correcting ? theme.Correction : k.color;
            }
            else if (k.key.Length == 1)
            {
                k.label.Text = Layout.Character(k.key,shift,capitalize);
                if (k.hint != null) k.hint.Text = Layout.SymbolHint(k.key,shift) ?? "";
            }
            else if (k.key == "Caps Lock") k.label.Color = caps ? theme.Highlight : Color.white;
            else if (k.key == "Shift") k.label.Color = shift ? theme.Highlight : Color.white;
        }
    }

    public void Dispose()
    {
        surface?.Dispose();
        if (anchor) { anchor.SetActive(false); UnityEngine.Object.Destroy(anchor); }
    }
}
