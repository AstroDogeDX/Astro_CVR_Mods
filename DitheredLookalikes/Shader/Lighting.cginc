// Bound HDR peaks before post-processing. Preserve hue and leave existing
// shadows alone when the source material has already shaded the surface.
float3 DitherLighting(float3 color, float3 gain, bool shaded)
{
    if (_DitheredLookalikesAverage.w <= 0) return color;
    color = max(0, color);
    float peak = max(color.r, max(color.g, color.b));
    #ifdef UNITY_COLORSPACE_GAMMA
        float linearPeak = GammaToLinearSpace(peak);
    #else
        float linearPeak = peak;
    #endif
    if (shaded)
        gain = lerp(1.0, gain, smoothstep(.025, .65, linearPeak));
    #ifdef UNITY_COLORSPACE_GAMMA
        gain = LinearToGammaSpace(gain);
    #endif
    return color * gain / max(1.0, peak);
}
