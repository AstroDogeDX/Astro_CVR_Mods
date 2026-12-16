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
    /// The palette is a few plain quads with no colliders, so it never gets in the way of rays or grabbing. It always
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
        private const int TextureSize = 128;

        private enum Area { None, Colour, Thickness, Rainbow, PlayerColour, Brush, Eyedropper }

        private static GameObject _root;
        private static Transform _palette;
        private static Material _frameMat;
        private static Material _swatchMat;
        private static Material _eyePreviewMat;
        private static GameObject _eyePreview;
        private static Transform _thickMarker;
        private static Transform _brushMarker;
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
            _frameMat.color = PenEyedropper.Armed ? (PenEyedropper.Preview ?? Color.black)
                : Rainbow ? Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.25f, 1f), 1f, 1f) : trail.TrailColor;
            bool showPreview = PenEyedropper.Armed && PenEyedropper.Preview.HasValue;
            if (_eyePreview.activeSelf != showPreview) _eyePreview.SetActive(showPreview);
            if (showPreview) _eyePreviewMat.color = PenEyedropper.Preview.Value;
            _swatchMat.color = PlayerColorsManager.CurrentColors.EmissionColor;
            float t = trail.ThicknessNormalized;
            _thickMarker.localPosition = new Vector3((ThickLeft + 1f) * 0.5f - 0.5f, MainBottom + (1f - MainBottom) * t - 0.5f, -0.004f);
            int brush = Array.IndexOf(Brushes, PenBrushes.Current);
            _brushMarker.localPosition = new Vector3((Math.Max(brush, 0) + 0.5f) / Brushes.Length - 0.5f, (BrushTop + StripBottom) * 0.5f - 0.5f, -0.004f);

            Dip(pen, size);
            PenEyedropper.Tick(pen, _root);
        }

        private static void Dip(PenController pen, float size)
        {
            Vector3 local = _palette.InverseTransformPoint(pen.PenPointPosition);   // palette units: -0.5 .. 0.5
            float depth = DipDepth * PlayerSetup.Instance.GetPlaySpaceScale() / size;
            bool inside = !pen.IsDrawing && Mathf.Abs(local.x) <= 0.5f && Mathf.Abs(local.y) <= 0.5f && Mathf.Abs(local.z) <= depth;
            if (!inside) { Leave(); return; }

            float u = local.x + 0.5f, v = local.y + 0.5f;
            Area area = AreaAt(u, v);
            int cell = area == Area.Brush ? Mathf.Clamp((int)(u * Brushes.Length), 0, Brushes.Length - 1) : -1;
            bool entered = !_inside || area != _insideArea || cell != _insideCell;
            if (!_inside) PenActions.Buzz(0.05f, 0.4f);
            if (entered) FlushPending();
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
                    if (entered) PenEyedropper.Toggle();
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

        // What the palette texture shows at a UV.
        private static Color Paint(float u, float v)
        {
            Color gap = new Color(0.08f, 0.08f, 0.08f, 1f);
            Color? pick = Sample(u, v);
            if (pick.HasValue) return pick.Value;
            switch (AreaAt(u, v))
            {
                case Area.Thickness:
                {
                    // A white wedge: thin at the bottom, thick at the top.
                    float t = (v - MainBottom) / (1f - MainBottom);
                    float half = (1f - ThickLeft) * 0.5f;
                    float off = Mathf.Abs(u - (ThickLeft + half)) / half;
                    return off <= 0.12f + 0.88f * t ? new Color(0.9f, 0.9f, 0.9f, 1f) : gap;
                }
                case Area.Rainbow:
                {
                    // Diagonal rainbow stripes.
                    float h = Mathf.Repeat((u - RainbowLeft) / (RainbowRight - RainbowLeft) + (v - StripBottom) / (StripTop - StripBottom) * 0.5f, 1f);
                    return Color.HSVToRGB(h, 0.9f, 1f);
                }
                case Area.Brush:
                    return BrushIcon(u, v);
                case Area.Eyedropper:
                {
                    // A crosshair: ring and centre dot.
                    float half = (EyeRight - EyeLeft) * 0.5f;
                    float x = (u - (EyeLeft + half)) / half;
                    float y = (v - (StripBottom + StripTop) * 0.5f) * Aspect / half;
                    float r = Mathf.Sqrt(x * x + y * y);
                    bool ink = (r > 0.5f && r < 0.68f) || r < 0.16f || (r < 0.9f && r > 0.68f && (Mathf.Abs(x) < 0.07f || Mathf.Abs(y) < 0.07f));
                    return ink ? new Color(0.92f, 0.92f, 0.92f, 1f) : new Color(0.16f, 0.16f, 0.16f, 1f);
                }
                default:
                    return gap;
            }
        }

        // Little pictures of each brush, drawn into the brush row.
        private static Color BrushIcon(float u, float v)
        {
            int cell = Mathf.Clamp((int)(u * Brushes.Length), 0, Brushes.Length - 1);
            float cu = u * Brushes.Length - cell;          // 0..1 across the cell
            float cv = v / BrushTop;                         // 0..1 up the cell
            Color bg = new Color(0.16f, 0.16f, 0.16f, 1f), ink = new Color(0.92f, 0.92f, 0.92f, 1f);
            if (cu < 0.06f || cu > 0.94f) return new Color(0.08f, 0.08f, 0.08f, 1f);   // gap between cells
            if (cu < 0.15f || cu > 0.85f) return bg;
            // Cells are short and wide, so measure heights in cell widths to keep shapes round.
            float y = (cv - 0.5f) * BrushTop * Aspect * Brushes.Length;
            switch (Brushes[cell])
            {
                case Brush.Pen:
                    return Mathf.Abs(y) < 0.07f ? ink : bg;
                case Brush.Spray:
                {
                    float d = new Vector2(cu - 0.5f, y).magnitude;
                    if (d > 0.3f) return bg;
                    float hash = Mathf.Repeat(Mathf.Sin(Mathf.Floor(u * 512f) * 12.9898f + Mathf.Floor(v * 512f) * 78.233f) * 43758.547f, 1f);
                    return hash < 0.6f * (1f - d / 0.3f) ? ink : bg;
                }
                case Brush.Calligraphy:
                {
                    float x = (cu - 0.15f) / 0.7f;
                    float wave = 0.18f * Mathf.Sin(x * Mathf.PI * 2f);
                    float slope = Mathf.Cos(x * Mathf.PI * 2f);    // rising = along the nib (thin), falling = across it (thick)
                    float half = 0.015f + 0.06f * Mathf.Clamp01(0.5f - 0.5f * slope);
                    return Mathf.Abs(y - wave) < half ? ink : bg;
                }
                case Brush.Dashed:
                    return Mathf.Abs(y) < 0.05f && Mathf.Repeat((cu - 0.15f) / 0.7f * 3.5f, 1f) < 0.6f ? ink : bg;
            }
            return bg;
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

            int texHeight = Mathf.RoundToInt(TextureSize * Aspect);
            var tex = new Texture2D(TextureSize, texHeight, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "SuperPersonalPen.Palette"
            };
            var pixels = new Color[TextureSize * texHeight];
            for (int y = 0; y < texHeight; y++)
            for (int x = 0; x < TextureSize; x++)
                pixels[y * TextureSize + x] = Paint((x + 0.5f) / TextureSize, (y + 0.5f) / texHeight);
            tex.SetPixels(pixels);
            tex.Apply(false, true);

            _root = new GameObject("SuperPersonalPen.Palette");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _root.SetActive(false);
            _palette = _root.transform;

            Mesh quad = QuadMesh();
            Quad("Colours", quad, new Material(shader) { mainTexture = tex, color = Color.white }, Vector3.zero, Vector3.one, 0);
            _frameMat = new Material(shader) { mainTexture = Texture2D.whiteTexture, color = Color.white };
            Quad("Current colour", quad, _frameMat, new Vector3(0f, 0f, 0.004f), new Vector3(1.08f, 1f + 0.08f / Aspect, 1f), -1);
            _swatchMat = new Material(shader) { mainTexture = Texture2D.whiteTexture, color = Color.white };
            Vector3 swatchCentre = new Vector3((SwatchLeft + 1f) * 0.5f - 0.5f, (StripBottom + StripTop) * 0.5f - 0.5f, -0.004f);
            Quad("Player colour", quad, _swatchMat, swatchCentre, new Vector3(1f - SwatchLeft, StripTop - StripBottom, 1f), 1);
            _eyePreviewMat = new Material(shader) { mainTexture = Texture2D.whiteTexture, color = Color.white };
            Vector3 eyeCentre = new Vector3((EyeLeft + EyeRight) * 0.5f - 0.5f, (StripBottom + StripTop) * 0.5f - 0.5f, -0.004f);
            _eyePreview = Quad("Eyedropper preview", quad, _eyePreviewMat, eyeCentre, new Vector3(EyeRight - EyeLeft, StripTop - StripBottom, 1f), 1).gameObject;
            _eyePreview.SetActive(false);
            var markerMat = new Material(shader) { mainTexture = Texture2D.whiteTexture, color = new Color(1f, 0.25f, 0.6f, 1f) };
            _thickMarker = Quad("Thickness marker", quad, markerMat, Vector3.zero, new Vector3((1f - ThickLeft) + 0.03f, 0.018f / Aspect, 1f), 2);
            _brushMarker = Quad("Brush marker", quad, markerMat, Vector3.zero, new Vector3(0.7f / Brushes.Length, 0.014f, 1f), 2);
            return true;
        }

        private static Transform Quad(string name, Mesh mesh, Material mat, Vector3 pos, Vector3 scale, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_palette, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.sortingOrder = order;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        // A unit quad (-0.5 .. 0.5) facing both ways, with no collider.
        private static Mesh QuadMesh()
        {
            var m = new Mesh { name = "SuperPersonalPen.Quad" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f), new Vector3(0.5f, -0.5f), new Vector3(0.5f, 0.5f), new Vector3(-0.5f, 0.5f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            return m;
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
