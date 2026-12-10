using System.Reflection;
using Astro.BetterUniversalScaling;
using Astro.BetterUniversalScaling.Properties;
using MelonLoader;


[assembly: AssemblyVersion(AssemblyInfoParams.Version)]
[assembly: AssemblyFileVersion(AssemblyInfoParams.Version)]
[assembly: AssemblyInformationalVersion(AssemblyInfoParams.Version)]
[assembly: AssemblyTitle(nameof(Astro.BetterUniversalScaling))]
[assembly: AssemblyCompany(AssemblyInfoParams.Author)]
[assembly: AssemblyProduct(nameof(Astro.BetterUniversalScaling))]

[assembly: MelonInfo(
    typeof(BetterUniversalScalingMod),
    nameof(Astro.BetterUniversalScaling),
    AssemblyInfoParams.Version,
    AssemblyInfoParams.Author,
    downloadLink: "https://github.com/AstroDogeDX/Astro_CVR_Mods"
)]
[assembly: MelonGame("", "ChilloutVR")]
[assembly: MelonPlatform(MelonPlatformAttribute.CompatiblePlatforms.WINDOWS_X64)]
[assembly: MelonPlatformDomain(MelonPlatformDomainAttribute.CompatibleDomains.MONO)]
[assembly: MelonColor(255, 249, 190, 124)]
[assembly: MelonAuthorColor(255, 255, 127, 127)]
[assembly: HarmonyDontPatchAll]

// Lets Mono skip member access checks so the mod can use UniversalScaling's private gesture state.
// Without it the game throws FieldAccessException on the first gesture.
#pragma warning disable SYSLIB0003, CS0618
[assembly: System.Security.Permissions.SecurityPermission(System.Security.Permissions.SecurityAction.RequestMinimum, SkipVerification = true)]
#pragma warning restore SYSLIB0003, CS0618

namespace Astro.BetterUniversalScaling.Properties;
internal static class AssemblyInfoParams
{
    public const string Version = "1.2.0";
    public const string Author = "AstroDoge";
}
