using System;
using ABI_RC.Core;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.Player;
using ABI_RC.Core.Savior;
using ABI_RC.Systems.PersonalPen;
using ABI_RC.Systems.PlayerColors;
using HarmonyLib;
using UnityEngine;

namespace Astro.SuperPersonalPen
{
    /// <summary>
    /// VR: while you hold the pen, a colour palette floats above your other hand. Dip the pen tip into it to change
    /// the pen colour or thickness (the same as the game's pen settings, so everyone sees it).
    ///
    /// Layout (UV, y up):
    ///   top left   hue (left to right) by brightness (dark at the bottom, pastel at the top) spectrum
    ///   top right  thickness bar (thin at the bottom, thick at the top), with a marker at the current thickness
    ///   middle     greys (black to white), the eyedropper (pick a colour from anything you can see, see
    ///              PenEyedropper.cs), a rainbow swatch (rainbow strokes) and your player colour swatch (go back to
    ///              the game's default of following your player colour)
    ///   bottom     brushes: pen, spray, calligraphy, dashed (see PenBrushes.cs), with a marker over the current one
    ///
    /// Rainbow strokes: every point of a pen stroke stores the trail colour at the moment it was drawn, so cycling the
    /// trail colour while drawing gives a rainbow stroke that other players see too, without extra network messages.
    ///
    /// The palette is a few flat meshes with no colliders, so it never gets in the way of rays or grabbing. It always
    /// faces your head. Everything is created in code; nothing is loaded from asset bundles.
    /// </summary>
    internal static class PenPalette
    {
        internal const string RainbowValue = "rainbow";

        // Layout, in palette UV.
        private const float Aspect = 1.2f;           // the palette is this many times taller than it is wide
        private const float BrushTop = 0.11f;        // brush row: 0 .. BrushTop
        private const float StripBottom = 0.135f;    // greys / rainbow / player colour strip
        private const float StripTop = 0.245f;
        private const float MainBottom = 0.27f;      // spectrum and thickness bar start here
        private const float SpectrumRight = 0.84f;
        private const float ThickLeft = 0.88f;
        private static readonly Brush[] Brushes = { Brush.Pen, Brush.Spray, Brush.Calligraphy, Brush.Dashed };
        private const float GreyRight = 0.4f;
        private const float EyeLeft = 0.44f, EyeRight = 0.56f;
        private const float RainbowLeft = 0.6f, RainbowRight = 0.76f;
        private const float SwatchLeft = 0.8f;

        private const float DipDepth = 0.025f;       // metres (at scale 1) in front of / behind the palette that count
        private const float ApplyInterval = 0.1f;    // seconds between changes while dragging
        private const float Padding = 0.024f;
        private const int TextureSize = 384;

        private enum Area { None, Colour, Thickness, Rainbow, PlayerColour, Brush, Eyedropper }

        private static GameObject _root;
        private static Transform _palette;
        private static Material _frameMat;
        private static Material _swatchMat;
        private static Material _eyePreviewMat;
        private static GameObject _eyePreview;
        private static Transform _thickMarker;
        private static Transform _brushMarker;
        private static Transform _cursor;
        private static bool _failed;
        private static bool _errorLogged;

        private static bool _inside;
        private static Area _insideArea;
        private static int _insideCell = -1;
        private static float _lastApply;
        private static Color? _pendingColour;
        private static float? _pendingThickness;
        private static Color _lastApplied;
        private static float _lastThickness = -1f;

        private static float _rainbowHue;
        private static Vector3? _rainbowLastTip;

        internal static void Init()
        {
            Settings.Palette.OnEntryValueChanged.Subscribe((a, b) => SyncPlayerColourFlag());
            Settings.PaletteColor.OnEntryValueChanged.Subscribe((a, b) => SyncPlayerColourFlag());
            SyncPlayerColourFlag();
        }

        private static bool Rainbow => Settings.Palette.Value
                                       && string.Equals(Settings.PaletteColor.Value, RainbowValue, StringComparison.OrdinalIgnoreCase);

        // The game normally keeps the pen in your player colour (on spawn and whenever the player colour changes).
        // Once you've picked a colour (or rainbow) from the palette that would undo it, so that is turned off until you
        // pick the player colour swatch, clear PaletteColor, or turn the palette off.
        private static void SyncPlayerColourFlag()
        {
            PenManager.UsePlayerColorCauseColorPickerWeird = !(Settings.Palette.Value && (Rainbow || TryGetChosen(out _)));
        }

        internal static bool TryGetChosen(out Color colour)
        {
            colour = default;
            string hex = Settings.PaletteColor.Value;
            if (string.IsNullOrEmpty(hex) || hex.Equals(RainbowValue, StringComparison.OrdinalIgnoreCase)) return false;
            if (!hex.StartsWith("#")) hex = "#" + hex;
            return ColorUtility.TryParseHtmlString(hex, out colour);
        }

        // Re-applies the chosen colour whenever the pen is spawned (the pen model starts out uncoloured).
        internal static void OnPenSpawned()
        {
            if (!Settings.Palette.Value) return;
            if (TryGetChosen(out Color c)) PenManager.Instance.SetColor(c);
            else if (Rainbow && PenManager.Instance.LocalPen is PenController pen) ApplyRainbowColour(pen);
        }

        internal static void Update()
        {
            try
            {
                TickRainbow();
                Tick();
            }
            catch (Exception e)
            {
                Hide();
                if (_errorLogged) return;
                _errorLogged = true;
                SuperPersonalPenMod.Log.Error("Pen palette failed (logged once): " + e);
            }
        }

        // Rainbow strokes: while drawing, the hue moves along with the pen tip, so the stripes are evenly spaced
        // however fast you draw.
        private static void TickRainbow()
        {
            PenController pen = PenManager.Instance?.LocalPen;
            if (!Rainbow || pen == null || !pen.IsDrawing || PlayerSetup.Instance == null)
            {
                _rainbowLastTip = null;
                return;
            }
            Vector3 tip = pen.PenPointPosition;
            if (_rainbowLastTip.HasValue)
            {
                float cycle = Mathf.Clamp(Settings.RainbowLength.Value, 0.05f, 5f) * PlayerSetup.Instance.GetPlaySpaceScale();
                _rainbowHue = Mathf.Repeat(_rainbowHue + Vector3.Distance(tip, _rainbowLastTip.Value) / cycle, 1f);
            }
            _rainbowLastTip = tip;
            ApplyRainbowColour(pen);
        }

        // The first point can be recorded before TickRainbow runs, so prime the trail on selection and spawn too.
        private static void ApplyRainbowColour(PenController pen)
        {
            Color c = Color.HSVToRGB(_rainbowHue, 1f, 1f);
            PenTrailManager.Instance.GetOrCreateLocalPenTrail().TrailBuffer.TrailColor = c;
            pen.SetModelColor(c);   // local only; the strokes themselves carry their colour to everyone
        }

        private static void Tick()
        {
            PenController pen = PenManager.Instance?.LocalPen;
            ControllerRay penRay = pen != null ? pen.Pickup.ControllerRay : null;
            if (!Settings.Palette.Value || _failed || MetaPort.Instance == null || !MetaPort.Instance.isUsingVr
                || pen == null || !pen.Pickup.IsGrabbedByMe || penRay == null || PenManager.UsePenAsUnityUiStylus
                || PlayerSetup.Instance == null)
            {
                Hide();
                return;
            }

            ControllerRay other = OtherHand(penRay);
            Transform anchor = other == null ? null : (other.controllerTransform != null ? other.controllerTransform : other.transform);
            if (anchor == null) { Hide(); return; }

            if (_root == null && !Build()) return;
            _root.SetActive(true);

            // Place it above the other hand, facing your head.
            PlayerSetup player = PlayerSetup.Instance;
            float scale = player.GetPlaySpaceScale();
            Vector3 up = player.transform.up;
            Vector3 flatForward = Vector3.ProjectOnPlane(anchor.forward, up);
            if (flatForward.sqrMagnitude < 1e-4f) flatForward = Vector3.ProjectOnPlane(player.activeCam.transform.forward, up);
            Vector3 centre = anchor.position
                             + up * (Mathf.Clamp(Settings.PaletteHeight.Value, 0f, 0.4f) * scale)
                             + flatForward.normalized * (Mathf.Clamp(Settings.PaletteForward.Value, -0.2f, 0.3f) * scale);
            Vector3 look = centre - player.activeCam.transform.position;
            if (look.sqrMagnitude < 1e-6f) look = flatForward;
            float size = Mathf.Clamp(Settings.PaletteSize.Value, 0.05f, 0.4f) * scale;
            _palette.SetPositionAndRotation(centre, Quaternion.LookRotation(look, up));
            _palette.localScale = new Vector3(size, size * Aspect, size);

            TrailBuffer trail = PenTrailManager.Instance.GetOrCreateLocalPenTrail().TrailBuffer;
            PenEyedropper.Tick(pen, _root);
            _frameMat.color = PenEyedropper.Armed ? (PenEyedropper.Preview ?? Accent)
                : Rainbow ? Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.25f, 1f), 1f, 1f) : trail.TrailColor;
            bool showPreview = PenEyedropper.Armed && PenEyedropper.Preview.HasValue;
            if (_eyePreview.activeSelf != showPreview) _eyePreview.SetActive(showPreview);
            // The beam, bead and crosshair use one material so the release always picks the colour they show.
            if (PenEyedropper.Armed) _eyePreviewMat.color = PenEyedropper.Preview ?? Accent;
            _swatchMat.color = PlayerColorsManager.CurrentColors.EmissionColor;
            float t = trail.ThicknessNormalized;
            _thickMarker.localPosition = new Vector3((ThickLeft + 1f) * 0.5f - 0.5f, MainBottom + (1f - MainBottom) * t - 0.5f, -0.004f);
            int brush = Array.IndexOf(Brushes, PenBrushes.Current);
            _brushMarker.localPosition = new Vector3((Math.Max(brush, 0) + 0.5f) / Brushes.Length - 0.5f, BrushTop * 0.5f - 0.5f, -0.004f);

            Dip(pen, size);
        }

        private static void Dip(PenController pen, float size)
        {
            Vector3 tip = PenEyedropper.Armed ? PenEyedropper.Tip.position : pen.PenPointPosition;
            Vector3 local = _palette.InverseTransformPoint(tip);   // palette units: -0.5 .. 0.5
            float depth = DipDepth * PlayerSetup.Instance.GetPlaySpaceScale() / size;
            bool inside = !pen.IsDrawing && Mathf.Abs(local.x) <= 0.5f && Mathf.Abs(local.y) <= 0.5f && Mathf.Abs(local.z) <= depth;
            if (!inside) { Leave(); return; }

            float u = local.x + 0.5f, v = local.y + 0.5f;
            Area area = AreaAt(u, v);
            int cell = area == Area.Brush ? Mathf.Clamp((int)(u * Brushes.Length), 0, Brushes.Length - 1) : -1;
            bool entered = !_inside || area != _insideArea || cell != _insideCell;
            if (!_inside) PenActions.Buzz(0.05f, 0.4f);
            if (entered) FlushPending();
            _cursor.gameObject.SetActive(area == Area.Colour);
            if (area == Area.Colour) _cursor.localPosition = new Vector3(local.x, local.y, -0.008f);
            _inside = true;
            _insideArea = area;
            _insideCell = cell;
            if (entered && PenEyedropper.Armed && area != Area.Eyedropper && area != Area.None) PenEyedropper.Disarm();

            switch (area)
            {
                case Area.Colour:
                {
                    Color c = Sample(u, v) ?? _lastApplied;
                    if (!Rainbow && Distance(c, _lastApplied) < 0.004f) { _pendingColour = null; return; }
                    if (Time.unscaledTime - _lastApply >= ApplyInterval) ApplyColour(c);
                    else _pendingColour = c;
                    return;
                }
                case Area.Thickness:
                {
                    float t = Mathf.Clamp01((v - MainBottom) / (1f - MainBottom));
                    if (Mathf.Abs(t - _lastThickness) < 0.01f) { _pendingThickness = null; return; }
                    if (Time.unscaledTime - _lastApply >= ApplyInterval) ApplyThickness(t);
                    else _pendingThickness = t;
                    return;
                }
                case Area.Rainbow:
                    if (entered && !Rainbow)
                    {
                        Settings.PaletteColor.Value = RainbowValue;
                        ApplyRainbowColour(pen);
                        PenActions.Buzz(0.1f, 0.6f);
                    }
                    return;
                case Area.PlayerColour:
                    if (entered) UsePlayerColour();
                    return;
                case Area.Eyedropper:
                    if (entered) PenEyedropper.Toggle(pen);
                    return;
                case Area.Brush:
                    if (entered && PenBrushes.Current != Brushes[cell])
                    {
                        PenBrushes.Current = Brushes[cell];
                        PenActions.Buzz(0.1f, 0.6f);
                    }
                    return;
            }
        }

        private static void Leave()
        {
            FlushPending();
            if (_inside && _cursor != null) _cursor.gameObject.SetActive(false);
            _inside = false;
            _insideArea = Area.None;
            _insideCell = -1;
        }

        private static void FlushPending()
        {
            if (_pendingColour.HasValue) ApplyColour(_pendingColour.Value);
            if (_pendingThickness.HasValue) ApplyThickness(_pendingThickness.Value);
            _pendingColour = null;
            _pendingThickness = null;
        }

        // A colour from the eyedropper.
        internal static void ApplyPicked(Color c) => ApplyColour(c);

        private static void ApplyColour(Color c)
        {
            _lastApply = Time.unscaledTime;
            _lastApplied = c;
            _pendingColour = null;
            Settings.PaletteColor.Value = "#" + ColorUtility.ToHtmlStringRGB(c);   // also turns the player colour flag off
            PenManager.Instance.SetColor(c);
            PenActions.Buzz(0.02f, 0.2f);
        }

        private static void ApplyThickness(float t)
        {
            _lastApply = Time.unscaledTime;
            _lastThickness = t;
            _pendingThickness = null;
            PenManager.Instance.SetThicknessNormalized(t);
            PenActions.Buzz(0.02f, 0.2f);
        }

        private static void UsePlayerColour()
        {
            Settings.PaletteColor.Value = "";   // the game goes back to following your player colour
            _lastApplied = PlayerColorsManager.CurrentColors.EmissionColor;
            PenManager.Instance.SetColor(_lastApplied);
            PenActions.Buzz(0.1f, 0.6f);
        }

        private static float Distance(Color a, Color b) =>
            (a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b);

        private static Area AreaAt(float u, float v)
        {
            if (v >= MainBottom)
            {
                if (u <= SpectrumRight) return Area.Colour;
                if (u >= ThickLeft) return Area.Thickness;
                return Area.None;
            }
            if (v <= BrushTop) return Area.Brush;
            if (v >= StripBottom && v <= StripTop)
            {
                if (u <= GreyRight) return Area.Colour;
                if (u >= EyeLeft && u <= EyeRight) return Area.Eyedropper;
                if (u >= RainbowLeft && u <= RainbowRight) return Area.Rainbow;
                if (u >= SwatchLeft) return Area.PlayerColour;
            }
            return Area.None;
        }

        // The pickable colour at a palette UV (spectrum or greys), or null elsewhere.
        private static Color? Sample(float u, float v)
        {
            u = Mathf.Clamp01(u);
            v = Mathf.Clamp01(v);
            if (v >= MainBottom && u <= SpectrumRight)
            {
                float t = (v - MainBottom) / (1f - MainBottom);   // 0 = bottom (dark), 1 = top (pastel)
                Color pure = Color.HSVToRGB(u / SpectrumRight * 0.999f, 1f, 1f);
                Color c = t >= 0.5f ? Color.Lerp(pure, Color.white, (t - 0.5f) * 2f * 0.85f) : Color.Lerp(pure * 0.12f, pure, t * 2f);
                c.a = 1f;
                return c;
            }
            if (v >= StripBottom && v <= StripTop && u <= GreyRight)
            {
                float g = u / GreyRight;
                return new Color(g, g, g, 1f);
            }
            return null;
        }

        // Distances are in palette widths so the rounded corners stay circular on the taller panel.
        private static readonly Color Panel = new Color32(17, 21, 35, 255);
        private static readonly Color Ink = new Color32(239, 246, 255, 255);
        private static readonly Color Accent = new Color32(255, 93, 162, 255);

        private static Color Paint(float u, float v)
        {
            if (u < 0f || u > 1f || v < 0f || v > 1f) return Panel;
            Area area = AreaAt(u, v);
            if (area == Area.None) return Panel;

            float left = 0f, right = 1f, bottom = StripBottom, top = StripTop;
            int cell = 0;
            switch (area)
            {
                case Area.Colour:
                    if (v >= MainBottom) { right = SpectrumRight; bottom = MainBottom; top = 1f; }
                    else right = GreyRight;
                    break;
                case Area.Thickness:
                    left = ThickLeft; bottom = MainBottom; top = 1f;
                    break;
                case Area.Eyedropper: left = EyeLeft; right = EyeRight; break;
                case Area.Rainbow: left = RainbowLeft; right = RainbowRight; break;
                case Area.PlayerColour: left = SwatchLeft; break;
                case Area.Brush:
                    cell = Mathf.Min((int)(u * Brushes.Length), Brushes.Length - 1);
                    left = (float)cell / Brushes.Length + 0.009f;
                    right = (cell + 1f) / Brushes.Length - 0.009f;
                    bottom = 0f; top = BrushTop;
                    break;
            }

            float x = u - (left + right) * 0.5f;
            float y = (v - (top + bottom) * 0.5f) * Aspect;
            float t = (v - bottom) / (top - bottom);
            const float radius = 0.032f;
            float dx = Mathf.Max(0f, Mathf.Abs(x) - (right - left) * 0.5f + radius);
            float dy = Mathf.Max(0f, Mathf.Abs(y) - (top - bottom) * Aspect * 0.5f + radius);
            if (dx * dx + dy * dy > radius * radius) return Panel;

            if (area == Area.Colour) return Sample(u, v).Value;
            if (area == Area.Rainbow)
                return Color.HSVToRGB(Mathf.Repeat((u - left) / (right - left) - t * 0.38f, 1f), 0.82f, 1f);

            Color tile = Color.Lerp(new Color32(36, 44, 65, 255), new Color32(56, 68, 94, 255), t);
            switch (area)
            {
                case Area.Thickness:
                    if (t > 0.035f && t < 0.965f && Mathf.Abs(x) < 0.006f + t * 0.036f)
                        return Ink;
                    // Graduations on each side of the wedge.
                    if (Mathf.Abs(x) > 0.046f && Mathf.Abs(t * 10f - Mathf.Round(t * 10f)) < 0.035f)
                        return Color.Lerp(tile, Ink, 0.55f);
                    break;
                case Area.Eyedropper:
                    float r = Mathf.Sqrt(x * x + y * y);
                    if (r < 0.009f || (r > 0.027f && r < 0.035f) ||
                        (r > 0.023f && r < 0.049f && Mathf.Min(Mathf.Abs(x), Mathf.Abs(y)) < 0.005f))
                        return Ink;
                    break;
                case Area.PlayerColour:
                    // A small person next to the live player-colour chip.
                    x += 0.055f;
                    if (x * x + (y - 0.019f) * (y - 0.019f) < 0.018f * 0.018f ||
                        (y < -0.004f && y > -0.032f && x * x + (y + 0.035f) * (y + 0.035f) < 0.031f * 0.031f))
                        return Ink;
                    if ((x - 0.09f) * (x - 0.09f) + y * y < 0.049f * 0.049f) return Ink;
                    break;
                case Area.Brush:
                    if (BrushIcon(Brushes[cell], x, y)) return Ink;
                    break;
            }
            return tile;
        }

        // Stroke samples, centred in the brush buttons.
        private static bool BrushIcon(Brush brush, float x, float y)
        {
            switch (brush)
            {
                case Brush.Pen:
                    float end = Mathf.Max(0f, Mathf.Abs(x) - 0.068f);
                    return end * end + y * y < 0.014f * 0.014f;
                case Brush.Spray:
                    // A staggered field of dots that gets finer towards the edges.
                    float row = Mathf.Round(y / 0.022f);
                    float column = Mathf.Round(x / 0.024f - row * 0.5f) + row * 0.5f;
                    float size = 0.011f - 0.0008f * (column * column + 2f * row * row);
                    x -= column * 0.024f;
                    y -= row * 0.022f;
                    return size > 0.003f && x * x + y * y < size * size;
                case Brush.Calligraphy:
                    float phase = x * Mathf.PI / 0.082f;
                    return Mathf.Abs(x) < 0.082f &&
                           Mathf.Abs(y + 0.027f * Mathf.Sin(phase)) < 0.012f + 0.007f * Mathf.Cos(phase);
                case Brush.Dashed:
                    return Mathf.Abs(y) < 0.011f && Mathf.Abs(x) < 0.081f &&
                           Mathf.Abs(x - Mathf.Round(x / 0.06f) * 0.06f) < 0.021f;
                default: return false;
            }
        }


        private static ControllerRay OtherHand(ControllerRay penRay)
        {
            if (penRay.otherRay != null) return penRay.otherRay;
            CVR_MenuManager menu = CVR_MenuManager.Instance;
            if (menu == null) return null;
            return penRay.hand == CVRHand.Left ? menu.rightVrControllerRay : menu.leftVrControllerRay;
        }

        private static void Hide()
        {
            if (_root != null && _root.activeSelf) _root.SetActive(false);
            if (PenEyedropper.Armed) PenEyedropper.Disarm();
            Leave();
        }

        private static bool Build()
        {
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default") ?? Shader.Find("Unlit/Texture");
            if (shader == null)
            {
                _failed = true;
                SuperPersonalPenMod.Log.Error("Pen palette: no usable shader found, so the palette is off.");
                return false;
            }

            float width = 1f + 2f * Padding, height = Aspect + 2f * Padding;
            int texHeight = Mathf.RoundToInt(TextureSize * height / width);
            var tex = new Texture2D(TextureSize, texHeight, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "SuperPersonalPen.Palette"
            };
            var pixels = new Color[TextureSize * texHeight];
            for (int y = 0; y < texHeight; y++)
            for (int x = 0; x < TextureSize; x++)
                pixels[y * TextureSize + x] = Paint((x + 0.5f) / TextureSize * width - Padding,
                    ((y + 0.5f) / texHeight * height - Padding) / Aspect);
            tex.SetPixels(pixels);
            tex.Apply(false, true);

            _root = new GameObject("SuperPersonalPen.Palette");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _root.SetActive(false);
            _palette = _root.transform;

            Material Solid(Color colour) => new Material(shader) { mainTexture = Texture2D.whiteTexture, color = colour };
            // Use opaque depth-tested geometry for the pen so its beam, bead and rings occlude each
            // other correctly in stereo. Some game builds only include the palette's fallback shader.
            Shader guideShader = Shader.Find("Unlit/Color");
            Material GuideMaterial(Color colour) => guideShader != null && guideShader.isSupported
                ? new Material(guideShader) { color = colour } : Solid(colour);
            _frameMat = Solid(Color.white);
            Layer("Current colour", Rounded(1.08f, Aspect + 0.08f, 0.072f), _frameMat, new Vector3(0f, 0f, 0.004f), -1);
            Layer("Colours", Rounded(1f + 2f * Padding, Aspect + 2f * Padding, 0.056f),
                new Material(shader) { mainTexture = tex, color = Color.white }, Vector3.zero, 0);

            float stripY = (StripBottom + StripTop) * 0.5f - 0.5f;
            _swatchMat = Solid(Color.white);
            Layer("Player colour", Rounded(0.084f, 0.084f, 0.042f), _swatchMat,
                new Vector3((SwatchLeft + 1f) * 0.5f - 0.5f + 0.035f, stripY, -0.004f), 1);
            _eyePreviewMat = GuideMaterial(Color.white);
            _eyePreview = Layer("Eyedropper preview", Rounded(0.046f, 0.046f, 0.023f), _eyePreviewMat,
                new Vector3((EyeLeft + EyeRight) * 0.5f - 0.5f, stripY, -0.004f), 1).gameObject;
            _eyePreview.SetActive(false);

            var pink = Solid(Accent);
            var dark = Solid(Panel);
            _thickMarker = Layer("Thickness marker", Rounded(0.15f, 0.04f, 0.02f), dark, Vector3.zero, 1);
            Layer("Slider", Rounded(0.134f, 0.024f, 0.012f), pink, new Vector3(0f, 0f, -0.001f), 2)
                .SetParent(_thickMarker, false);
            _brushMarker = Layer("Brush marker", Rounded(1f / Brushes.Length - 0.018f, BrushTop * Aspect, 0.032f, 0.011f),
                pink, Vector3.zero, 2);
            _cursor = Layer("Colour cursor", Rounded(0.092f, 0.092f, 0.046f, 0.021f), dark, Vector3.zero, 3);
            Layer("Cursor rim", Rounded(0.08f, 0.08f, 0.04f, 0.01f), Solid(Ink), new Vector3(0f, 0f, -0.001f), 4)
                .SetParent(_cursor, false);
            _cursor.gameObject.SetActive(false);
            PenAimGuide.Prepare(GuideMaterial(Panel), GuideMaterial(Ink), _eyePreviewMat);
            return true;
        }

        private static Transform Layer(string name, Mesh mesh, Material mat, Vector3 pos, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_palette, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.sortingOrder = order;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        // A rounded rectangle or hollow outline. Build once in palette widths, correcting for the root's Y scale.
        private static Mesh Rounded(float width, float height, float radius, float outline = 0f)
        {
            const int steps = 8;
            const int count = 4 * (steps + 1);
            var vertices = new Vector3[count * 2];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[count * 6];
            for (int i = 0; i < count; i++)
            {
                int corner = i / (steps + 1);
                float angle = (corner + i % (steps + 1) / (float)steps) * Mathf.PI * 0.5f;
                float cx = (corner == 0 || corner == 3 ? 1f : -1f) * (width * 0.5f - radius);
                float cy = (corner < 2 ? 1f : -1f) * (height * 0.5f - radius);
                for (int j = 0; j < 2; j++)
                {
                    float r = radius - j * outline;
                    float x = cx + r * Mathf.Cos(angle), y = cy + r * Mathf.Sin(angle);
                    if (j == 1 && outline == 0f) x = y = 0f;
                    vertices[2 * i + j] = new Vector3(x, y / Aspect);
                    uv[2 * i + j] = new Vector2(x / width + 0.5f, y / height + 0.5f);
                }
                int a = 2 * i, b = 2 * ((i + 1) % count);
                int k = 6 * i;
                triangles[k] = a; triangles[k + 1] = a + 1; triangles[k + 2] = b;
                triangles[k + 3] = b; triangles[k + 4] = a + 1; triangles[k + 5] = b + 1;
            }
            return new Mesh { name = "SuperPersonalPen.Panel", vertices = vertices, uv = uv, triangles = triangles };
        }

    }

    [HarmonyPatch(typeof(PenManager), nameof(PenManager.SpawnPersonalPen))]
    internal static class PaletteSpawnPatch
    {
        private static void Postfix()
        {
            try { PenPalette.OnPenSpawned(); }
            catch (Exception e) { SuperPersonalPenMod.Log.Error("Pen palette colour on spawn failed: " + e); }
        }
    }
}
