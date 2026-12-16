using System;
using ABI_RC.Core.Player;
using ABI_RC.Systems.PersonalPen;
using HarmonyLib;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astro.SuperPersonalPen
{
    /// <summary>
    /// Eyedropper (VR): dip the eyedropper swatch on the palette, hold the pen tip over anything you can see (world,
    /// avatars, sky) and pull the trigger to take that colour.
    ///
    /// Reading textures or materials doesn't work in general (textures usually aren't readable, avatars don't have
    /// matching colliders, and you'd miss lighting and shaders). Instead a tiny disabled camera renders an 8x8 image
    /// from your head through the pen tip with a very narrow field of view, so almost everything is culled. Its near
    /// plane is just past the tip, so the pen and your hand are never in the shot. It only renders while the
    /// eyedropper is armed, about 10 times a second for the live preview, and the pixels come back with an
    /// asynchronous GPU readback so the game never waits on it. Post-processing on the main camera (colour grading,
    /// bloom) isn't applied, so heavily graded worlds can pick a little differently from what you see.
    /// </summary>
    internal static class PenEyedropper
    {
        private const int Size = 8;
        private const float FieldOfView = 0.6f;      // degrees: roughly a fingertip-sized spot at arm's length
        private const float SampleInterval = 0.1f;

        private static readonly string[] UiLayers = { "UI", "UI Internal", "UIInternal" };
        // Your own avatar: the full avatar (seen in mirrors and cameras) and its first-person copy.
        private static readonly string[] OwnAvatarLayers = { "PlayerLocal", "PlayerClone" };

        private static Camera _camera;
        private static RenderTexture _target;
        private static Texture2D _fallbackRead;
        private static bool _failed;
        private static bool _busy;
        private static float _nextSample;
        private static bool _consumeRelease;

        internal static bool Armed { get; private set; }
        internal static Color? Preview { get; private set; }

        internal static void Toggle()
        {
            if (Armed) { Disarm(); PenActions.Buzz(0.05f, 0.4f); return; }
            Armed = true;
            Preview = null;
            _nextSample = 0f;
            PenActions.Buzz(0.1f, 0.6f);
            PenActions.Hud("Eyedropper", "Hold the pen tip over a colour and pull the trigger");
        }

        internal static void Disarm()
        {
            Armed = false;
            Preview = null;
        }

        // Called by the palette every frame while it's showing. `hide` is the palette itself, kept out of the shot.
        internal static void Tick(PenController pen, GameObject hide)
        {
            if (!Armed || _failed || _busy || Time.unscaledTime < _nextSample) return;
            _nextSample = Time.unscaledTime + SampleInterval;
            Sample(pen, hide);
        }

        // The trigger was pulled while armed: take the colour instead of starting a stroke.
        internal static void Confirm()
        {
            _consumeRelease = true;
            Color? c = Preview;
            Disarm();
            if (!c.HasValue)
            {
                PenActions.Hud("Eyedropper", "Nothing picked yet, try again");
                return;
            }
            PenPalette.ApplyPicked(c.Value);
            PenActions.Hud("Colour picked", "#" + ColorUtility.ToHtmlStringRGB(c.Value));
            PenActions.Buzz(0.12f, 0.7f);
        }

        internal static bool ConsumeRelease()
        {
            bool consume = _consumeRelease;
            _consumeRelease = false;
            return consume;
        }

        private static void Sample(PenController pen, GameObject hide)
        {
            Camera main = PlayerSetup.Instance?.activeCam;
            if (main == null) return;
            if (_camera == null && !Build()) return;

            Vector3 head = main.transform.position;
            Vector3 tip = pen.PenPointPosition;
            Vector3 dir = tip - head;
            float reach = dir.magnitude;
            if (reach < 1e-3f) return;
            float scale = PlayerSetup.Instance.GetPlaySpaceScale();

            _camera.transform.SetPositionAndRotation(head, Quaternion.LookRotation(dir / reach, main.transform.up));
            _camera.nearClipPlane = reach + 0.01f * scale;      // start just past the tip: no pen, no hand
            _camera.farClipPlane = Mathf.Max(main.farClipPlane, _camera.nearClipPlane + 1f);
            _camera.cullingMask = CullingMask(main.cullingMask);
            _camera.clearFlags = main.clearFlags == CameraClearFlags.Skybox ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            _camera.backgroundColor = main.backgroundColor;

            bool wasActive = hide != null && hide.activeSelf;
            if (wasActive) hide.SetActive(false);
            try { _camera.Render(); }
            finally { if (wasActive) hide.SetActive(true); }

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
                Preview = Average(_fallbackRead.GetPixels32());
            }
        }

        private static void OnReadback(AsyncGPUReadbackRequest request)
        {
            _busy = false;
            if (!Armed || request.hasError) return;
            NativeArray<Color32> data = request.GetData<Color32>();
            Preview = Average(data.ToArray());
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
                Armed = false;
                SuperPersonalPenMod.Log.Error("Eyedropper camera setup failed, so the eyedropper is off: " + e);
                return false;
            }
        }
    }

    // While the eyedropper is armed, the trigger takes the colour instead of starting a stroke (and the release that
    // follows doesn't end one).
    [HarmonyPatch(typeof(PenController), "OnPickupUseDown")]
    internal static class EyedropperUseDownPatch
    {
        private static bool Prefix(PenController __instance)
        {
            if (!PenEyedropper.Armed || __instance != PenManager.Instance?.LocalPen) return true;
            try { PenEyedropper.Confirm(); }
            catch (Exception e) { SuperPersonalPenMod.Log.Error("Eyedropper pick failed: " + e); }
            return false;
        }
    }

    [HarmonyPatch(typeof(PenController), "OnPickupUseUp")]
    internal static class EyedropperUseUpPatch
    {
        private static bool Prefix() => !PenEyedropper.ConsumeRelease();
    }
}
