namespace Astro.DoubleTapSprint;

internal sealed class SprintGesture
{
    private const float Push = 0.7f;
    private const float Release = 0.25f;
    private const float Window = 0.35f;

    private enum Phase { Idle, FirstPush, Released, Sprinting }
    private Phase phase;
    private float firstX, firstY, deadline;

    public void Reset() => phase = Phase.Idle;

    public bool Update(float x, float y, float now)
    {
        float lengthSquared = x * x + y * y;
        if (lengthSquared <= Release * Release)
        {
            phase = (phase == Phase.FirstPush || phase == Phase.Released) && now <= deadline
                ? Phase.Released : Phase.Idle;
            return false;
        }

        if (phase == Phase.Sprinting) return true;
        if (phase == Phase.FirstPush || lengthSquared < Push * Push)
            return false;

        if (phase == Phase.Released && now <= deadline)
        {
            // Within 45 degrees of the first push, including diagonal taps.
            float dot = x * firstX + y * firstY;
            float firstSquared = firstX * firstX + firstY * firstY;
            if (dot > 0 && 2 * dot * dot >= firstSquared * lengthSquared)
            {
                phase = Phase.Sprinting;
                return true;
            }
        }

        firstX = x;
        firstY = y;
        deadline = now + Window;
        phase = Phase.FirstPush;
        return false;
    }
}
