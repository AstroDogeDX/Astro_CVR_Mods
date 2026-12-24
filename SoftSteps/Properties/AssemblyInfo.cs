using System.Reflection;
using Astro.SoftSteps;
using MelonLoader;

[assembly: AssemblyVersion(SoftStepsMod.Version)]
[assembly: AssemblyFileVersion(SoftStepsMod.Version)]
[assembly: AssemblyTitle(nameof(Astro.SoftSteps))]
[assembly: AssemblyCompany("AstroDoge")]
[assembly: AssemblyProduct(nameof(Astro.SoftSteps))]
[assembly: MelonInfo(typeof(SoftStepsMod), nameof(Astro.SoftSteps), SoftStepsMod.Version, "AstroDoge",
    downloadLink: "https://github.com/AstroDogeDX/Astro_CVR_Mods")]
[assembly: MelonGame("", "ChilloutVR")]
[assembly: MelonPlatform(MelonPlatformAttribute.CompatiblePlatforms.WINDOWS_X64)]
[assembly: MelonPlatformDomain(MelonPlatformDomainAttribute.CompatibleDomains.MONO)]
[assembly: MelonColor(255, 249, 190, 124)]
[assembly: MelonAuthorColor(255, 255, 127, 127)]
[assembly: HarmonyDontPatchAll]
