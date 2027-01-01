namespace Astro.SwiftKeys;

// Each ray owns its button lifetime. Only a single uninterrupted letter
// press may replace its immediate tap with a predicted word.
internal sealed class KeyPointer
{
    private const float SwipeDistance = 1f, FlickDistance = .6f;
    private const float ScrubStart = .9f, ScrubStep = .5f, ScrubSlack = .12f;
    internal float SwipeX, SwipeY;
    internal string Hover, Held;
    internal int Corner = -1, DragCorner = -1;
    internal bool GripDrag;
    internal float Last = float.NegativeInfinity, Repeat;
    internal BackspaceDrag Back;
    internal bool Dragging => Held is "Move" or "Resize";
    internal bool Selecting => Held == "Preview";
    internal int SelectionAnchor;
    internal bool Extending;
    internal bool Scrubbing { get; private set; }
    private int scrubSteps;
    internal bool Exclusive => Dragging || Selecting || Scrubbing || Back?.Active == true;
    internal Editor Initial;
    internal string Trace;
    internal bool Upper, Swiping;
    internal float OriginX, OriginY;
    private bool canFlick;

    internal void Begin(string key, float x, float y, Editor initial, bool upper)
    {
        Release();
        Held = key;
        SwipeX = OriginX = x;
        SwipeY = OriginY = y;
        Initial = initial;
        Upper = upper;
        canFlick = initial != null && Layout.SymbolHint(key,false) != null;
        if (initial != null && !canFlick && key != "Space") Trace = key;
    }

    // Low-pass small tracking errors but limit lag on fast strokes and turns.
    internal void SmoothSwipe(float x, float y, float elapsed, bool release)
    {
        float dx = x-SwipeX, dy = y-SwipeY;
        float distance = MathF.Sqrt(dx*dx + dy*dy);
        float lag = release ? 0 : MathF.Exp(-elapsed/.018f);
        if (distance > 0) lag = Math.Min(lag,.18f*Layout.Pitch/distance);
        SwipeX = x - dx*lag;
        SwipeY = y - dy*lag;
    }

    internal Editor ScrubSpace(float x, bool overSpace, bool release)
    {
        if (Held != "Space" || Initial == null) return null;
        float travel = (x-OriginX)/Layout.Pitch;
        if (!Scrubbing && (release || !overSpace || Math.Abs(travel) < ScrubStart)) return null;
        Scrubbing = true;
        // Crossing the buffer moves exactly one character. Require a little
        // extra travel to reverse a step near a boundary.
        float distance = Math.Abs(travel);
        int count = Math.Max(0,1+(int)MathF.Floor((distance-ScrubStart)/ScrubStep));
        if (Math.Sign(travel) == Math.Sign(scrubSteps) && count < Math.Abs(scrubSteps))
            count = Math.Min(Math.Abs(scrubSteps),Math.Max(0,
                1+(int)MathF.Floor((distance+ScrubSlack-ScrubStart)/ScrubStep)));
        int steps = Math.Sign(travel)*count;
        if (steps == scrubSteps) return null;
        scrubSteps = steps;
        var preview = Initial.Snapshot();
        preview.Scrub(steps);
        return preview;
    }

    // The base character was entered on press. Replace it once, only if no other
    // input has invalidated this hand's pre-press draft.
    internal Editor FlickSymbol(float x, float y)
    {
        if (!canFlick || Initial == null) return null;
        float down = (y-OriginY)/Layout.RowHeight;
        float sideways = Math.Abs(x-OriginX)/Layout.Pitch;
        if (down < FlickDistance || down < sideways) return null;
        var result = Initial;
        result.TypeKey(Held,true,false);
        CancelPrediction();
        return result;
    }

    internal bool Track(float x, float y, string key)
    {
        if (Initial == null || canFlick || Held == "Space") return false;
        if (!Swiping)
        {
            float dx = (x-OriginX)/Layout.Pitch, dy = (y-OriginY)/Layout.RowHeight;
            if (key == Held || key == null || dx*dx+dy*dy < SwipeDistance*SwipeDistance) return false;
            Swiping = true;
        }
        if (key != null && Trace[^1] != key[0] && Trace.Length < 64) Trace += key;
        return true;
    }

    internal Editor FinishSwipe(Predictor predictor, bool caps)
    {
        var initial = Initial;
        var path = Trace;
        bool upper = Upper;
        Release();
        return predictor != null && initial != null && path?.Length >= 3 &&
            initial.Swipe(predictor,path,upper,caps) ? initial : null;
    }

    internal void CancelPrediction()
    {
        Scrubbing = false;
        scrubSteps = 0;
        Initial = null;
        canFlick = false;
        Trace = null;
        Swiping = false;
        Back = null;
    }

    internal void Release()
    {
        CancelPrediction();
        Held = null;
        Extending = false;
        GripDrag = false;
        DragCorner = -1;
    }

    internal void Clear()
    {
        Release();
        Hover = null;
        Corner = -1;
        Last = float.NegativeInfinity;
    }
}
