using System;
using ABI_RC.Core.Player;
using ABI_RC.Systems.PersonalPen;
using ABI_RC.Systems.PersonalPen.Networking;
using HarmonyLib;
using UnityEngine;

namespace Astro.SuperPersonalPen
{
    internal enum Brush { Pen, Spray, Calligraphy, Dashed }

    /// <summary>
    /// Extra brushes for the personal pen, picked from the palette (or the Brush setting).
    ///
    /// The game's pen trail is a list of points. Each point carries its own colour and thickness (packed into w), and a
    /// zero point ("cut") ends a line. The trail shader draws a line between neighbouring points. Brushes work within
    /// that, through the same trail events the game sends, so other players see them exactly as you do:
    ///  - Pen: the game's normal stroke.
    ///  - Spray: instead of a line, lots of tiny separate dots (two very close points and a cut) scattered around the
    ///    tip, building up while you hold the trigger, like a spray can.
    ///  - Calligraphy: a normal stroke whose thickness changes with direction, like a broad nib held at 45 degrees:
    ///    thick going one diagonal, thin going the other.
    ///  - Dashed: a normal stroke that's cut into dashes as you draw.
    /// The game pushes an undo point when you press the trigger, so undo removes a whole spray burst at once.
    /// </summary>
    internal static class PenBrushes
    {
        private const int MaxDotsPerFrame = 12;

        private static bool _wasDrawing;
        private static float _baseThickness;
        private static Vector3? _lastTip;
        private static float _sprayCarry;
        private static float _dashTravel;
        private static bool _dashOn = true;
        private static float _nibThickness;
        private static bool _errorLogged;

        internal static Brush Current
        {
            get
            {
                string v = Settings.Brush.Value;
                return Enum.TryParse(v, true, out Brush b) ? b : Brush.Pen;
            }
            set => Settings.Brush.Value = value.ToString();
        }

        // Asked by the HandleDraw patch: should the game add its normal stroke point this frame?
        internal static bool AllowGameStroke
        {
            get
            {
                switch (Current)
                {
                    case Brush.Spray: return false;
                    case Brush.Dashed: return _dashOn;
                    default: return true;
                }
            }
        }

        internal static void Update()
        {
            try { Tick(); }
            catch (Exception e)
            {
                if (_errorLogged) return;
                _errorLogged = true;
                SuperPersonalPenMod.Log.Error("Pen brush failed (logged once): " + e);
            }
        }

        private static void Tick()
        {
            PenController pen = PenManager.Instance?.LocalPen;
            PenTrailManager trails = PenTrailManager.Instance;
            bool drawing = pen != null && trails != null && pen.IsDrawing && pen.CurrentPenMode == PenController.PenMode.Drawing
                           && !PenManager.UsePenAsUnityUiStylus && PlayerSetup.Instance != null;
            TrailBuffer trail = trails?.GetOrCreateLocalPenTrail().TrailBuffer;

            if (drawing && !_wasDrawing) StrokeStart(trail);
            if (!drawing && _wasDrawing) StrokeEnd(trail);
            _wasDrawing = drawing;
            if (!drawing) return;

            Vector3 tip = pen.PenPointPosition;
            float scale = PlayerSetup.Instance.GetPlaySpaceScale();
            Vector3 moved = _lastTip.HasValue ? tip - _lastTip.Value : Vector3.zero;
            _lastTip = tip;

            switch (Current)
            {
                case Brush.Spray: Spray(trails, trail, tip, scale); break;
                case Brush.Calligraphy: Calligraphy(trail, moved, scale); break;
                case Brush.Dashed: Dashed(trails, moved.magnitude, scale); break;
            }
        }

        private static void StrokeStart(TrailBuffer trail)
        {
            _baseThickness = trail.Thickness;
            _nibThickness = trail.Thickness;
            _lastTip = null;
            _sprayCarry = 0f;
            _dashTravel = 0f;
            _dashOn = true;
        }

        private static void StrokeEnd(TrailBuffer trail)
        {
            if (trail != null && Current == Brush.Calligraphy) trail.Thickness = _baseThickness;   // back to your setting
            _lastTip = null;
            _dashOn = true;
        }

        // ---- Spray ----

        private static void Spray(PenTrailManager trails, TrailBuffer trail, Vector3 tip, float scale)
        {
            _sprayCarry += Mathf.Clamp(Settings.SprayDensity.Value, 5f, 300f) * Time.deltaTime;
            int dots = Mathf.Min((int)_sprayCarry, MaxDotsPerFrame);
            _sprayCarry -= (int)_sprayCarry;
            if (dots <= 0) return;

            // The dots spread over a disc facing you, so the spray looks round from where you're standing.
            Transform cam = PlayerSetup.Instance.activeCam.transform;
            Vector3 right = cam.right, up = cam.up, fwd = cam.forward;
            float radius = Mathf.Clamp(Settings.SprayRadius.Value, 0.005f, 0.3f) * scale;
            float nudge = 0.0006f * scale;
            for (int i = 0; i < dots; i++)
            {
                float angle = UnityEngine.Random.value * Mathf.PI * 2f;
                float r = radius * (UnityEngine.Random.value + UnityEngine.Random.value) * 0.5f;   // denser in the middle
                Vector3 p = tip + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * r
                                + fwd * ((UnityEngine.Random.value - 0.5f) * radius * 0.2f);
                float thickness = trail.Thickness * UnityEngine.Random.Range(0.35f, 0.8f);
                float w = Pack(trail.TrailColor, thickness);
                Vector3 q = p + UnityEngine.Random.onUnitSphere * nudge;
                trails.QueueOutboundTrailEvent(new PenTrailEvent(PenTrailEventType.AddPoint, new Vector4(p.x, p.y, p.z, w)));
                trails.QueueOutboundTrailEvent(new PenTrailEvent(PenTrailEventType.AddPoint, new Vector4(q.x, q.y, q.z, w)));
                trails.QueueOutboundTrailEvent(new PenTrailEvent(PenTrailEventType.EndSegment));
            }
        }

        // Same packing as the game's TrailBuffer: top byte thickness (lowest bit clear), then 8-bit R, G, B.
        private static float Pack(Color c, float thickness)
        {
            thickness = Mathf.Clamp(thickness, 0.05f, 0.75f);
            int packed = ((int)(thickness * 255f) & 254) << 24
                         | Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f) << 16
                         | Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f) << 8
                         | Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f);
            return BitConverter.Int32BitsToSingle(packed);
        }

        // ---- Calligraphy ----

        private static void Calligraphy(TrailBuffer trail, Vector3 moved, float scale)
        {
            Transform cam = PlayerSetup.Instance.activeCam.transform;
            Vector3 flat = Vector3.ProjectOnPlane(moved, cam.forward);
            if (flat.sqrMagnitude > (0.0005f * scale) * (0.0005f * scale))
            {
                // A broad nib held at 45 degrees (up and to the right, as you see it): moving along the nib draws a
                // thin line, moving across it draws a thick one.
                Vector3 nib = (cam.right + cam.up).normalized;
                float across = Vector3.Cross(flat.normalized, nib).magnitude;   // |sin| of the angle to the nib
                float target = _baseThickness * Mathf.Lerp(0.15f, 1.15f, across);
                _nibThickness = Mathf.Lerp(_nibThickness, target, 1f - Mathf.Exp(-Time.deltaTime * 25f));
            }
            trail.Thickness = _nibThickness;
        }

        // ---- Dashed ----

        private static void Dashed(PenTrailManager trails, float moved, float scale)
        {
            float dash = Mathf.Clamp(Settings.DashLength.Value, 0.005f, 0.5f) * scale;
            float gap = dash * 0.75f;
            _dashTravel += moved;
            bool on = Mathf.Repeat(_dashTravel, dash + gap) < dash;
            if (_dashOn && !on) trails.QueueOutboundTrailEvent(new PenTrailEvent(PenTrailEventType.EndSegment));
            _dashOn = on;
        }
    }

    // The game adds a stroke point each frame while drawing (PenController.HandleDraw). Spray replaces that with its
    // dots; Dashed skips it in the gaps.
    [HarmonyPatch(typeof(PenController), "HandleDraw")]
    internal static class BrushDrawPatch
    {
        private static bool Prefix() => PenBrushes.AllowGameStroke;
    }
}
