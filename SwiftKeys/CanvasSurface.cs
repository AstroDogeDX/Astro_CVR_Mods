using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Astro.SwiftKeys;

internal sealed class CanvasSurface : Surface
{
    private readonly GameObject root;
    private readonly Texture2D texture;
    private readonly Sprite face;
    private readonly CanvasGroup group;
    internal override float Opacity { set => group.alpha = value; }

    internal CanvasSurface(MeshRenderer mesh, Transform plane, float scale, int height, KeyboardTheme theme) : base(scale,theme)
    {
        root = new GameObject("SwiftKeys", typeof(RectTransform), typeof(Canvas));
        try
        {
            root.layer = mesh.gameObject.layer;
            var canvas = root.GetComponent<Canvas>();
            group = root.AddComponent<CanvasGroup>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingLayerID = mesh.sortingLayerID;
            canvas.sortingOrder = mesh.sortingOrder + 1;
            var rt = (RectTransform)root.transform;
            rt.SetParent(plane, false);
            rt.sizeDelta = new Vector2(Panel.Width * scale, height);
            rt.localScale = new Vector3(1f/Panel.Width, 1f/Panel.Height, .001f);
            // Share one antialiased nine-slice across all key sizes.
            texture = new Texture2D(24,24,TextureFormat.RGBA32,false);
            for (int y = 0; y < 24; y++)
            for (int x = 0; x < 24; x++)
            {
                float dx = Mathf.Max(0, Mathf.Abs(x-11.5f)-3);
                float dy = Mathf.Max(0, Mathf.Abs(y-11.5f)-3);
                texture.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(9-Mathf.Sqrt(dx*dx+dy*dy))));
            }
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.Apply(false);
            face = Sprite.Create(texture,new Rect(0,0,24,24),new Vector2(.5f,.5f),100,0,
                SpriteMeshType.FullRect,new Vector4(11,11,11,11));
        }
        catch { Dispose(); throw; }
    }

    private GameObject Child(Rect rect)
    {
        var go = new GameObject("Key", typeof(RectTransform));
        go.layer = root.layer;
        var rt = (RectTransform)go.transform;
        rt.SetParent(root.transform, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0,1);
        rt.anchoredPosition = new Vector2(rect.x,-rect.y);
        rt.sizeDelta = rect.size;
        return go;
    }

    internal override Visual Box(Rect rect, Color color)
    {
        var image = Child(Expand(rect)).AddComponent<Image>();
        image.raycastTarget = false;
        image.sprite = face;
        image.type = Image.Type.Sliced;
        image.color = color;
        return new Visual(c => image.color = c);
    }

    internal override Visual Label(Rect rect, string value, int size, TextAnchor align, bool draft)
    {
        var text = Child(Expand(rect)).AddComponent<Text>();
        text.raycastTarget = text.supportRichText = false;
        text.font = font;
        text.alignment = align;
        text.resizeTextForBestFit = !draft;
        text.resizeTextMinSize = 14;
        text.resizeTextMaxSize = text.fontSize = size;
        text.text = value;
        if (draft)
        {
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            RectTransform Bar(Color color)
            {
                var bar = Child(new Rect()).AddComponent<Image>();
                bar.raycastTarget = false;
                bar.color = color;
                return bar.rectTransform;
            }
            var highlight = Bar(theme.Selection);
            var caret = Bar(theme.Highlight);
            var line = Bar(theme.Highlight);
            void SetBar(RectTransform bar, float x, float y, float width, float height)
            {
                bar.anchoredPosition = new Vector2(rect.x*scale+x,-y);
                bar.sizeDelta = new Vector2(width,height);
            }
            float Width(string s) => text.cachedTextGeneratorForLayout.GetPreferredWidth(s,
                text.GetGenerationSettings(Vector2.zero))/text.pixelsPerUnit;
            float marker = Width("|");
            Measure = s => Width(s+"|")-marker;
            Mark = (preview,edit) =>
            {
                float a = preview.CursorX(edit.Start), b = edit.Selected ? preview.CursorX(edit.End) : a;
                SetBar(highlight,a,rect.y+6,Mathf.Max(0,b-a),rect.height-12);
                SetBar(caret,(edit.Caret == edit.Start ? a : b)+preview.CaretGap(edit.Caret),rect.y+12,2,rect.height-24);
                float left = preview.CursorX(edit.UnderlineStart);
                SetBar(line,left,rect.center.y+size*.58f,
                    Mathf.Max(0,preview.CursorX(edit.UnderlineStart+edit.UnderlineLength)-left),3);
            };
        }
        return new Visual(c => text.color = c, s => text.text = s);
    }

    internal override void Attach(SwipeTrail trail)
    {
        var overlay = Child(Expand(new Rect(0,0,Panel.Width,Panel.Height)));
        overlay.AddComponent<CanvasRenderer>();
        var graphic = overlay.AddComponent<CanvasTrail>();
        graphic.raycastTarget = false;
        graphic.Trail = trail;
        trail.Redraw = graphic.SetVerticesDirty;
    }

    public override void Dispose()
    {
        if (root) { root.SetActive(false); Object.Destroy(root); }
        if (face) Object.Destroy(face);
        if (texture) Object.Destroy(texture);
    }
}
