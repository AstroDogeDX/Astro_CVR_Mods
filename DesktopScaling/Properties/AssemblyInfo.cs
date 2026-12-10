using System.Reflection;
using Astro.DesktopScaling;
using Astro.DesktopScaling.Properties;
using MelonLoader;


[assembly: AssemblyVersion(AssemblyInfoParams.Version)]
[assembly: AssemblyFileVersion(AssemblyInfoParams.Version)]
[assembly: AssemblyInformationalVersion(AssemblyInfoParams.Version)]
[assembly: AssemblyTitle(nameof(Astro.DesktopScaling))]
[assembly: AssemblyCompany(AssemblyInfoParams.Author)]
[assembly: AssemblyProduct(nameof(Astro.DesktopScaling))]

[assembly: MelonInfo(
    typeof(DesktopScalingMod),
    nameof(Astro.DesktopScaling),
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

namespace Astro.DesktopScaling.Properties;
internal static class AssemblyInfoParams
{
    public const string Version = "1.3.0";
    public const string Author = "AstroDoge";
}
