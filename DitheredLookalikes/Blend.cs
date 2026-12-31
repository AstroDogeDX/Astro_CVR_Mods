using ABI_RC.Core.Player;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Astro.DitheredLookalikes;

internal sealed class Blend : IDisposable
{
    private readonly PuppetMaster player;
    private readonly GameObject avatar;
    private readonly Shader shader;
    private readonly float lightingStrength;
    private SceneLighting lighting;
    private readonly List<(Mesh mesh, Matrix4x4 relative, int layer, Material[] fallback, Material[] original, MaterialPropertyBlock[] blocks)> snapshots = new();
    private readonly List<(Renderer renderer, Material[] original, Material[] temporary)> replacements = new();
    private readonly HashSet<Material> reflective = new();
    private readonly bool preserveFinish;
    internal bool LogFinishes { get; set; }
    internal bool PendingProfileCheck { get; set; }
    private bool overlayFailed;
    private readonly Dictionary<Camera, CommandBuffer> buffers = new();
    private readonly Material outgoingPass, incomingPass;
    private readonly Mesh screen;
    private readonly List<Material> materials = new();
    private readonly List<Mesh> meshes = new();
    private float FullCoverage => Mathf.SmoothStep(0, 1, Visible ? Progress : 1 - Progress);
    private static readonly int Coverage = Shader.PropertyToID("_Progress");
    private readonly float created = Time.unscaledTime;
    private GameObject target;
    internal readonly bool Visible;
    internal float Progress { get; private set; }

    internal Blend(PuppetMaster player, bool visible, Shader shader, float start, Shader composite = null, float lightingStrength = 0, bool preserveFinish = true)
    {
        this.player = player;
        avatar = player.AvatarObject;
        Visible = visible;
        this.shader = shader;
        this.lightingStrength = lightingStrength;
        this.preserveFinish = preserveFinish;
        Progress = start;
        if (!composite) return;
        outgoingPass = NewPass(composite, !Visible);
        incomingPass = NewPass(composite, Visible);
        screen = new Mesh { hideFlags = HideFlags.HideAndDontSave,
            vertices = new[] { new Vector3(-1,-1), new Vector3(3,-1), new Vector3(-1,3) },
            triangles = new[] { 0,1,2 } };
        meshes.Add(screen);
    }

    private Material NewPass(Shader composite, bool full)
    {
        var mat = new Material(composite) { hideFlags = HideFlags.HideAndDontSave };
        mat.SetFloat("_FullAvatar", full ? 1 : 0);
        mat.SetFloat(Coverage, FullCoverage);
        materials.Add(mat);
        return mat;
    }

    // CVR skins the proxy itself and displays the result with a MeshRenderer.
    private static Renderer[] Surfaces(GameObject model, bool full) => full
        ? model.GetComponentsInChildren<SkinnedMeshRenderer>()
        : model.GetComponentsInChildren<MeshRenderer>();

    private static bool Drawable(Renderer r) =>
        r.enabled && !r.forceRenderingOff &&
        (!(r is SkinnedMeshRenderer skin) || skin.sharedMesh) &&
        r.shadowCastingMode != ShadowCastingMode.ShadowsOnly;

    internal void Capture(GameObject source)
    {
        var renderers = Surfaces(source, !Visible);
        if (lightingStrength > 0)
        {
            Renderer body = null;
            foreach (var r in renderers)
                if (Drawable(r) && (!body || r.bounds.size.sqrMagnitude > body.bounds.size.sqrMagnitude)) body = r;
            if (body)
            {
                try
                {
                    lighting = new SceneLighting(body, lightingStrength);
                    if (screen)
                    {
                        lighting.Apply(outgoingPass, true);
                        lighting.Apply(incomingPass, true);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DitheredLookalikes] Could not sample scene lighting. {ex.Message}");
                }
            }
        }
        foreach (var renderer in renderers)
        {
            if (!Drawable(renderer)) continue;
            Mesh mesh;
            if (renderer is SkinnedMeshRenderer skin)
            {
                mesh = new Mesh();
                meshes.Add(mesh);
                // Compensate for the scale that the transform below applies at draw time.
                skin.BakeMesh(mesh, true);
            }
            else
            {
                if (!renderer.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh) continue;
                // CVR releases the lookalike mesh when it shows the full avatar.
                mesh = Object.Instantiate(filter.sharedMesh);
                meshes.Add(mesh);
            }
            // Baked vertices are relative to the skin Transform, not its root bone.
            var world = renderer is SkinnedMeshRenderer ? renderer.transform.localToWorldMatrix : renderer.localToWorldMatrix;
            var pose = player.transform.worldToLocalMatrix * world;
            var sourceMaterials = renderer.sharedMaterials;
            MaterialPropertyBlock[] blocks = null;
            if ((screen || preserveFinish) && renderer.HasPropertyBlock())
            {
                blocks = new MaterialPropertyBlock[sourceMaterials.Length];
                for (int i = 0; i < blocks.Length; ++i)
                {
                    blocks[i] = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(blocks[i], i);
                    if (blocks[i].isEmpty) renderer.GetPropertyBlock(blocks[i]);
                }
            }
            snapshots.Add((mesh, pose, renderer.gameObject.layer, Convert(renderer, sourceMaterials, false, blocks), sourceMaterials, blocks));
        }
    }

    private Material[] Convert(Renderer renderer, Material[] source, bool incoming, MaterialPropertyBlock[] blocks = null)
    {
        var result = new Material[source.Length];
        for (int i = 0; i < source.Length; ++i)
        {
            var original = source[i];
            if (!original) continue;
            var mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            materials.Add(mat);
            result[i] = mat;
            lighting?.Apply(mat, false);
            mat.SetFloat("_FullAvatar", incoming == Visible ? 1 : 0);
            mat.SetFloat(Coverage, FullCoverage);
            string tex = original.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
            if (original.HasProperty(tex) && original.GetTexture(tex) is Texture2D texture)
            {
                mat.mainTexture = texture;
                mat.mainTextureScale = original.GetTextureScale(tex);
                mat.mainTextureOffset = original.GetTextureOffset(tex);
            }
            if (original.HasProperty("_BaseColor")) mat.color = original.GetColor("_BaseColor");
            else if (original.HasProperty("_Color")) mat.color = original.GetColor("_Color");
            if (original.renderQueue >= 2450 && original.HasProperty("_Cutoff"))
                mat.SetFloat("_Cutoff", original.GetFloat("_Cutoff"));
            if (preserveFinish && incoming == Visible)
            {
                var block = blocks?[i];
                if (incoming && renderer.HasPropertyBlock())
                {
                    block = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(block, i);
                    if (block.isEmpty) renderer.GetPropertyBlock(block);
                }
                try
                {
                    var finish = new SurfaceFinish(renderer, original, block);
                    if (finish.Apply(mat))
                        reflective.Add(mat);
                    if (LogFinishes)
                        Debug.Log(finish.Describe(mat, i));
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DitheredLookalikes] Could not read surface finish. {ex.Message}");
                }
            }
        }
        return result;
    }

    private bool Valid => player && avatar && player.AvatarObject == avatar &&
        player.IsAvatarHidden != Visible && player.IsInView && snapshots.Count != 0 &&
        (Visible || DitheredLookalikesMod.HasAsset(player));

    internal bool Advance(float step)
    {
        if (!Valid) return false;
        // The lookalike creation queue can take a few frames to produce a mesh.
        if (replacements.Count == 0) return Time.unscaledTime - created < .2f;
        if (!target || !target.activeInHierarchy) return false;
        Progress += step;
        if (!(Progress < 1)) return false;
        float coverage = FullCoverage;
        foreach (var mat in materials) mat.SetFloat(Coverage, coverage);
        return true;
    }

    internal void Render(Camera camera)
    {
        if (buffers.TryGetValue(camera, out var previous)) previous.Clear();
        if (!Valid) return;
        if (replacements.Count == 0)
        {
            target = Visible ? avatar : DitheredLookalikesMod.Lookalike(player);
            if (target && target.activeInHierarchy)
            {
                foreach (var r in Surfaces(target, Visible))
                {
                    if (!Drawable(r)) continue;
                    var original = r.sharedMaterials;
                    if (original.Length == 0) continue;
                    var temporary = Convert(r, original, true);
                    replacements.Add((r, original, temporary));
                    r.sharedMaterials = temporary;
                }
                // A static-only avatar should switch instantly, without a proxy overlay.
                if (Visible && replacements.Count == 0)
                {
                    snapshots.Clear();
                    return;
                }
            }
        }
        // Always submit both dithered surfaces through the normal camera path.
        // The later shader pass can add detail, but never owns avatar visibility.
        foreach (var part in snapshots)
        {
            if (!part.mesh || (camera.cullingMask & (1 << part.layer)) == 0) continue;
            var matrix = player.transform.localToWorldMatrix * part.relative;
            for (int i = 0; i < Math.Min(part.mesh.subMeshCount, part.fallback.Length); ++i)
                if (part.fallback[i])
                    Graphics.DrawMesh(part.mesh, matrix, part.fallback[i], part.layer, camera, i,
                        null, ShadowCastingMode.Off, false, null, LightProbeUsage.Off);
        }

        if (!screen || overlayFailed) return;
        try
        {
            RenderOriginal(camera);
        }
        catch (Exception ex)
        {
            overlayFailed = true;
            ReleaseBuffers();
            Debug.LogWarning($"[DitheredLookalikes] Using base dither for this transition. {ex.Message}");
        }
    }

    private static readonly int ColorId = Shader.PropertyToID("_DitheredLookalikesColor");
    private static readonly int DepthId = Shader.PropertyToID("_DitheredLookalikesDepth");
    private static readonly ShaderTagId LightMode = new("LightMode");

    private readonly Dictionary<Shader, int> passes = new();

    private int ColorPass(Material material)
    {
        var shader = material.shader;
        if (passes.TryGetValue(shader, out int known)) return known;
        int fallback = -1;
        for (int i = 0; i < material.passCount; ++i)
        {
            string mode = shader.FindPassTagValue(i, LightMode).name;
            if (mode == "ForwardBase") return passes[shader] = i;
            if (fallback < 0 && (string.IsNullOrEmpty(mode) || mode == "Always" || mode == "Vertex"))
                fallback = i;
        }
        return passes[shader] = fallback;
    }

    private void RenderOriginal(Camera camera)
    {
        int layers = 0;
        foreach (var part in snapshots) layers |= 1 << part.layer;
        foreach (var entry in replacements)
            if (entry.renderer) layers |= 1 << entry.renderer.gameObject.layer;
        if ((layers & camera.cullingMask) == 0 || camera.scaledPixelWidth < 1 || camera.scaledPixelHeight < 1) return;

        if (!buffers.TryGetValue(camera, out var cmd))
        {
            cmd = new CommandBuffer { name = "DitheredLookalikes" };
            buffers.Add(camera, cmd);
            camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha, cmd);
        }
        // Reuse one isolated color/depth pair for the two complementary draws.
        var desc = camera.stereoEnabled ? UnityEngine.XR.XRSettings.eyeTextureDesc :
            new RenderTextureDescriptor(camera.scaledPixelWidth, camera.scaledPixelHeight);
        desc.msaaSamples = 1;
        desc.bindMS = false;
        desc.colorFormat = camera.allowHDR ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
        desc.depthBufferBits = 0;
        cmd.GetTemporaryRT(ColorId, desc, FilterMode.Point);
        desc.colorFormat = RenderTextureFormat.Depth;
        desc.depthBufferBits = 32;
        cmd.GetTemporaryRT(DepthId, desc, FilterMode.Point);

        BeginModel(cmd);
        foreach (var part in snapshots)
        {
            if (!part.mesh || (camera.cullingMask & (1 << part.layer)) == 0) continue;
            var matrix = player.transform.localToWorldMatrix * part.relative;
            for (int i = 0; i < Math.Min(part.mesh.subMeshCount, part.original.Length); ++i)
            {
                var mat = part.original[i];
                // A manual forward pass can lack probe bindings and overwrite the
                // reconstructed finish with the raw albedo. Keep it off these slots.
                if (!mat || reflective.Contains(part.fallback[i])) continue;
                int pass = ColorPass(mat);
                if (pass >= 0) cmd.DrawMesh(part.mesh, matrix, mat, i, pass, part.blocks?[i]);
            }
        }
        Composite(cmd, outgoingPass);
        if (replacements.Count != 0)
        {
            BeginModel(cmd);
            foreach (var entry in replacements)
            {
                var r = entry.renderer;
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy ||
                    (camera.cullingMask & (1 << r.gameObject.layer)) == 0) continue;
                var liveMaterials = entry.original;
                for (int i = 0; i < liveMaterials.Length; ++i)
                {
                    if (!liveMaterials[i] || reflective.Contains(entry.temporary[i])) continue;
                    int pass = ColorPass(liveMaterials[i]);
                    if (pass >= 0) cmd.DrawRenderer(r, liveMaterials[i], i, pass);
                }
            }
            Composite(cmd, incomingPass);
        }
        cmd.ReleaseTemporaryRT(DepthId);
        cmd.ReleaseTemporaryRT(ColorId);
    }

    private static void BeginModel(CommandBuffer cmd)
    {
        cmd.SetRenderTarget(ColorId, DepthId, 0, CubemapFace.Unknown, -1);
        cmd.ClearRenderTarget(true, true, Color.clear);
    }

    private void Composite(CommandBuffer cmd, Material pass)
    {
        cmd.SetRenderTarget(BuiltinRenderTextureType.CameraTarget, 0, CubemapFace.Unknown, -1);
        cmd.DrawMesh(screen, Matrix4x4.identity, pass, 0, 0);
    }

    private void ReleaseBuffers()
    {
        foreach (var entry in buffers)
        {
            if (entry.Key) entry.Key.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, entry.Value);
            entry.Value.Release();
        }
        buffers.Clear();
    }

    public void Dispose()
    {
        ReleaseBuffers();
        // Respect any material changes made by the avatar or CVR during the fade.
        foreach (var entry in replacements)
        {
            if (!entry.renderer) continue;
            var current = entry.renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < Math.Min(current.Length, entry.temporary.Length); ++i)
            {
                if (!entry.temporary[i] || current[i] != entry.temporary[i]) continue;
                current[i] = entry.original[i];
                changed = true;
            }
            if (changed) entry.renderer.sharedMaterials = current;
        }
        foreach (var mat in materials) Object.Destroy(mat);
        foreach (var mesh in meshes) Object.Destroy(mesh);
    }
}
