using System.Reflection;
using Astro.DitheredLookalikes;
using MelonLoader;

[assembly: AssemblyVersion(DitheredLookalikesMod.Version)]
[assembly: AssemblyFileVersion(DitheredLookalikesMod.Version)]
[assembly: AssemblyTitle("Dithered Lookalikes")]
[assembly: AssemblyCompany("AstroDoge")]
[assembly: AssemblyProduct("Dithered Lookalikes")]
[assembly: AssemblyMetadata("HotReload", "true")]
[assembly: MelonInfo(typeof(DitheredLookalikesMod), "Dithered Lookalikes", DitheredLookalikesMod.Version, "AstroDoge",
    downloadLink: "https://github.com/AstroDogeDX/Astro_CVR_Mods")]
[assembly: MelonGame("", "ChilloutVR")]
[assembly: MelonPlatform(MelonPlatformAttribute.CompatiblePlatforms.WINDOWS_X64)]
[assembly: MelonPlatformDomain(MelonPlatformDomainAttribute.CompatibleDomains.MONO)]
[assembly: MelonColor(255, 249, 190, 124)]
[assembly: MelonAuthorColor(255, 255, 127, 127)]
[assembly: HarmonyDontPatchAll]
