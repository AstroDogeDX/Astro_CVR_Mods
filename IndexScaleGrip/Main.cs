using ABI_RC.Core.Savior;
using ABI_RC.Systems.AvatarScaling;
using ABI_RC.Systems.InputManagement;
using ABI_RC.Systems.InputManagement.XR;
using Astro.IndexScaleGrip.Properties;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace Astro.IndexScaleGrip;

public class IndexScaleGrip : MelonMod
{
    public override void OnInitializeMelon()
    {
        MelonLogger.Msg($"Loaded! {AssemblyInfoParams.Version}");
    }

    [HarmonyPatch]
    public class HarmonyPatches
    {
        // The game's setting for how hard an Index controller has to be gripped to grab things, 0-100
        private const string IndexGripStrengthSetting = "ControlIndexGripStrength";
        private const int IndexGripStrengthDefault = 50;

        // What the game's universal scaling gesture asks of every controller
        private const float VanillaScaleGripThreshold = 0.5f;

        // Stops a grab strength of 0 from counting an idle hand as gripping
        private const float MinScaleGripThreshold = 0.05f;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(UniversalScaling), nameof(UniversalScaling.IsGripping))]
        public static bool before_UniversalScaling_IsGripping(ref bool __result)
        {
            CVRInputManager input = CVRInputManager.Instance;
            CVRSettings settings = MetaPort.Instance != null ? MetaPort.Instance.settings : null;
            if (input == null || settings == null) return true;

            // Never stricter than the game's own gesture, so a firm grab strength doesn't make scaling harder
            float indexThreshold = Mathf.Clamp(
                settings.GetSettingsInt(IndexGripStrengthSetting, IndexGripStrengthDefault) / 100f,
                MinScaleGripThreshold, VanillaScaleGripThreshold);

            // Each hand is checked on its own, so an Index controller can be used next to a different one
            float leftThreshold = input._leftController == eXRControllerType.Index ? indexThreshold : VanillaScaleGripThreshold;
            float rightThreshold = input._rightController == eXRControllerType.Index ? indexThreshold : VanillaScaleGripThreshold;

            __result = input.gripLeftValue > leftThreshold && input.gripRightValue > rightThreshold;
            return false;
        }
    }
}
