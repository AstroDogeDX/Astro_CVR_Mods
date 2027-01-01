using ABI_RC.Core.Player;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.Savior;
using ABI_RC.Systems.IK;
using ABI_RC.Systems.InputManagement;
using HarmonyLib;
using UnityEngine;

namespace Astro.SwiftKeys;

// A separate world transform avoids shearing the rotated surface under
// the stock view's non-uniform scale. Only SwiftKeys uses this transform.
internal sealed class KeyboardPose
{
    private readonly Transform reference;
    private readonly Transform anchor;
    private Vector3 localEye, localUp;
    private bool hasEye;
    private float settleUntil;
    private Vector3 eye;
    private Quaternion basis;
    private float width, height, radius, reach, scrollTime = -1;
    private readonly float scale;
    private readonly Transform menuOffset, keyboardOffset, keyboardRoot;
    private readonly float distanceDelta;
    private Vector3 origin;
    private Quaternion orientation;
    private bool grabbed;
    private bool vr;
    private readonly bool comms, expanded;

    internal KeyboardPose(Transform reference, Transform anchor, float scale, bool mainMenu, bool comms, PanelMode mode)
    {
        this.reference = reference;
        this.anchor = anchor;
        this.scale = scale;
        this.comms = comms;
        expanded = mode == PanelMode.Expanded;
        settleUntil = Time.unscaledTime + .35f;
        var keyboard = CVRKeyboardPositionHelper.Instance;
        if (keyboard) keyboardRoot = keyboard.transform;
        if (!mainMenu) return;
        var menu = CVRMainMenuPositionHelper.Instance;
        if (!menu || !keyboard) return;
        // Match Tinyboard's menu-relative origin without modifying CVR's transforms.
        var offset = AccessTools.Field(typeof(MenuPositionHelperBase),"_offsetTransform");
        var distance = AccessTools.PropertyGetter(typeof(MenuPositionHelperBase),"MenuDistanceModifier");
        if (offset == null || distance == null) return;
        menuOffset = offset.GetValue(menu) as Transform;
        keyboardOffset = offset.GetValue(keyboard) as Transform;
        distanceDelta = (float)distance.Invoke(keyboard,null) - (float)distance.Invoke(menu,null);
    }

    // Reflowing the keys after stretching an edge must not recapture head pose.
    internal void KeepFrame(KeyboardPose previous)
    {
        localEye = previous.localEye;
        localUp = previous.localUp;
        hasEye = previous.hasEye;
        settleUntil = previous.settleUntil;
    }

    // Capture the eye relative to the menu as it opens and while moving.
    // Once released, leaning or turning the head alone won't move the keys.
    private bool Frame(bool moving)
    {
        if (!reference || !anchor) return false;
        var port = MetaPort.Instance;
        vr = port && port.isUsingVr;
        origin = reference.position;
        orientation = reference.rotation;
        if (vr && menuOffset && keyboardOffset && keyboardRoot)
        {
            var delta = menuOffset.rotation * Quaternion.Inverse(keyboardOffset.rotation);
            // Fixed menu-local adjustments are independent of temporary grip moves
            // and keyboard resizing. Resolve the mode again after a VR switch.
            var offset = SwiftKeysMod.MenuOffset(true);
            offset.z += distanceDelta;
            origin = menuOffset.position + menuOffset.rotation * (offset * keyboardRoot.lossyScale.x)
                + delta * (origin-keyboardOffset.position);
            orientation = delta * orientation;
        }
        var scale = reference.lossyScale;
        width = Mathf.Abs(scale.x);
        height = Mathf.Abs(scale.y);
        if (width < 1e-6f || height < 1e-6f) return false;
        if (!vr || moving || !hasEye || Time.unscaledTime < settleUntil)
        {
            var player = PlayerSetup.Instance;
            var camera = player ? player.activeCam : null;
            if (!vr)
            {
                hasEye = false;
                if (!camera) return false;
                var screen = camera.transform;
                basis = screen.rotation;
                radius = Vector3.Dot(origin-screen.position,screen.forward);
                // Comms stays above the chat feed. Menu fields stay below the menu.
                radius = Mathf.Max(radius,camera.nearClipPlane*4);
                float fraction = Placement.DesktopHeight(camera.aspect,expanded);
                float center = Placement.DesktopCenter(fraction,comms);
                var adjustment = expanded && keyboardRoot
                    ? SwiftKeysMod.MenuOffset(false)*keyboardRoot.lossyScale.x : Vector3.zero;
                // Project the dock at the adjusted distance so Z doesn't shift
                // the keyboard off the screen. Keep key size independent of depth.
                origin = camera.ViewportToWorldPoint(new Vector3(.5f,center,radius));
                var top = camera.ViewportToWorldPoint(new Vector3(.5f,center+fraction,radius));
                float unit = (top-origin).magnitude/(expanded ? Panel.Height : Panel.StripHeight);
                width = Panel.Width*unit;
                height = Panel.Height*unit;
                orientation = basis;
                if (expanded)
                {
                    // Keep the header reachable even with offsets saved for the opposite edge.
                    float minDepth = radius * Mathf.Max(fraction, fraction*Panel.Width*Layout.Wide/(Panel.Height*camera.aspect));
                    radius = Mathf.Max(radius+adjustment.z,Mathf.Max(minDepth,camera.nearClipPlane*2));
                    var middle = camera.ViewportToWorldPoint(new Vector3(.5f,.5f,radius));
                    float screenHeight = 2*(camera.ViewportToWorldPoint(new Vector3(.5f,1,radius))-middle).magnitude;
                    float maxX = Mathf.Max(0,(screenHeight*camera.aspect-width*Layout.Wide)*.5f);
                    float maxY = Mathf.Max(0,(screenHeight-height)*.5f);
                    origin = middle + basis * new Vector3(Mathf.Clamp(adjustment.x,-maxX,maxX),
                        Mathf.Clamp((center-.5f)*screenHeight+adjustment.y,-maxY,maxY),0);
                }
                return unit > 0;
            }
            if (camera)
            {
                var toMenu = origin-camera.transform.position;
                var inverse = Quaternion.Inverse(orientation);
                localEye = inverse * -toMenu / width;
                // Carry the camera's up axis onto the menu's viewing direction.
                // Unlike a world-up projection this also works when lying sideways.
                var head = camera.transform;
                var up = head.up;
                if (IKSystem.Instance &&
                    !Placement.FollowRoll(head.localEulerAngles.z,port.settings.GetSettingsFloat("GeneralMinimumMenuTilt",0)))
                {
                    var level = Vector3.ProjectOnPlane(IKSystem.Instance.GetPlaySpaceUp(),head.forward);
                    if (level.sqrMagnitude > .0001f) up = level.normalized;
                }
                localUp = inverse * (Quaternion.FromToRotation(head.forward,toMenu.normalized) * up);
                hasEye = true;
                if (moving) settleUntil = 0;
            }
        }
        if (!hasEye) return false;
        eye = origin + orientation * (localEye*width);
        var forward = origin-eye;
        radius = forward.magnitude;
        if (radius < width*.02f) return false;
        basis = Quaternion.LookRotation(forward,orientation*localUp);
        return true;
    }

    internal void Sync(Placement placement)
    {
        if (!reference || !anchor) return;
        if (Frame(false)) Apply(placement);
        else
        {
            anchor.SetPositionAndRotation(reference.TransformPoint(placement.X,-placement.Y,0),reference.rotation);
            anchor.localScale = Vector3.Scale(reference.lossyScale,Factors(placement));
        }
    }

    private Vector3 Factors(Placement p) =>
        new Vector3(p.Horizontal*Layout.Wide/scale,p.Vertical,p.Vertical)*p.Size;

    private Vector3 DesktopOrigin(Placement p) =>
        origin + basis * (Vector3.forward * (radius*(p.Depth-1)));

    private void Apply(Placement placement)
    {
        var rotation = orientation;
        var center = origin;
        if (!vr)
        {
            center = DesktopOrigin(placement) + basis * new Vector3(placement.X*width,-placement.Y*height,0);
        }
        else if (placement.X != 0 || placement.Y != 0 || placement.Depth != 1)
        {
            float distance = radius*placement.Depth;
            float pitch = placement.Pitch(height,distance);
            float yaw = placement.Yaw(width,distance);
            rotation = basis * Quaternion.Euler(pitch*Mathf.Rad2Deg,yaw*Mathf.Rad2Deg,0);
            center = eye + rotation * (Vector3.forward*distance);
        }
        // Both pointer rays and LateUpdate can request the same pose.
        if (anchor.position != center || anchor.rotation != rotation)
            anchor.SetPositionAndRotation(center,rotation);
        var dimensions = Vector3.Scale(new Vector3(width,height,height),Factors(placement));
        if (anchor.localScale != dimensions) anchor.localScale = dimensions;
    }

    internal void BeginMove() => grabbed = false;

    internal void Move(Placement placement, Ray pointer)
    {
        if (!Frame(true)) return;
        float change = 0;
        if (scrollTime != Time.unscaledTime && CVRInputManager.Instance != null)
        {
            scrollTime = Time.unscaledTime;
            float scroll = CVRInputManager.Instance.scrollValue;
            change = vr ? Mathf.Clamp(scroll*20,-1,1)*Time.unscaledDeltaTime : Mathf.Clamp(scroll,-1,1)*.1f;
        }
        float dx = placement.GrabX*width, dy = placement.GrabY*height;
        if (!vr)
        {
            placement.SetDepth(placement.Depth+change);
            // The menu may be tilted. Slide its grabbed point in a screen-parallel
            // plane so even a grab at the far side of the title stays under the mouse.
            var grab = DesktopOrigin(placement) + orientation * new Vector3(dx,-dy,0);
            var inverse = Quaternion.Inverse(basis);
            var start = inverse * (pointer.origin-grab);
            var direction = inverse * pointer.direction;
            placement.Slide(start.x,start.y,start.z,direction.x,direction.y,direction.z,width,height);
            return;
        }
        var offset = pointer.origin-eye;
        float currentReach = offset.magnitude;
        if (grabbed) change += (currentReach-reach)/radius;
        grabbed = true;
        reach = currentReach;
        // Keep a forward ray intersection even when the stick pulls the
        // keyboard all the way back to an outstretched controller.
        float minimum = (currentReach + width*.03f)/radius;
        placement.SetDepth(Mathf.Max(minimum,placement.Depth+change));
        float target = radius*placement.Depth;
        float distance = Placement.RayDistance(Vector3.Dot(offset,pointer.direction),offset.sqrMagnitude,
            target*target + dx*dx + dy*dy);
        if (distance <= 0) return;
        var point = Quaternion.Inverse(basis) * (pointer.GetPoint(distance)-eye);
        placement.MoveTo(point.x,point.y,point.z,width,height,target);
        // Project immediately synchronizes the new pose before hit testing.
    }

    internal bool Project(Placement placement, Ray pointer, out float distance, out Vector3 point)
    {
        Sync(placement);
        point = default;
        distance = -1;
        if (!reference || !anchor || !reference.gameObject.activeInHierarchy || width < 1e-6f || height < 1e-6f)
            return false;
        if (!new Plane(anchor.forward,anchor.position).Raycast(pointer,out distance)) return false;
        // Convert the actual rotated hit back into the existing placement units.
        var local = anchor.InverseTransformPoint(pointer.GetPoint(distance));
        point = Vector3.Scale(local,Factors(placement)) + new Vector3(placement.X,-placement.Y,0);
        return true;
    }
}
