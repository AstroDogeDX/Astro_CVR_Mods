using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Astro.FishTTS;

internal static class PcmConverter {

    /// <summary>
    /// Converts raw mono 16 bit little endian pcm into a short array, resampled to a target sample rate.
    /// </summary>
    /// <param name="pcm">The raw pcm bytes.</param>
    /// <param name="sourceSampleRate">The sample rate the pcm was generated at.</param>
    /// <param name="targetSampleRate">The target sample rate for resampling.</param>
    /// <returns>A short array containing the mono resampled audio data.</returns>
    public static short[] ToShortArray(byte[] pcm, int sourceSampleRate, int targetSampleRate) {

        // A trailing half sample can only come from a cut off stream, drop it
        int length = pcm.Length & ~1;
        using var ms = new MemoryStream(pcm, 0, length);
        using var reader = new RawSourceWaveStream(ms, new WaveFormat(sourceSampleRate, 16, 1));

        ISampleProvider samples = reader.ToSampleProvider();
        if (sourceSampleRate != targetSampleRate) {
            samples = new WdlResamplingSampleProvider(samples, targetSampleRate);
        }

        // 64 bit math, a few seconds of audio times the sample rate doesn't fit in an int
        var result = new List<short>((int)((long)(length / 2) * targetSampleRate / sourceSampleRate) + 1);
        float[] buffer = new float[targetSampleRate];
        int samplesRead;
        while ((samplesRead = samples.Read(buffer, 0, buffer.Length)) > 0) {
            for (int i = 0; i < samplesRead; i++) {
                result.Add((short)(Math.Clamp(buffer[i], -1f, 1f) * short.MaxValue));
            }
        }

        return result.ToArray();
    }
}
