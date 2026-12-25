using HarmonyLib;
using MelonLoader;
using MelonLoader.Preferences;
using ABI_RC.Core.InteractionSystem;
using ABI_RC.Core.InteractionSystem.Base;
using ABI_RC.Systems.IK;
using UnityEngine;

namespace Astro.SoftSteps;

public sealed class SoftStepsMod : MelonMod
{
    internal const string Version = "0.15.0";
    internal static MelonPreferences_Entry<bool> Enabled;
    internal static MelonPreferences_Entry<float> DurationMs;
    internal static MelonPreferences_Entry<float> StartTimePercent;
    internal static MelonPreferences_Entry<float> HipDurationMs;
    internal static MelonPreferences_Entry<float> LiftPercent;
    internal static MelonPreferences_Entry<bool> SmoothLegRotation;
    internal static MelonPreferences_Entry<bool> HeadBob;
    internal static MelonPreferences_Entry<float> HeadBobIntensity;
    internal static MelonPreferences_Entry<bool> ArmSwing;
    internal static MelonPreferences_Entry<bool> RestingArmsOnly;
    internal static MelonPreferences_Entry<bool> AutoSlide;
    internal static MelonPreferences_Entry<bool> FloatingIdle;
    internal static MelonPreferences_Entry<float> DirectionSmoothingMs;
    internal static MelonPreferences_Entry<bool> DebugLog;

    public override void OnInitializeMelon()
    {
        var settings = MelonPreferences.CreateCategory("SoftSteps", "Soft Steps");
        Enabled = settings.CreateEntry("Enabled", true, "Enabled",
            "Smooth transitions between full-body tracking and walking, running, jumping, falling, flying or swimming.");
        DurationMs = settings.CreateEntry("DurationMs", 320f, "Foot transition time (ms)",
            "Time for both feet to return to tracking, from 100 to 700 ms.");
        StartTimePercent = settings.CreateEntry("StartTimePercent", 80f, "Start time (% of stop time)",
            "Time to join the moving animation, from 50 to 100% of the foot transition time. Lower is quicker.");
        HipDurationMs = settings.CreateEntry("HipDurationMs", 180f, "Hip transition time (ms)",
            "Ease the hips separately from the feet, from 80 to 400 ms.");
        LiftPercent = settings.CreateEntry("LiftPercent", 4f, "Foot lift (% of leg length)",
            "Extra height in the middle of each step, from 0 to 10%. Set to 0 for blending alone.");
        SmoothLegRotation = settings.CreateEntry("SmoothLegRotation", true, "Smooth leg rotation",
            "Ease knee direction and leg twist during steps. Turn off to compare with the game's leg solve.");
        HeadBob = settings.CreateEntry("HeadBob", false, "Avatar head bob (experimental)",
            "Let the avatar's head follow the rhythm of the locomotion animation in VR. The headset view stays tracked.");
        HeadBobIntensity = settings.CreateEntry("HeadBobIntensity", 200f, "Head bob intensity (%)",
            "Requires avatar head bob. 100% uses the original strength, 200% doubles it. Range 0 to 400%.",
            validator: new ValueRange<float>(0f, 400f));
        ArmSwing = settings.CreateEntry("ArmSwing", false, "Swing free arms while moving",
            "Use your avatar's locomotion animation for each free arm. Hands holding pickups stay tracked.");
        RestingArmsOnly = settings.CreateEntry("RestingArmsOnly", false, "Swing only arms resting at your sides",
            "With arm swing enabled, keep raised or extended hands tracked. Each hand is checked separately.");
        AutoSlide = settings.CreateEntry("AutoSlide", true, "Slide when sitting or lying down",
            "Keep your trackers in control when your head is low or both feet stay well above the playspace floor.");
        FloatingIdle = settings.CreateEntry("FloatingIdle", true, "Animate while hovering or floating",
            "Use the avatar's idle pose in flight and water. Lift a foot to track that leg, then lower it to rejoin the animation.");
        DirectionSmoothingMs = settings.CreateEntry("DirectionSmoothingMs", 140f, "Direction smoothing (ms)",
            "Ease changes in animation direction without slowing your movement. Set to 0 to disable, up to 400 ms.");
        DebugLog = settings.CreateEntry("DebugLog", false, "Log locomotion animation checks",
            "Report incoming leg motion and tracking weights after 1.5 seconds of moving. Works with Enabled off too.");

        try
        {
            StepPatch.Pose = AccessTools.FieldRefAccess<IKSystem, HumanPose>("_humanPose");
            HarmonyInstance.PatchAll(typeof(FootPatch));
            HarmonyInstance.PatchAll(typeof(HipPatch));
            HarmonyInstance.PatchAll(typeof(StepPatch));
        }
        catch (Exception e)
        {
            LoggerInstance.Error("Couldn't hook full-body tracking. Soft Steps is inactive. " + e);
            return;
        }

        try
        {
            var held = AccessTools.FieldRefAccess<ControllerRay, Pickupable>("grabbedObject");
            HarmonyInstance.PatchAll(typeof(ArmPatch));
            ArmPatch.HeldObject = held;
        }
        catch (Exception e)
        {
            LoggerInstance.Warning("Arm swing is unavailable. Foot and hip transitions are still active. " + e);
        }

        try
        {
            HarmonyInstance.PatchAll(typeof(DirectionPatch));
        }
        catch (Exception e)
        {
            LoggerInstance.Warning("Direction smoothing is unavailable. " + e);
        }
    }
}
