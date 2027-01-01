# Dithered Lookalikes

Dithered Lookalikes blends a visible lookalike into the full avatar when it finishes loading. It also blends in both directions at the distance hider boundary. If the avatar loads outside the visible range, the lookalike stays until the player comes close enough. The game chooses the distance and which players qualify. Enable distance hiding and lookalikes in ChilloutVR.

## Settings

`SkipDefaultProfile` defaults to `true`. On each swap the mod compares synced, profile-saveable AAS menu values with the avatar's published defaults. Matching values and avatars without AAS use the game's instant switch. Core, local, read-only and detected parameter stream targets are ignored. Disable this option to blend regardless of profile.

The mod checks once per swap and only fades when it confirms a difference greater than 0.0001. Missing or unreadable values are ignored. CVR pauses settings updates while a player is hidden, so a recent change can arrive too late for that swap.

The display name is Dithered Lookalikes. The internal `[SoftSwap]` preference section keeps your previous settings. Install only `DitheredLookalikes.dll` and remove any previous `SoftSwap.dll` from Mods.

In the Dithered Lookalikes category of MelonPreferences, `Enabled` turns blending on or off. `DurationMs` defaults to 300 and is clamped to 50–1000. The duration starts when the incoming mesh is ready.

`EnvironmentLighting` controls how strongly the room affects the transition. New installations default to `1`, the strongest correction. Existing preferences are preserved. Set it to `0` for the previous brightness. The setting applies to both rendering modes.

`ReflectiveMaterials` defaults to `true`. For recognized full-avatar materials the dither reconstructs the finish using metallic and smoothness values, metallic maps, reflection cubemaps or matcap textures. When a metallic material lacks its own cube, DitheredLookalikes uses the strongest nearby reflection probe or the scene default. Standard metallic maps use red and alpha. Poiyomi Mochie maps use red for metallic, green for smoothness, and blue for reflection visibility by default. DitheredLookalikes reads channel overrides, inversion, tint, and strength when exposed. It selects the first active supported matcap, including numbered Poiyomi layers 2–4, with its own mask and blend settings. These slots skip the extra material pass so it cannot overwrite the finish with plain color. Set this option to `false` to compare with the prior rendering path.

Locked or custom shaders may hide their settings. Matcap blending, UV transforms, multiple reflection layers and procedural effects can differ. For troubleshooting, enable `LogFinishes` temporarily. The next full-avatar swap records shader names, bound texture slots larger than four pixels, dimensions, and detected strengths in the Unity `Player.log`. Logging is off by default.

## What to expect

Only skinned meshes on the full avatar participate in the fade. Static accessories and particle systems switch with the game. The lookalike uses CVR's own mesh renderer because the game skins it separately.

Dithered Lookalikes samples the light probe or ambient lighting and nearby lights at the outgoing model once per swap. The lighting correction applies to reflections, matcaps and emission as well as the base color. During the blend it limits HDR peaks and reduces extreme color casts from individual light sources. The sample stays fixed during the transition. This approximation does not trace shadows or reproduce every custom shader. After the transition the game renders the model normally.

The outgoing pose follows the player for the duration of the blend. The incoming mesh stays animated. A complementary screen-space pattern gradually exchanges their pixels. Crossing back during the fade reverses the coverage.

Set `OriginalMaterials` to `true` (default) to layer the original base shader pass for each model over the base dither on Direct3D 11. The dither stays visible where the camera skips the extra pass or a shader writes no depth. The temporary render targets cost GPU time and memory per camera during a transition. Lighting and shadows can differ from the regular scene. Outlines, transparency and vertex effects may look different during the fade.

Set `OriginalMaterials` to `false` for the lighter base dither alone. Both modes use the corrected skinned mesh transform. The setting applies to the next transition.

Particles and trails switch normally. Capturing a heavily skinned avatar can cost a frame. Offscreen players and players without a lookalike asset use the regular game behavior.

## Build

Build `DitheredLookalikes.csproj` with the repository's managed references and CVRPATH. The DLL includes the compiled Windows shader bundle. Only shader changes need a Unity rebuild. Run `./Shader/Build.ps1 -TestPlayer` with Unity 6000.3.26f1, then rebuild the DLL. The script checks `.unity-cache/6000.3.26f1/Editor/Unity.exe` in the repository first, then the Unity Hub installation. The cache is ignored by Git. Supply `-Unity` with the full path to Unity.exe for a custom installation. The test builds a standalone Direct3D 11 player, loads the bundle from memory, measures pixel coverage in both directions with the extra pass enabled, disabled and deliberately suppressed, and checks material restoration, skinned mesh scale the response to changes in lighting, and masked metallic and matcap finishes in both directions. If ChilloutVR changes Unity versions, match its Player.log before rebuilding.

## In-game checks

1. Let a nearby full avatar load with the lookalike already visible. Check the initial blend. Watch a remote player whose lookalike has a different silhouette. Cross the distance boundary in both directions, then reverse during a longer fade.
2. Check both eyes in VR and a mirror. Look for missing geometry or a solid frame at the boundary.
3. Disable Dithered Lookalikes mid-blend, then repeat with an avatar change and a player leaving. Check for leftover meshes or materials.
