using ABI_RC.Systems.InputManagement;
using ABI_RC.Systems.InputManagement.InputModules;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace Astro.MouseLock;

public class MouseLock : MelonMod
{
    [HarmonyPatch(typeof(CVRInputModule_Keyboard), nameof(CVRInputModule_Keyboard.Update_Binds))]
    private static class KeyboardPatch
    {
        private const float DoubleTapWindow = 0.25f;
        private static float lastPress = float.NegativeInfinity;
        private static bool locked;

        [HarmonyPostfix]
        private static void AfterBinds(CVRInputModule_Keyboard __instance)
        {
            if (CVRInputManager.Controls.MouseAndKeyboard.Interactions.UnlockMouse.WasPressedThisFrame())
            {
                float now = Time.unscaledTime;
                if (now - lastPress < DoubleTapWindow)
                {
                    locked = !locked;
                    lastPress = float.NegativeInfinity;
                }
                else
                {
                    lastPress = now;
                }
            }

            // Leave the game's normal hold behavior intact when unlocked.
            if (locked)
                __instance._inputManager.unlockMouse = true;
        }
    }
}
