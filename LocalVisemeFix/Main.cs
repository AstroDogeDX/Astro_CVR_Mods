using System.Reflection;
using System.Reflection.Emit;
using ABI_RC.Systems.Communications.Settings;
using ABI_RC.Systems.LipSync;
using ABI_RC.Systems.LipSync.Modules;
using HarmonyLib;
using MelonLoader;

namespace Astro.LocalVisemeFix;

public class LocalVisemeFix : MelonMod
{
    [HarmonyPatch]
    private static class LipSyncPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(CVRLipSyncManager), "IsPipelineActive");
            yield return AccessTools.Method(typeof(CVRLipSyncVisemes), "IsAudioFrameActive");
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var getter = AccessTools.PropertyGetter(typeof(Comms_SettingsHandler), "InputDeviceSensitivity");
            var reads = code.Where(i => i.Calls(getter)).ToList();
            if (reads.Count != 1)
            {
                MelonLogger.Warning($"Unexpected sensitivity logic in {original.Name}. Leaving it unchanged.");
                return code;
            }

            // Only the local mic branch reads this setting. Match the remote threshold
            // and keep the original branch labels, mute checks and TTS handling.
            reads[0].opcode = OpCodes.Ldc_I4;
            reads[0].operand = 99;
            return code;
        }
    }
}
