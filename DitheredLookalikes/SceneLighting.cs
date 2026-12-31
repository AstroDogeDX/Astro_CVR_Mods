using UnityEngine;
using UnityEngine.Rendering;

namespace Astro.DitheredLookalikes;

// A single sample for both models avoids an exposure jump when CVR switches rigs.
// Project the probe and nearby lights onto the six faces of an ambient cube.
internal sealed class SceneLighting
{
    private static readonly Vector3[] Directions =
    {
        Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back
    };
    private static readonly int Cube = Shader.PropertyToID("_DitheredLookalikesCube");
    private static readonly int Average = Shader.PropertyToID("_DitheredLookalikesAverage");
    private readonly Vector4[] gains = new Vector4[6];
    private readonly Vector4 average;

    internal SceneLighting(Renderer renderer, float strength)
    {
        Vector3 position = renderer.probeAnchor ? renderer.probeAnchor.position : renderer.bounds.center;
        var samples = new Color[6];
        if (LightmapSettings.lightProbes && LightmapSettings.lightProbes.count > 0)
        {
            LightProbes.GetInterpolatedProbe(position, renderer, out var probe);
            probe.Evaluate(Directions, samples);
        }
        else if (RenderSettings.ambientMode == AmbientMode.Flat)
        {
            Color ambient = RenderSettings.ambientLight.linear;
            for (int i = 0; i < samples.Length; ++i) samples[i] = ambient;
        }
        else
        {
            RenderSettings.ambientProbe.Evaluate(Directions, samples);
        }

        int layer = renderer.gameObject.layer;
        AddLights(samples, layer, position);

        var strongest = Vector4.zero;
        for (int i = 0; i < samples.Length; ++i)
        {
            var c = samples[i];
            // A saturated probe or an unshadowed local light can otherwise
            // turn a neutral material blue. Keep part of the room tint while
            // using its luminance to bound any single channel.
            float luminance = Mathf.Clamp01(.2126f * c.r + .7152f * c.g + .0722f * c.b);
            float ceiling = Mathf.Min(1, luminance * 1.5f + .04f);
            float Gain(float value) => Mathf.Clamp(Mathf.Lerp(luminance, value, .5f), .075f, Mathf.Max(.075f, ceiling));
            var gain = new Vector4(Gain(c.r), Gain(c.g), Gain(c.b), 1);
            gains[i] = Vector4.Lerp(Vector4.one, gain, strength);
            average += gains[i] / samples.Length;
            strongest = Vector4.Max(strongest, gains[i]);
        }
        // The full-screen pass has no surface normals. Preserve a little
        // directional contrast that a six-way mean would otherwise wash out.
        average = Vector4.Lerp(average, strongest, .18f);
    }

    private static int sampledFrame = -1;
    private static Light[] lights;

    private static void AddLights(Color[] samples, int layer, Vector3 position)
    {
        // Several players may cross the distance threshold in the same frame.
        if (sampledFrame != Time.frameCount)
        {
            lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            sampledFrame = Time.frameCount;
        }
        foreach (var light in lights)
        {
            if (!light || !light.isActiveAndEnabled || light.intensity <= 0 ||
                (light.cullingMask & (1 << layer)) == 0 ||
                light.bakingOutput.lightmapBakeType == LightmapBakeType.Baked) continue;
            var type = light.type;
            if (type != LightType.Directional && type != LightType.Point && type != LightType.Spot) continue;
            var direction = -light.transform.forward;
            float intensity = light.intensity;
            if (type != LightType.Directional)
            {
                Vector3 offset = light.transform.position - position;
                float range = light.range;
                if (range <= 0 || offset.sqrMagnitude >= range * range) continue;
                float distanceSquared = offset.sqrMagnitude / (range * range);
                intensity *= (1 - distanceSquared) / (1 + 25 * distanceSquared);
                direction = offset.normalized;
                if (type == LightType.Spot)
                {
                    float outer = Mathf.Cos(light.spotAngle * .5f * Mathf.Deg2Rad);
                    float inner = Mathf.Cos(light.innerSpotAngle * .5f * Mathf.Deg2Rad);
                    float angle = Vector3.Dot(direction, -light.transform.forward);
                    intensity *= Mathf.InverseLerp(outer, inner, angle);
                }
            }
            Color radiance = light.color.linear * intensity;
            for (int i = 0; i < samples.Length; ++i)
                samples[i] += radiance * Mathf.Max(0, Vector3.Dot(Directions[i], direction));
        }
    }

    internal void Apply(Material material, bool composite)
    {
        material.SetVector(Average, average);
        if (!composite) material.SetVectorArray(Cube, gains);
    }
}
