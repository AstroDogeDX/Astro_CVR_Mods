# FishTTS

*A text-to-speech module for ChilloutVR's in-game chat, powered by the [Fish Audio](https://fish.audio) API.*

Adds **Fish Audio** to the TTS module list in the chat settings. Messages are generated over Fish Audio's realtime
WebSocket, and the voices come straight from your own Fish Audio account, so there is no hard-coded voice list.

## Setup

1. Make an API key at https://fish.audio/app/api-keys.
2. Open `Mod Settings > FishTTS` in the game's main menu (needs the UI Expansion Kit mod), paste the key into
   `API Key` and hit **Apply and Refresh Voices**.
3. Pick `Fish Audio` as your TTS module, and a voice from your list.

Your voices are fetched in the background, and you can refresh them whenever you want without restarting the game: for
example after cloning a new voice on the website. Submitting a new API key in the settings does the same thing as the button.
Without UI Expansion Kit you can still edit `UserData/FishTTS.cfg` by hand.

## Settings

| Setting | |
|---|---|
| API Key | Your Fish Audio key. Kept in its own `UserData/FishTTS.cfg`, not in the shared `MelonPreferences.cfg`. |
| Model | Choose S2.1 Pro (Free, default), S2.1 Pro (Paid), S3 Pro (Free), S3 Pro (Paid), S2 Pro or Drama 3. Paid models require account credit. |
| Latency | `Balanced` (default), `Normal` (best quality) or `Low` (fastest). It mostly changes how soon the first audio is ready, which doesn't help much here, see the [notes](#notes). |
| Speed / Volume / Temperature | Passed along to the voice. Temperature trades consistency for expressiveness. |
| Max Characters | Longer messages are not spoken, 500 by default. |
| Add Voice by ID | Paste a voice id or `fish.audio/m/...` link and submit it, see [below](#the-quick-menu-page). |

Select **Fish Default** to let the model choose a voice. For [S3 Pro](https://fish.audio/blog/fish-audio-s3-pro/), use
`S3ProFree` (`s3-pro-free`) or `S3Pro` (`s3-pro`) when editing the config by hand.

## The quick menu page

There's a **Fish Audio** tab in the quick menu, which is the easiest way to manage your voices:

- **Click a voice** to use it. That also switches your TTS module to Fish Audio if it wasn't, and the choice is remembered
  like any other TTS setting. The voice in use is marked with a tick.
- **Add Voice** opens the keyboard. Any public voice on Fish Audio can be used with just its id, and the API hands back
  the name. Copy the id (or the whole `fish.audio/m/...` link) from the website and paste it in, or paste several at once.
- **Refresh** loads your voices from Fish Audio again.
- **Hold a saved voice** to remove it, after a confirmation. This only works for voices you saved this way, the voices
  that belong to your account are managed on the website.

Your own voices and the saved ones are listed separately, and show up in the TTS voice list in the main menu too. The
saved voices live in `UserData/FishTTS_SavedVoices.json`, which is read when the game starts.

The mod settings page has the same extras for when you're at the desktop: `Add Voice by ID`, **Apply and Refresh Voices**
and **Remove Selected Saved Voice** (which removes the voice selected in the TTS voice list, no confirmation).

The quick menu icons are written to the game's `StreamingAssets/Cohtml/UIResources/GameUI/UILib/Images/FishTTS` folder each
time the game starts, that's how UILib finds them.

## Tips

Fish Audio's S2 models understand bracketed cues, so you can just type them into the chat box:
`[whispering] don't tell anyone`, `[laughing] that was great`, `[sad] I miss you`.
There's a full list in the [emotion control docs](https://docs.fish.audio/developer-guide/core-features/emotions).

**Drama 3** is built for exactly this kind of direction. It takes plain language directions in brackets before the words
they apply to (`[barely holding it together] I'm fine.`), sounds and pauses (`[sigh]`, `[pause]`), and tags around
the words they change (`<whisper>go on without me</whisper>`). See the [Drama 3 docs](https://docs.fish.audio/features/text-to-speech/drama-3)
for the rest. Multi-speaker dialogue isn't supported by the mod, as each message is spoken by the one voice you've picked.

## Notes

- ChilloutVR plays each message once Fish Audio has generated the full clip. The log shows the requested model,
  latency setting, connection time and time to first audio.
- Failures (missing or rejected key, no credit, a timeout...) show up as an in-game notification, as well as in the log,
  with what Fish Audio said in the log.

## Building

Follow the building instructions in the [main README](../README.md). On top of that this mod needs `UIExpansionKit.dll`
in `.ManagedLibs`, `copy_and_nstrip_dll.ps1` copies it from your `Mods` folder for you.

The quick menu page uses UILib, which is part of the game now but newer than the stripped `Assembly-CSharp.dll` in
`.ManagedLibs`. So this mod compiles against the game's own `Assembly-CSharp.dll` instead (see `FishTTS.csproj`), which
means `CVRPATH` has to point at an up to date install.
