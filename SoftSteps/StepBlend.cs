namespace Astro.SoftSteps;

// Reverse along the same curves without picking a new lead foot or restarting a timer.
internal sealed class StepBlend
{
    private const float Stagger = 0.38f;
    private float _progress; // 0 = tracked, 1 = animated
    private bool _leftEarly;

    internal bool InProgress => _progress > 0f && _progress < 1f;
    internal float Left => Foot(_leftEarly);
    internal float Right => Foot(!_leftEarly);

    internal void Reset(bool animated) => _progress = animated ? 1f : 0f;

    internal void Begin(bool animated, bool leftHigher)
    {
        // On the way back, the foot at the far end of the timeline moves first.
        if (!InProgress)
            _leftEarly = animated == leftHigher;
    }

    internal void Advance(bool animated, float delta) =>
        _progress = Math.Clamp(_progress + (animated ? delta : -delta), 0f, 1f);

    private float Foot(bool early)
    {
        float start = early ? 0f : Stagger;
        return 1f - Smooth(Math.Clamp((_progress - start) / (1f - Stagger), 0f, 1f));
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    internal static float Lift(float tracking) => 4f * tracking * (1f - tracking);
}
