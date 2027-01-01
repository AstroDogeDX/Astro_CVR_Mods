using HarmonyLib;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Astro.SwiftKeys;

// Cache values here so moving between keys only dirties the two changed faces.
internal sealed class Visual
{
    private readonly Action<Color> paint;
    private readonly Action<string> write;
    private Color? color;
    private string text;
    internal Visual(Action<Color> paint, Action<string> write = null)
    {
        this.paint = paint;
        this.write = write;
    }
    internal Color Color { set { if (color != value) paint(value); color = value; } }
    internal string Text { set { if (text != value) write(value); text = value; } }
}

internal abstract class Surface : IDisposable
{
    protected readonly Font font;
    protected readonly float scale;
    protected readonly KeyboardTheme theme;
    protected Surface(float scale, KeyboardTheme theme)
    {
        this.theme = theme;
        this.scale = scale;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (!font) throw new InvalidOperationException("No Unity UI font");
    }

    protected Rect Expand(Rect r) => new(r.x*scale,r.y,r.width*scale,r.height);
    internal abstract Visual Box(Rect rect, Color color);
    internal abstract Visual Label(Rect rect, string value, int size, TextAnchor align = TextAnchor.MiddleCenter,
        bool draft = false);
    internal Func<string,float> Measure;
    internal Action LayoutReady;
    internal Action<Preview,Editor> Mark;
    internal abstract void Attach(SwipeTrail trail);
    internal abstract float Opacity { set; }
    public abstract void Dispose();
}

internal sealed class ToolkitSurface : Surface
{
    private readonly GameObject root;
    private readonly PanelSettings settings;
    private readonly ThemeStyleSheet styleSheet;
    private readonly VisualElement tree;
    internal override float Opacity { set => tree.style.opacity = value; }

    internal ToolkitSurface(MeshRenderer mesh, Transform plane, float scale, int height, KeyboardTheme theme) : base(scale,theme)
    {
        if (!Shader.Find("Hidden/Internal-UIRDefault"))
            throw new InvalidOperationException("Missing UI Toolkit runtime shader");
        root = new GameObject("SwiftKeys Toolkit");
        root.SetActive(false);
        try
        {
            root.layer = mesh.gameObject.layer;
            root.transform.SetParent(plane,false);
            settings = ScriptableObject.CreateInstance<PanelSettings>();
            styleSheet = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            settings.themeStyleSheet = styleSheet;
            settings.renderMode = PanelRenderMode.WorldSpace;
            // CVR already supplies the pointer. Do not generate a second physics target.
            var mode = AccessTools.Field(typeof(PanelSettings),"m_ColliderUpdateMode");
            mode.SetValue(settings,Enum.Parse(mode.FieldType,"Keep"));
            float ppu = (float)AccessTools.Field(typeof(PanelSettings),"m_PixelsPerUnit").GetValue(settings);
            root.transform.localScale = new Vector3(ppu/Panel.Width,ppu/Panel.Height,ppu/Panel.Height);
            var document = root.AddComponent<UIDocument>();
            document.panelSettings = settings;
            document.worldSpaceSizeMode = UIDocument.WorldSpaceSizeMode.Fixed;
            document.worldSpaceSize = new Vector2(Panel.Width*scale,height);
            document.pivotReferenceSize = PivotReferenceSize.Layout;
            document.pivot = Pivot.Center;
            document.sortingOrder = mesh.sortingOrder + 1;
            root.SetActive(true);
            // Document order alone only orders Toolkit documents. The world renderer
            // must also sort after CVR's transparent Cohtml meshes.
            // Unity normally adds it later in UIDocument.DoUpdate.
            if (!root.GetComponent<Renderer>())
                AccessTools.Method(typeof(UIDocument),"AddOrRemoveRendererComponent")?.Invoke(document,null);
            var renderer = root.GetComponent<Renderer>();
            if (!renderer) throw new InvalidOperationException("Missing world-space UI renderer");
            renderer.sortingLayerID = mesh.sortingLayerID;
            renderer.sortingOrder = mesh.sortingOrder + 1;
            tree = document.rootVisualElement;
            if (tree?.panel == null) throw new InvalidOperationException("World-space document not attached");
            tree.pickingMode = PickingMode.Ignore;
        }
        catch { Dispose(); throw; }
    }

    private T Place<T>(T element, Rect bounds) where T : VisualElement
    {
        element.pickingMode = PickingMode.Ignore;
        var style = element.style;
        var r = Expand(bounds);
        style.position = Position.Absolute;
        style.left = r.x;
        style.top = r.y;
        style.width = r.width;
        style.height = r.height;
        tree.Add(element);
        return element;
    }

    internal override Visual Box(Rect rect, Color color)
    {
        var style = Place(new VisualElement(),rect).style;
        style.backgroundColor = color;
        style.borderTopLeftRadius = style.borderTopRightRadius =
            style.borderBottomLeftRadius = style.borderBottomRightRadius = 9;
        return new Visual(c => style.backgroundColor = c);
    }

    internal override Visual Label(Rect rect, string value, int size, TextAnchor align, bool draft)
    {
        var label = Place(new TextElement { enableRichText = false, text = value },rect);
        var style = label.style;
        style.unityFontDefinition = FontDefinition.FromFont(font);
        style.fontSize = size;
        if (!draft) style.unityTextAutoSize = new TextAutoSize(TextAutoSizeMode.BestFit,14,size);
        style.unityTextAlign = align;
        style.color = Color.white;
        style.overflow = Overflow.Hidden;
        if (draft)
        {
            style.whiteSpace = WhiteSpace.NoWrap;
            var highlight = Place(new VisualElement(),new Rect(0,rect.y+6,0,rect.height-12));
            highlight.style.backgroundColor = theme.Selection;
            var caret = Place(new VisualElement(),new Rect(0,rect.y+12,2,rect.height-24));
            caret.style.backgroundColor = theme.Highlight;
            var line = Place(new VisualElement(),new Rect(0,0,0,3));
            line.style.backgroundColor = theme.Highlight;
            float Width(string text) => label.MeasureTextSize(text,0,VisualElement.MeasureMode.Undefined,
                0,VisualElement.MeasureMode.Undefined).x;
            // Wait for the font and size to resolve once. Measure the actual text
            // instead of asking the previous frame's mesh for a character index.
            label.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (Measure != null) return;
                float marker = Width("|");
                Measure = s => Width(s+"|")-marker;
                LayoutReady?.Invoke();
            });
            Mark = (preview,edit) =>
            {
                float a = preview.CursorX(edit.Start), b = edit.Selected ? preview.CursorX(edit.End) : a;
                highlight.style.left = rect.x*scale+a;
                highlight.style.width = Mathf.Max(0,b-a);
                caret.style.left = rect.x*scale + (edit.Caret == edit.Start ? a : b) + preview.CaretGap(edit.Caret);
                float left = preview.CursorX(edit.UnderlineStart);
                line.style.left = rect.x*scale + left;
                line.style.top = rect.center.y + size*.58f;
                line.style.width = Mathf.Max(0,preview.CursorX(edit.UnderlineStart+edit.UnderlineLength)-left);
            };
        }
        return new Visual(c => style.color = c, s => label.text = s);
    }

    internal override void Attach(SwipeTrail trail)
    {
        var overlay = Place(new VisualElement(),new Rect(0,0,Panel.Width,Panel.Height));
        overlay.generateVisualContent += trail.Draw;
        trail.Redraw = overlay.MarkDirtyRepaint;
    }

    public override void Dispose()
    {
        if (root) { root.SetActive(false); Object.Destroy(root); }
        if (settings) Object.Destroy(settings);
        if (styleSheet) Object.Destroy(styleSheet);
    }
}
