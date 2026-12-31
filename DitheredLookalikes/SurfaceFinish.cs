using UnityEngine;
using UnityEngine.Rendering;

namespace Astro.DitheredLookalikes;

// Read the source while the renderer is still active. Its probes and property
// overrides can change as soon as CVR disables the avatar.
internal sealed class SurfaceFinish
{
    private readonly Renderer renderer;
    private readonly Material source;
    private readonly MaterialPropertyBlock block;

    internal SurfaceFinish(Renderer renderer, Material source, MaterialPropertyBlock block)
    {
        this.renderer = renderer;
        this.source = source;
        this.block = block;
    }

    private float Number(string name, float fallback)
    {
        if (block != null && block.HasFloat(name)) return block.GetFloat(name);
        return source.HasFloat(name) ? source.GetFloat(name) : fallback;
    }

    private Color Tint(string name, Color fallback)
    {
        if (block != null && block.HasColor(name)) return block.GetColor(name);
        return source.HasColor(name) ? source.GetColor(name) : fallback;
    }

    private Texture Map(string name)
    {
        if (block != null && block.HasTexture(name)) return block.GetTexture(name);
        return source.HasTexture(name) ? source.GetTexture(name) : null;
    }

    private static readonly string[] CapLayers = { "_Matcap", "_Matcap2", "_Matcap3", "_Matcap4" };

    // Keep the mask and blend controls paired with the selected texture layer.
    private bool ApplyCap(Material mat)
    {
        foreach (var prefix in CapLayers)
        {
            if (Number(prefix + "Enable", 1) <= 0) continue;
            bool primary = prefix == "_Matcap";
            if (primary && (Number("_UseMatCap", 1) <= 0 || Number("_EnableMatcap", 1) <= 0 ||
                Number("_MatCapEnable", 1) <= 0)) continue;
            var tex = (primary ? Map("_MatCapTex") ?? Map("_MatcapTex") ?? Map("_MatCap") ??
                Map("_Matcap") ?? Map("_MatCapTexture") : Map(prefix)) as Texture2D;
            if (!tex || tex.width <= 4 || tex.height <= 4) continue;

            var tint = Tint(prefix + "Color", Color.white);
            var mask = Map(prefix + "Mask");
            float intensity = Number(prefix + "Intensity", 1);
            if (primary)
            {
                tint = Tint("_MatCapColor", tint);
                mask = Map("_MatCapBlendMask") ?? Map("_MatCapMask") ?? mask;
                intensity = Number("_MatCapBlend", intensity);
            }
            float strength = Mathf.Clamp01(intensity * tint.a);
            float multiply = Number(prefix + "Multiply", 0);
            float add = Number(prefix + "Add", 0) + Number(prefix + "AddToLight", 0);
            float replace = Number(prefix + "Replace", multiply + add > 0 ? 0 : 1);
            if (strength <= 0 || replace + multiply + add <= 0) continue;
            mat.SetTexture("_SwapCap", tex);
            if (mask is Texture2D) mat.SetTexture("_SwapCapMask", mask);
            mat.SetColor("_SwapCapColor", tint);
            mat.SetFloat("_SwapCapWeight", strength);
            mat.SetVector("_SwapCapBlend", new Vector4(replace, multiply, add,
                Mathf.Clamp(Number(prefix + "MaskChannel", 0), 0, 3)));
            return true;
        }
        return false;
    }

    // Channel 4 means constant white. Negative codes encode inversion, including red.
    private float Channel(string channel, string invert, int defaultIndex)
    {
        int index = Mathf.Clamp(Mathf.RoundToInt(Number(channel, defaultIndex)), 0, 4);
        return Number(invert, 0) > 0 ? -index - 1 : index;
    }

    private Texture Probe(out Vector4 decode)
    {
        var probes = new List<ReflectionProbeBlendInfo>();
        renderer.GetClosestReflectionProbes(probes);
        ReflectionProbe best = null;
        float weight = 0;
        foreach (var info in probes)
        {
            if (!info.probe || !info.probe.texture || info.weight <= weight) continue;
            best = info.probe;
            weight = info.weight;
        }
        decode = best ? best.textureHDRDecodeValues : ReflectionProbe.defaultTextureHDRDecodeValues;
        return best ? best.texture : ReflectionProbe.defaultTexture;
    }

    internal string Describe(Material mat, int slot)
    {
        var textures = new List<string>();
        foreach (var name in source.GetTexturePropertyNames())
        {
            var texture = Map(name);
            if (texture && texture.width > 4)
                textures.Add($"{name}({texture.width}x{texture.height})");
        }
        string poi = source.HasFloat("_MochieBRDF")
            ? $", MochieBRDF={Number("_MochieBRDF", -1)}, metalMultiplier={Number("_MochieMetallicMultiplier", -1)}, visibility={Number("_MochieReflectionStrength", -1)}"
            : "";
        return $"[DitheredLookalikes] Shader {source.shader.name}, slot {slot}, metallic={mat.GetVector("_SwapMetal").x}, " +
               $"matcap={mat.GetFloat("_SwapCapWeight")}{poi}, assigned textures={string.Join(", ", textures)}";
    }

    internal bool Apply(Material mat)
    {
        bool reflective = ApplyCap(mat);
        bool poi = source.HasFloat("_MochieBRDF") || source.HasTexture("_MochieMetallicMaps") ||
            block?.HasTexture("_MochieMetallicMaps") == true || block?.HasTexture("_MochieReflCube") == true;
        var metalMap = (poi ? Map("_MochieMetallicMaps") : Map("_MetallicGlossMap") ?? Map("_MetallicMap")) as Texture2D;
        if (metalMap && metalMap.width <= 4) metalMap = null;
        var cube = poi ? Map("_MochieReflCube") :
            Map("_Cube") ?? Map("_Cubemap") ?? Map("_ReflectionCube") ?? Map("_ReflectionCubeTex");
        if (cube && cube.dimension != TextureDimension.Cube) cube = null;

        float metallic = poi ? Number("_MochieMetallicMultiplier", metalMap ? 1 : 0) :
            metalMap ? 1 : Number("_Metallic", cube ? 1 : 0);
        if (poi)
        {
            metallic *= Mathf.Clamp01(Number("_MochieReflectionStrength", 1));
            if (Number("_MochieBRDF", 1) <= 0) metallic = 0;
        }
        else if (Number("_EnableMetallic", 1) <= 0 || Number("_UseMetallic", 1) <= 0 ||
                 Number("_UseReflection", 1) <= 0) metallic = 0;

        if (metallic > .001f)
        {
            var decode = new Vector4(1, 1, 0, 0);
            if (!cube) cube = Probe(out decode);
            if (cube && cube.dimension == TextureDimension.Cube)
            {
                float gloss = Number("_Smoothness", Number("_Glossiness", .75f));
                if (metalMap)
                {
                    mat.SetTexture("_SwapMetalMap", metalMap);
                    gloss = Number("_GlossMapScale", gloss);
                }
                if (poi)
                {
                    gloss = Number("_MochieRoughnessMultiplier", 1);
                    mat.SetColor("_SwapReflectionTint", Tint("_MochieReflectionTint", Color.white));
                    mat.SetVector("_SwapChannels", new Vector4(
                        Channel("_MochieMetallicMapsMetallicChannel", "_MochieMetallicMapInvert", 0),
                        Channel("_MochieMetallicMapsRoughnessChannel", "_MochieRoughnessMapInvert", 1),
                        Channel("_MochieMetallicMapsReflectionMaskChannel", "_MochieReflectionMaskInvert", 2), 0));
                }
                mat.SetTexture("_SwapCube", cube);
                mat.SetVector("_SwapDecode", decode);
                mat.SetVector("_SwapMetal", new Vector4(Mathf.Clamp01(metallic),
                    Mathf.Clamp01(gloss), metalMap ? 1 : 0, Mathf.Min(6, cube.mipmapCount - 1)));
                reflective = true;
            }
        }
        if (!reflective) return false;
        mat.color = Tint("_BaseColor", Tint("_Color", mat.color));
        if (Map("_EmissionMap") is Texture2D emission)
        {
            mat.SetTexture("_SwapEmission", emission);
            mat.SetColor("_SwapEmissionColor", Tint("_EmissionColor", Color.black));
        }
        return true;
    }
}
