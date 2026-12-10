namespace Astro.FishTTS;

/// <summary>
/// Turns 16 bit audio into the same audio at twice the sample rate (24 kHz in, the 48 kHz the game wants out), a piece at a time.
/// Every input sample is passed on as it is, and a sample is put halfway between each two by windowed sinc interpolation over the 16
/// samples around it, which keeps speech's high frequencies (the "s" and "sh" sounds) within a percent or so of what they were up to
/// 10 kHz. That costs a delay of 8 input samples, a third of a millisecond.
/// Pieces can be any size, the result is the same as doing it all in one go. Call <see cref="Flush"/> once there's no more.
/// </summary>
internal sealed class Upsampler2x {

    private const int Taps = 16;

    // How many samples before the one at hand the in-between sample is worked out from, and after it there's one more than that
    private const int Before = Taps / 2 - 1;

    private static readonly float[] Weights = MakeWeights();

    private readonly float[] window = new float[Taps];
    private int filled;
    private float last;

    public void Push(short[] input, int count, List<short> output) {
        for (int i = 0; i < count; i++) {
            float sample = input[i];
            if (filled == 0) {
                // Nothing came before the first sample, so pretend that it was just the same
                for (int j = 0; j < Before; j++) window[j] = sample;
                filled = Before;
            }
            Add(sample, output);
        }
    }

    /// <summary>Works out what is left: the last samples have nothing after them yet, so the last sample is held.</summary>
    public void Flush(List<short> output) {
        if (filled == 0) return;
        for (int i = 0; i < Taps / 2; i++) Add(last, output);
        filled = 0;
    }

    private void Add(float sample, List<short> output) {
        window[filled++] = sample;
        last = sample;
        if (filled < Taps) return;

        // The sample at hand goes out as it is, and the one halfway to the next goes after it
        output.Add(ToShort(window[Before]));

        float between = 0f;
        for (int i = 0; i < Taps; i++) between += Weights[i] * window[i];
        output.Add(ToShort(between));

        Array.Copy(window, 1, window, 0, Taps - 1);
        filled = Taps - 1;
    }

    private static short ToShort(float value) {
        value = (float)Math.Round(value);
        return (short)(value > short.MaxValue ? short.MaxValue : value < short.MinValue ? short.MinValue : value);
    }

    // A sinc, which is the perfect way of working out what is between samples, cut off to a few points by a Kaiser window
    private static float[] MakeWeights() {
        const double beta = 4.0;
        var weights = new double[Taps];
        double sum = 0;

        for (int i = 0; i < Taps; i++) {
            double distance = Taps / 2.0 - 0.5 - i;   // from the point halfway between the two middle samples
            double sinc = Math.Sin(Math.PI * distance) / (Math.PI * distance);
            double position = 2.0 * (i + 0.5) / Taps - 1.0;
            weights[i] = sinc * BesselI0(beta * Math.Sqrt(1.0 - position * position)) / BesselI0(beta);
            sum += weights[i];
        }

        // So that a steady signal comes out just as steady
        var result = new float[Taps];
        for (int i = 0; i < Taps; i++) result[i] = (float)(weights[i] / sum);
        return result;
    }

    private static double BesselI0(double x) {
        double sum = 1.0, term = 1.0;
        for (int k = 1; term > 1e-12; k++) {
            term *= (x / (2.0 * k)) * (x / (2.0 * k));
            sum += term;
        }
        return sum;
    }
}
