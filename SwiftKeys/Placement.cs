namespace Astro.SwiftKeys;

internal enum PanelMode { VR, Compact, Expanded }

// Screen offsets on desktop, arc lengths in VR. Positive Y is down.
internal sealed class Placement
{
    // Corner numbers run left to right, top to bottom. Keep the target
    // small enough to leave the nearby Close, Copy and Submit labels clear.
    internal static int Corner(float x, float y, int height)
    {
        const float reach = 36;
        if (x < 0 || y < 0 || x > Panel.Width || y > height) return -1;
        if (Math.Abs(y-height/2) <= 54 && (x <= 18 || x >= Panel.Width-18))
            return x < Panel.Width/2 ? 4 : 5;
        if (Math.Abs(x-Panel.Width/2) <= 54 && (y <= 18 || y >= height-18))
            return y < height/2 ? 6 : 7;
        if (x > reach && x < Panel.Width-reach || y > reach && y < height-reach) return -1;
        return (x > Panel.Width/2 ? 1 : 0) + (y > height/2 ? 2 : 0);
    }

    internal static string Gesture(int corner, bool grip, bool desktop, bool title)
    {
        if (corner >= 0) return "Resize";
        if (grip || (desktop && title)) return "Move";
        return null;
    }

    internal float X { get; private set; }
    internal float Y { get; private set; }
    internal float Size { get; private set; } = 1;
    internal float Horizontal { get; private set; } = 1;
    internal float Vertical { get; private set; } = 1;
    internal float Depth { get; private set; } = 1;
    private float initialHorizontal, initialVertical;

    internal void Shape(float horizontal, float vertical)
    {
        Horizontal = Math.Clamp(horizontal,.55f,1.8f);
        Vertical = Math.Clamp(vertical,.55f,1.8f);
    }

    internal void SetDepth(float depth) => Depth = Math.Clamp(depth,.4f,2f);

    internal static bool FollowRoll(float degrees, float minimum) =>
        degrees > minimum && degrees < 360-minimum;
    private float initialSize, initialDistance;
    internal float GrabX { get; private set; }
    internal float GrabY { get; private set; }

    internal void Set(float x, float y, float size)
    {
        X = Math.Clamp(x,-1f,1f);
        Y = Math.Clamp(y,-1f,1f);
        Size = Math.Clamp(size,.5f,2f);
    }

    internal float LocalX(float x, float width) => (x-X)/(Size*width*Horizontal) + .5f;
    internal float LocalY(float y) => (y-Y)/(Size*Vertical) + .5f;

    // Both renderers crop around their center, keeping the full keyboard's pixel pitch.
    internal float PanelY(float y, int height) => (LocalY(y)-.5f)*Panel.Height + height*.5f;

    internal static float DesktopHeight(float aspect, bool full) =>
        Math.Min(full ? .41f : .105f,.86f*aspect*(full ? Panel.Height : Panel.StripHeight)/(Panel.Width*Layout.Wide));

    internal static float DesktopCenter(float height, bool comms) =>
        comms ? .98f-height*.5f : .02f+height*.5f;

    internal static float Fade(float progress)
    {
        float t = Math.Clamp(progress,0,1);
        return t*t*(3-2*t);
    }

    private float Radius(float x, float y)
    {
        float dx = (x-X) * Panel.Width / Panel.Height;
        float dy = y-Y;
        return MathF.Sqrt(dx*dx + dy*dy);
    }

    internal void Begin(float x, float y)
    {
        GrabX = x-X;
        GrabY = y-Y;
        initialSize = Size;
        initialHorizontal = Horizontal;
        initialVertical = Vertical;
        initialDistance = Math.Max(.01f,Radius(x,y));
    }

    internal void Resize(float x, float y)
    {
        Set(X,Y,initialSize * Radius(x,y)/initialDistance);
    }

    internal void Stretch(int handle, float x, float y)
    {
        if (handle is 4 or 5) Shape(initialHorizontal*(x-X)/GrabX,Vertical);
        else if (handle is 6 or 7) Shape(Horizontal,initialVertical*(y-Y)/GrabY);
        else Resize(x,y);
    }

    // Ray in screen coordinates relative to the unshifted grab point.
    internal void Slide(float x, float y, float z, float dx, float dy, float dz, float width, float height)
    {
        if (Math.Abs(dz) < 1e-6f) return;
        float distance = -z/dz;
        if (distance <= 0) return;
        Set((x+distance*dx)/width,-(y+distance*dy)/height,Size);
    }

    internal const float MaxYaw = 1.48f, MaxPitch = 1.22f;
    internal float Yaw(float width, float radius) => Math.Clamp(X*width/radius,-MaxYaw,MaxYaw);
    internal float Pitch(float height, float radius) => Math.Clamp(Y*height/radius,-MaxPitch,MaxPitch);

    // The grabbed point is tangent to the sphere traced by the panel center.
    // Solve pitch first, then remove the grip's lateral offset from the azimuth.
    internal void MoveTo(float x, float y, float z, float width, float height, float radius)
    {
        float right = GrabX*width, up = -GrabY*height;
        float verticalRadius = MathF.Sqrt(radius*radius + up*up);
        float pitch = MathF.Atan2(up,radius) - MathF.Asin(Math.Clamp(y/verticalRadius,-1f,1f));
        pitch = Math.Clamp(pitch,-MaxPitch,MaxPitch);
        float forward = radius*MathF.Cos(pitch) + up*MathF.Sin(pitch);
        float yaw = MathF.Atan2(x,z) - MathF.Atan2(right,forward);
        yaw = MathF.Atan2(MathF.Sin(yaw),MathF.Cos(yaw));
        Set(Math.Clamp(yaw,-MaxYaw,MaxYaw)*radius/width,pitch*radius/height,Size);
    }

    // Far intersection with the sphere around the eye. The ray origin can
    // be a hand some distance away from the camera.
    internal static float RayDistance(float along, float originSquared, float radiusSquared)
    {
        float discriminant = along*along + radiusSquared - originSquared;
        return discriminant < 0 ? -1 : MathF.Sqrt(discriminant)-along;
    }
}
