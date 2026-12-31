# LocalVisemeFix

This MelonLoader mod replaces the two local microphone sensitivity reads in lip sync with 99, the value ChilloutVR uses for remote speech. It leaves voice capture, mute checks and the TTS override alone. The pipeline check is shared with jaw and single-blendshape modes.

To test, compare the same phrase at high and low sensitivity in a mirror while another player confirms they hear both takes. Check that your mouth settles at rest and stays closed when muted. The microphone gate can still cut off quiet speech. Remove `LocalVisemeFix.dll` from `Mods` and restart to revert.

## Report for ChilloutVR

**Lowering microphone sensitivity cuts out local visemes while other players still see them normally**

Hey, I noticed that if I turn down Microphone → Sensitivity, my mouth barely moves in the mirror even though other people can still hear me and see my mouth moving normally. I'd expect my local visemes to look about the same as theirs for the speech that actually gets through.

To repro, use an avatar with visemes, stand in front of a mirror and say the same phrase at two different sensitivity settings. Keep your mic gain and distance the same and have someone else watch you. Lower the sensitivity enough to see the difference while making sure they can still hear the phrase.

I had a look at Steam build 27800668. It looks like sensitivity is getting applied again in two places after capture has its own gate.

- `CVRLipSyncManager.IsPipelineActive()` checks the smoothed pipeline amplitude.
- `CVRLipSyncVisemes.IsAudioFrameActive()` checks the individual audio frame.

Both use `Comms_SettingsHandler.InputDeviceSensitivity` for the local mic, 99 for remote speech and 100 for local TTS. `Comms_AudioThreshold.Process()` uses `Clamp((100 - sensitivity) / 100, 0.001, 1)`, so at 80 the local cutoff is 0.20 while the remote cutoff is 0.01. If either check drops out, `CVRLipSyncVisemes.OnUpdate()` resets the blendshapes. That could explain why quieter parts of words disappear locally.

Could you try using the same 99 for local and remote speech in both lip-sync checks, keeping the actual mic gate, mute handling and TTS override as they are? It'd be worth checking quiet syllables and pauses in particular.
