using System;
using System.Collections.Generic;
using ABI_RC.Core.Player;
using ABI_RC.Systems.PersonalPen;
using HarmonyLib;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astro.SuperPersonalPen
{
    /// <summary>
    /// Dip the crosshair, hold the trigger to preview colours and release to select the displayed colour.
    ///
    /// Reading textures or materials doesn't work in general (textures usually aren't readable, avatars don't have
    /// matching colliders, and you'd miss lighting and shaders). Instead a tiny disabled camera renders an 8x8 image
    /// from the drawing tip along the stabilised beam with a very narrow field of view. It only renders while the
    /// trigger is held, about 10 times a second for the live preview, and the pixels come back with an
    /// asynchronous GPU readback so the game never waits on it. Post-processing on the main camera (colour grading,
    /// bloom) isn't applied, so heavily graded worlds can pick a little differently from what you see.
    /// </summary>
    internal static class PenEyedropper
    {
        private const int Size = 8;
        private const float FieldOfView = 0.6f;
        private const float SampleInterval = 0.1f;

        private static readonly string[] UiLayers = { "UI", "UI Internal", "UIInternal" };
        // Your own avatar: the full avatar (seen in mirrors and cameras) and its first-person copy.
        private static readonly string[] OwnAvatarLayers = { "PlayerLocal", "PlayerClone" };
        private static readonly List<Renderer> HiddenRenderers = new List<Renderer>();

        private static Camera _camera;
        private static RenderTexture _target;
        private static Texture2D _fallbackRead;
        private static bool _failed;
        private static bool _busy;
        private static float _nextSample;
        private static PenController _pressedPen;
        private static PenController _owner;
        private static Quaternion? _aim;
        private static bool _discardReadback;
        private static Color? _sample;

        private enum State { Off, Ready, Picking }
        private static State _state;
        internal static bool Armed => _state != State.Off;
        internal static Transform Tip { get; private set; }
        internal static Color? Preview { get; private set; }

        internal static void Toggle(PenController pen)
        {
            if (Armed) { Disarm(); PenActions.Buzz(0.05f, 0.4f); return; }
            if (_failed) return;
            // PenPointPosition can switch to the eraser when the wearer turns their head. Always use
            // the drawing tip, whose forward axis the game itself uses for flip detection.
            if (_owner != pen || Tip == null)
            {
                Tip = AccessTools.Field(typeof(PenController), "_penFrontPoint")?.GetValue(pen) as Transform;
                if (Tip == null)
                {
                    _failed = true;
                    SuperPersonalPenMod.Log.Error("Could not find the pen's front point. Eyedropper disabled.");
                    return;
                }
                _owner = pen;
            }
            _state = State.Ready;
            PenActions.Buzz(0.1f, 0.6f);
            PenActions.Hud("Eyedropper", "Hold the trigger to preview, release to pick");
        }

        internal static void Disarm()
        {
            if (_state == State.Picking) Application.onBeforeRender -= RestoreAim;
            _state = State.Off;
            _aim = null;
            PenAimGuide.SetVisible(false);
            Preview = _sample = null;
            _discardReadback = _busy;
        }

        internal static bool BeginPick(PenController pen)
        {
            if (pen != PenManager.Instance?.LocalPen) return false;
            // A dropped pen may never have sent the previous release.
            _pressedPen = Armed ? pen : null;
            if (!Armed) return false;
            if (_state == State.Picking) return true;
            _state = State.Picking;
            _aim = null;
            Application.onBeforeRender += RestoreAim;
            _nextSample = 0f;
            return true;
        }

        // Late VR tracking updates can rotate the parent pen after Tick. Keep following the tip's
        // position, but don't let raw wrist rotation undo the filter just before the eyes render.
        private static void RestoreAim()
        {
            if (_aim.HasValue) PenAimGuide.Align(_aim.Value);
        }

        // Filter angular jitter in world space without pulling the origin away from the nib.
        // Small corrections get the full smoothing time. A deliberate sweep catches up much faster.
        private static Quaternion SmoothAim(Quaternion previous, Quaternion current, float milliseconds, float dt)
        {
            float seconds = Mathf.Min(milliseconds, 200f) * 0.001f;
            float angle = Vector3.Angle(previous * Vector3.forward, current * Vector3.forward);
            float sweep = Mathf.InverseLerp(0.5f, 4f, angle);
            float response = Mathf.Lerp(seconds, Mathf.Min(seconds, 0.012f), sweep);
            return Quaternion.Slerp(previous, current, 1f - Mathf.Exp(-dt / response));
        }

        // Update the physical guide every frame, independently of the slower camera readback.
        internal static void Tick(PenController pen, GameObject palette)
        {
            if (!Armed || _failed) return;
            Camera main = PlayerSetup.Instance.activeCam;
            if (main == null || Tip == null || pen != _owner)
            {
                Disarm();
                return;
            }
            float scale = PlayerSetup.Instance.GetPlaySpaceScale();
            float near = Mathf.Max(0.0001f, 0.003f * scale);
            int mask = CullingMask(main.cullingMask);
            bool picking = _state == State.Picking && _pressedPen == pen;
            Quaternion aim = Tip.rotation;
            float smoothing = Settings.EyedropperSmoothing.Value;
            if (picking && smoothing > 0f)
            {
                if (_aim.HasValue)
                    aim = SmoothAim(_aim.Value, aim, smoothing, Time.unscaledDeltaTime);
                _aim = aim;
            }
            else _aim = null;

            // Publish only when the palette can show the sample. A later readback must not change the pick.
            Preview = _sample;
            PenAimGuide.Show(Tip, pen.transform, aim, scale, near, mask, main.farClipPlane, Preview.HasValue);
            if (!picking || _busy || Time.unscaledTime < _nextSample) return;
            _nextSample = Time.unscaledTime + SampleInterval;
            Sample(main, aim, near, mask, palette);
        }

        internal static bool EndPick(PenController pen)
        {
            if (!ReferenceEquals(_pressedPen, pen)) return false;
            _pressedPen = null;
            // Even if the palette was hidden mid-hold, the game never got the matching press.
            if (_state != State.Picking) return true;
            if (pen != PenManager.Instance?.LocalPen || !pen.Pickup.IsGrabbedByMe)
            {
                Disarm();
                return true;
            }
            Color? c = Preview;
            Disarm();
            if (!c.HasValue)
            {
                _state = State.Ready;
                PenActions.Hud("Eyedropper", "Hold the trigger until you see a colour");
                return true;
            }
            PenPalette.ApplyPicked(c.Value);
            PenActions.Hud("Colour picked", "#" + ColorUtility.ToHtmlStringRGB(c.Value));
            PenActions.Buzz(0.12f, 0.7f);
            return true;
        }

        private static void Sample(Camera main, Quaternion aim, float near, int mask, GameObject palette)
        {
            if (_camera == null && !Build()) return;

            _camera.transform.SetPositionAndRotation(Tip.position, aim);
            _camera.nearClipPlane = near;
            _camera.farClipPlane = Mathf.Max(main.farClipPlane, _camera.nearClipPlane + 1f);
            _camera.cullingMask = mask;
            _camera.clearFlags = main.clearFlags == CameraClearFlags.Skybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            _camera.backgroundColor = main.backgroundColor;

            // Keep the pen's built-in drawing marker and our guide out of the sample. Leave pickup
            // scripts, colliders and any renderers already hidden by the game alone.
            try
            {
                palette.SetActive(false);
                PenAimGuide.SetVisible(false);
                _owner.GetComponentsInChildren(false, HiddenRenderers);
                HiddenRenderers.RemoveAll(r => r == null || r.forceRenderingOff);
                foreach (Renderer renderer in HiddenRenderers) renderer.forceRenderingOff = true;
                _camera.Render();
            }
            finally
            {
                foreach (Renderer renderer in HiddenRenderers)
                    if (renderer != null) renderer.forceRenderingOff = false;
                HiddenRenderers.Clear();
                palette.SetActive(true);
                if (Armed) PenAimGuide.SetVisible(true);
            }

            if (SystemInfo.supportsAsyncGPUReadback)
            {
                _busy = true;
                AsyncGPUReadback.Request(_target, 0, TextureFormat.RGBA32, OnReadback);
            }
            else
            {
                // Rare fallback: a direct read of 64 pixels.
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = _target;
                _fallbackRead.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);
                RenderTexture.active = previous;
                _sample = Average(_fallbackRead.GetPixels32());
            }
        }

        private static void OnReadback(AsyncGPUReadbackRequest request)
        {
            _busy = false;
            if (_discardReadback) { _discardReadback = false; return; }
            if (!Armed || request.hasError) return;
            NativeArray<Color32> data = request.GetData<Color32>();
            _sample = Average(data.ToArray());
        }

        // Averages the middle of the image (the 4x4 centre), which smooths out texture noise and edges.
        private static Color Average(Color32[] px)
        {
            int r = 0, g = 0, b = 0, n = 0;
            for (int y = Size / 4; y < Size - Size / 4; y++)
            for (int x = Size / 4; x < Size - Size / 4; x++)
            {
                Color32 c = px[y * Size + x];
                r += c.r; g += c.g; b += c.b; n++;
            }
            return n == 0 ? Color.black : new Color(r / (255f * n), g / (255f * n), b / (255f * n), 1f);
        }

        // Starts from what your view renders, minus UI and (unless EyedropperOwnAvatar is on) your own avatar.
        // With it on, your avatar is picked the way your view shows it.
        private static int CullingMask(int mask)
        {
            mask = Hide(mask, UiLayers);
            if (!Settings.EyedropperOwnAvatar.Value) mask = Hide(mask, OwnAvatarLayers);
            return mask;
        }

        private static int Hide(int mask, string[] layers)
        {
            foreach (string name in layers)
            {
                int layer = LayerMask.NameToLayer(name);
                if (layer >= 0) mask &= ~(1 << layer);
            }
            return mask;
        }

        private static bool Build()
        {
            try
            {
                // sRGB target: the bytes read back are the colours as displayed, the same as the palette's colours.
                _target = new RenderTexture(Size, Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                {
                    name = "SuperPersonalPen.Eyedropper",
                    antiAliasing = 1,
                    filterMode = FilterMode.Point
                };
                _target.Create();
                _fallbackRead = new Texture2D(Size, Size, TextureFormat.RGBA32, false);

                var go = new GameObject("SuperPersonalPen.Eyedropper");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _camera = go.AddComponent<Camera>();
                _camera.enabled = false;                     // only renders when asked
                _camera.targetTexture = _target;
                _camera.stereoTargetEye = StereoTargetEyeMask.None;
                _camera.fieldOfView = FieldOfView;
                _camera.aspect = 1f;
                _camera.allowHDR = false;
                _camera.allowMSAA = false;
                _camera.useOcclusionCulling = true;
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                Disarm();
                SuperPersonalPenMod.Log.Error("Eyedropper camera setup failed, so the eyedropper is off: " + e);
                return false;
            }
        }
    }

    // Consume both halves of a pick so it neither starts a stroke nor adds an undo entry.
    [HarmonyPatch(typeof(PenController), "OnPickupUseDown")]
    internal static class EyedropperUseDownPatch
    {
        private static bool Prefix(PenController __instance) => !PenEyedropper.BeginPick(__instance);
    }

    [HarmonyPatch(typeof(PenController), "OnPickupUseUp")]
    internal static class EyedropperUseUpPatch
    {
        private static bool Prefix(PenController __instance)
        {
            try { return !PenEyedropper.EndPick(__instance); }
            catch (Exception e) { SuperPersonalPenMod.Log.Error("Eyedropper pick failed: " + e); }
            return false;
        }
    }
}
