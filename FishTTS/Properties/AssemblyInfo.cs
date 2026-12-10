using System.Reflection;
using Astro.FishTTS;
using Astro.FishTTS.Properties;
using MelonLoader;


[assembly: AssemblyVersion(AssemblyInfoParams.Version)]
[assembly: AssemblyFileVersion(AssemblyInfoParams.Version)]
[assembly: AssemblyInformationalVersion(AssemblyInfoParams.Version)]
[assembly: AssemblyTitle(nameof(Astro.FishTTS))]
[assembly: AssemblyCompany(AssemblyInfoParams.Author)]
[assembly: AssemblyProduct(nameof(Astro.FishTTS))]

[assembly: MelonInfo(
    typeof(FishTTS),
    nameof(Astro.FishTTS),
    AssemblyInfoParams.Version,
    AssemblyInfoParams.Author,
    downloadLink: "https://github.com/AstroDogeDX/Astro_CVR_Mods"
)]
[assembly: MelonGame("", "ChilloutVR")]
[assembly: MelonPlatform(MelonPlatformAttribute.CompatiblePlatforms.WINDOWS_X64)]
[assembly: MelonPlatformDomain(MelonPlatformDomainAttribute.CompatibleDomains.MONO)]
[assembly: VerifyLoaderVersion(0, 6, 1, true)]
[assembly: MelonColor(255, 124, 190, 249)]
[assembly: MelonAuthorColor(255, 255, 127, 127)]
[assembly: MelonAdditionalCredits(AssemblyInfoParams.Kafeijao)]
[assembly: MelonOptionalDependencies("Microsoft.Win32.Registry", "UIExpansionKit")]

namespace Astro.FishTTS.Properties;
internal static class AssemblyInfoParams {
    public const string Version = "1.0.0";
    public const string Author = "AstroDoge";
    public const string Kafeijao = "kafeijao";
}
