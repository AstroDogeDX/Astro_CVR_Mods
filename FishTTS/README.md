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
| Model | `S2.1 Pro (Free)` by default (`s2.1-pro-free`). The paid models, `S2.1 Pro`, `S2 Pro` and `Drama 3`, need credit on your Fish Audio account. |
| Latency | `Balanced` (default), `Normal` (best quality) or `Low` (fastest). It mostly changes how soon the first audio is ready, which doesn't help much here, see the [notes](#notes). |
| Speed / Volume / Temperature | Passed along to the voice. Temperature trades consistency for expressiveness. |
| Max Characters | Longer messages are not spoken, 500 by default. |
| Add Voice by ID | Paste a voice id or `fish.audio/m/...` link and submit it, see [below](#the-quick-menu-page). |
| Stream Through Microphone | Off by default. Speaks through the voice chat as the speech is generated, see [below](#streaming-through-the-microphone). Also a toggle on the quick menu page. |
| Stream Buffer (ms) | How much speech to collect before sending it out when streaming. |
| Hear Yourself (Streaming) | Also play the streamed speech to you. |

The default entry in the voice list lets the model pick a voice by itself, it is always there so the module still works before you've set a key.

## Streaming through the microphone

The game's TTS can only play a clip once it's complete, so nothing can be heard until the whole message has been generated.
With **Stream Through Microphone** turned on, the audio goes out through the game's voice chat instead, piece by piece as
Fish Audio makes it, like it was being said into your microphone. Others start hearing it after a fraction of a second.

- The message still goes through the game's TTS as usual, so its text shows up in the chat box. Only the sound is different.
- Like TTS, it goes out whether or not you're muted, and your real microphone is left out while it's being spoken.
- Sending another message cuts the current one off, and so does stopping the TTS.
- You can hear it yourself too, played through the game's TTS volume (turn off **Hear Yourself** if you hear it twice).
- **Stream Buffer** is how much speech is collected before it starts going out. A bigger buffer smooths over a jumpy connection,
  at the cost of starting that much later. If it stutters, raise it, if it feels slow, lower it.
- It needs a microphone to be selected in the game's audio settings, the voice chat is only sent while one is.

This works by hooking into two private methods of the game's voice chat (`Comms_AudioCapture.ReadPacket` and
`Comms_TTSHandler.ProcessMessage`), so a game update can break it. If the game has changed too much the mod says so at startup, and
falls back to the game's own TTS.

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

- With the game's own TTS, playing only starts once the whole message has been generated, so the realtime connection can't
  do much more than lower the wait (no per-request overhead, `Balanced` latency). Streaming through the microphone is the way
  to hear it while it's still being made.
- The log line for every message says which model and latency it used, how long the connection took, and when the first
  audio arrived. That is the way to see what the `Latency` setting does: it changes the time to first audio, but a message
  is only played once all of it has been generated, so the total wait changes little.
- Failures (missing or rejected key, no credit, a timeout...) show up as an in-game notification, as well as in the log,
  with what Fish Audio said in the log. A model name the API doesn't know isn't refused, it quietly serves S2.1 Pro.

## Building

Follow the building instructions in the [main README](../README.md). On top of that this mod needs `UIExpansionKit.dll`
in `.ManagedLibs`, `copy_and_nstrip_dll.ps1` copies it from your `Mods` folder for you.

The quick menu page uses UILib, which is part of the game now but newer than the stripped `Assembly-CSharp.dll` in
`.ManagedLibs`. So this mod compiles against the game's own `Assembly-CSharp.dll` instead (see `FishTTS.csproj`), which
means `CVRPATH` has to point at an up to date install.
