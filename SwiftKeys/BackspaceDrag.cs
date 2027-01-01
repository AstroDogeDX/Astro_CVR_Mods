namespace Astro.SwiftKeys;

// Measure from the original press so reversing the gesture restores exact
// text, capitalization, whitespace, swipe state and alternative choices.
internal sealed class BackspaceDrag
{
    private const float WordStep = 1.25f * Layout.Pitch;
    private Editor original;
    private readonly float origin;
    private int words;

    internal BackspaceDrag(Editor original, float origin)
    {
        this.original = original.Snapshot();
        this.origin = origin;
    }

    internal bool Active { get; private set; }
    internal bool PauseRepeat { get; private set; }

    internal void Repeat(Editor current) => original = current.Snapshot();

    internal Editor Update(float x)
    {
        float distance = origin-x;
        // Pause repeat at the original distance while the user starts a drag.
        PauseRepeat = Active || distance >= .4f * Layout.Pitch;
        float travel = distance/WordStep;
        if (!Active && travel < .85f) return null;
        Active = true;
        // A small dead band keeps controller jitter from oscillating at a boundary.
        int next = Math.Max(0,(int)MathF.Floor(travel + .15f));
        if (next < words) next = Math.Min(words,Math.Max(0,(int)MathF.Floor(travel + .40f)));
        if (next == words) return null;
        words = next;
        var preview = original.Snapshot();
        preview.DeleteWords(words);
        return preview;
    }
}
