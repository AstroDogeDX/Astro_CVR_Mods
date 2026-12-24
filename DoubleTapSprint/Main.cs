using ABI_RC.Systems.InputManagement.InputModules;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace Astro.DoubleTapSprint;

public class DoubleTapSprint : MelonMod
{
    [HarmonyPatch(typeof(CVRInputModule_XR))]
    private static class MovementPatch
    {
        private static readonly SprintGesture Gesture = new();
        private static int lastFrame = -1;
        private static int sprintFrame = -1;
        private static int lastHand;

        // Isolate XR's contribution after CVR applies deadzones and menu controls.
        [HarmonyPrefix, HarmonyPatch(nameof(CVRInputModule_XR.Update_Movement))]
        private static void BeforeMove(CVRInputModule_XR __instance, out Vector3 __state)
        {
            __state = __instance._inputManager.movementVector;
        }

        [HarmonyPostfix, HarmonyPatch(nameof(CVRInputModule_XR.Update_Movement))]
        private static void AfterMove(CVRInputModule_XR __instance, Vector3 __state,
            int ____sprintMode, int ____selectedHand_Movement)
        {
            int frame = Time.frameCount;
            sprintFrame = -1;
            const int holdMode = 0;
            if (____sprintMode != holdMode || lastFrame != frame - 1 || lastHand != ____selectedHand_Movement)
                Gesture.Reset();

            lastHand = ____selectedHand_Movement;
            lastFrame = frame;
            if (____sprintMode != holdMode) return;

            Vector3 movement = __instance._inputManager.movementVector - __state;
            if (Gesture.Update(movement.x, movement.z, Time.unscaledTime))
                sprintFrame = frame;
        }

        // CVR writes the normal stick-click sprint flag after movement each frame.
        [HarmonyPostfix, HarmonyPatch(nameof(CVRInputModule_XR.Update_Binds))]
        private static void AfterBinds(CVRInputModule_XR __instance)
        {
            if (sprintFrame == Time.frameCount)
                __instance._inputManager.sprint = true;
        }
    }
}
