namespace Astro.FishTTS;

/// <summary>Where one reader (the voice chat, or the speaker we listen on) is in the audio of a <see cref="LiveVoiceSession"/>.</summary>
internal sealed class LiveCursor {
    internal int Position;
    internal bool Playing;
    internal bool Started;
}

/// <summary>
/// One message being spoken live: the audio from Fish Audio is pushed in as it arrives, and is read out at the pace the game's voice chat
/// wants it. Audio is kept at 48 kHz, which is what the game's voice chat runs at. It's all in memory for the length of the message, so
/// any number of readers can follow along at their own pace, each with a <see cref="LiveCursor"/>.
/// All of it can be used from any thread.
/// </summary>
internal sealed class LiveVoiceSession {

    public const int SampleRate = 48000;

    /// <summary>The game's voice chat sends 20 ms at a time.</summary>
    public const int FrameSamples = 960;

    /// <summary>The sample rate of the pcm that is pushed in, it is upsampled to <see cref="SampleRate"/>.</summary>
    public const int InputSampleRate = SampleRate / 2;

    private readonly object gate = new();
    private readonly Upsampler2x upsampler = new();
    private readonly List<short> scratch = new();
    private readonly CancellationTokenSource cancellation = new();
    private readonly int prebufferSamples;
    private readonly int rebufferSamples;

    private short[] samples = new short[SampleRate * 10];
    private int count;
    private byte carry;
    private bool hasCarry;
    private short[] readScratch = new short[0];

    /// <summary>The voice chat's place in the audio.</summary>
    public LiveCursor Transmit { get; } = new();

    /// <summary>The place of whoever is listening along on this machine.</summary>
    public LiveCursor Monitor { get; } = new();

    /// <summary>No more audio is coming, what's there is all there is.</summary>
    public bool Finished { get; private set; }

    public bool Cancelled => cancellation.IsCancellationRequested;

    /// <summary>Cancelled along with the session, so whatever is making the audio can stop too.</summary>
    public CancellationToken Token => cancellation.Token;

    public double DurationSeconds {
        get { lock (gate) return (double)count / SampleRate; }
    }

    /// <param name="prebufferMs">How much audio has to be in before it starts being read, and when it ran out. This is what the
    /// jumpiness of the connection is smoothed with, at the cost of the same amount of delay.</param>
    public LiveVoiceSession(int prebufferMs) {
        prebufferSamples = Math.Max(0, prebufferMs) * SampleRate / 1000;
        // After running dry a smaller refill will do, but not so small that it runs dry again immediately
        rebufferSamples = Math.Max(FrameSamples * 2, prebufferSamples / 2);
    }

    /// <summary>
    /// Adds raw mono 16 bit little endian pcm at <see cref="InputSampleRate"/>. The pieces are allowed to end half way through a sample.
    /// </summary>
    public void Push(byte[] pcm) {
        if (pcm == null || pcm.Length == 0) return;

        lock (gate) {
            if (Finished) return;

            // The half sample that was left over from the last piece goes in front of this one
            byte[] data = pcm;
            if (hasCarry) {
                data = new byte[pcm.Length + 1];
                data[0] = carry;
                Buffer.BlockCopy(pcm, 0, data, 1, pcm.Length);
            }

            int sampleCount = data.Length / 2;
            var input = new short[sampleCount];
            for (int i = 0; i < sampleCount; i++) {
                input[i] = (short)(data[2 * i] | (data[2 * i + 1] << 8));
            }

            hasCarry = (data.Length & 1) == 1;
            if (hasCarry) carry = data[data.Length - 1];

            scratch.Clear();
            upsampler.Push(input, sampleCount, scratch);
            Append();
        }
    }

    /// <summary>There's no more audio coming.</summary>
    public void Finish() {
        lock (gate) {
            if (Finished) return;
            scratch.Clear();
            upsampler.Flush(scratch);
            Append();
            Finished = true;
        }
    }

    /// <summary>Stops everything: readers get nothing more, and whatever is making the audio is told to stop.</summary>
    public void Cancel() {
        lock (gate) {
            Finished = true;
        }
        cancellation.Cancel();
    }

    /// <summary>
    /// Reads audio for a cursor, filling the rest of what was asked for with silence.
    /// </summary>
    /// <param name="requireFull">Whether to wait until all that was asked for is there (the voice chat sends fixed size frames),
    /// or take what there is.</param>
    /// <returns>How many samples of audio there were, 0 when there is nothing to hear (yet).</returns>
    public int Read(LiveCursor cursor, short[] destination, int offset, int wanted, bool requireFull) {
        lock (gate) {
            Array.Clear(destination, offset, wanted);
            if (Cancelled) return 0;

            int available = count - cursor.Position;

            if (!cursor.Playing) {
                // Wait for enough to be in, unless that's all there will ever be
                int needed = cursor.Started ? rebufferSamples : prebufferSamples;
                if (available < needed && !(Finished && available > 0)) return 0;
                if (available <= 0) return 0;
                cursor.Playing = true;
                cursor.Started = true;
            }

            if (available <= 0 || (requireFull && available < wanted && !Finished)) {
                // Ran dry before the end: fill up a bit before carrying on, so it doesn't stutter along one piece at a time
                if (!Finished) cursor.Playing = false;
                return 0;
            }

            int copied = Math.Min(wanted, available);
            Array.Copy(samples, cursor.Position, destination, offset, copied);
            cursor.Position += copied;
            return copied;
        }
    }

    /// <summary>The same as <see cref="Read"/>, as floating point audio between -1 and 1.</summary>
    public int ReadFloats(LiveCursor cursor, float[] destination) {
        if (readScratch.Length < destination.Length) readScratch = new short[destination.Length];

        int copied = Read(cursor, readScratch, 0, destination.Length, requireFull: false);
        for (int i = 0; i < destination.Length; i++) {
            destination[i] = i < copied ? readScratch[i] / 32768f : 0f;
        }
        return copied;
    }

    /// <summary>Everything has been read, or reading has been stopped.</summary>
    public bool IsDrained(LiveCursor cursor) {
        lock (gate) return Cancelled || (Finished && cursor.Position >= count);
    }

    /// <summary>Waits until the voice chat has been given everything, or it has been cancelled.</summary>
    /// <returns>False if it ran out of time first.</returns>
    public bool WaitUntilDrained(TimeSpan timeout) {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (!IsDrained(Transmit)) {
            if (DateTime.UtcNow >= deadline) return false;
            Thread.Sleep(10);
        }
        return true;
    }

    // Moves what the upsampler put in the scratch list into the audio, growing it as needed. Call with the lock held.
    private void Append() {
        if (scratch.Count == 0) return;

        if (count + scratch.Count > samples.Length) {
            Array.Resize(ref samples, Math.Max(samples.Length * 2, count + scratch.Count));
        }
        scratch.CopyTo(samples, count);
        count += scratch.Count;
    }
}
