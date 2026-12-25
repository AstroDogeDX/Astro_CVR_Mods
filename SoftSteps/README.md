# SoftSteps

An experimental ChilloutVR mod that blends full-body tracking with your avatar's walking, running, jumping, falling, flying and swimming animations.

When you start moving, both feet keep their last tracked positions and rotations for the first frame.
From there both feet follow the walk cycle immediately. SoftSteps measures the difference between each
tracked foot and the first animated pose once, then eases that difference away as the stride advances.
The higher foot finishes blending first.

By default both feet join the animation in 256 ms and take 320 ms to return to tracking. The hips keep their
previous rotation on the first frame of a start or stop, then ease towards the live pose. Turning with the
stick still turns the whole avatar immediately.

When you stop mid-stride, each foot starts from its last position and rotation in the run. The higher foot
steps towards its live tracker first. The other foot keeps its place until its turn, even if the avatar
cuts straight to idle. If you start moving again before landing, the feet ease back into the live run
from wherever they reached.

## Jumping, falling, flying and swimming

Leave CVR's full-body running animation option on. A jump or fall counts as movement even with the stick
centered. Land with the stick centered to blend back to tracking. Land while moving to keep the animation
going. SoftSteps uses the jump and fall poses supplied by your avatar.

In flight or water, release the controls to use your avatar's hover or swim idle. Lift one foot
in your playspace to take control of that leg while the other keeps animating. Lower it to blend
back into the idle. Moving again, including straight up or down, resumes the movement animation.
The motion depends on the clips your avatar uses in each mode.

**Animate while hovering or floating** is on by default. Switch it off to return to full tracking
when you stop in flight or water. The existing arm swing, relaxed hand and pickup rules still apply.

Each leg blends into tracking over 120 ms when its calibrated target rises above 10.5% of avatar
height. It blends back over 180 ms at or below 7.5%. The gap accounts for tracker jitter. These
heights are measured from the playspace floor. The targets can sit above the soles even while
standing. `AutoSlide` still takes priority if it detects sitting or lying down.

## Changing direction and sitting down

SoftSteps eases changes to the avatar's animation direction over about 140 ms. Moving the stick still moves
you immediately. On the ground, letting go starts the usual return to tracking. A quick reversal that crosses the
stick's dead zone keeps some of the previous direction. Set `DirectionSmoothingMs` to 0 to compare.
This affects CVR's MovementX and MovementY animation parameters. Velocity parameters stay unchanged.

With `AutoSlide` on, sitting or lying down in your playspace brings your feet, hips and arms back to
tracking, even if you keep moving the stick. Stand up and the animation resumes. SoftSteps uses CVR's
upright value and checks both foot trackers against the playspace floor. Flying high above the world or
swimming underwater doesn't count as lifting your feet. Lifting one foot is fine.

For each calibrated foot target, SoftSteps measures the distance above the playspace floor along the
playspace's up direction. It divides the lower of the two heights by avatar height. During continuous tracking,
either of these conditions can start sliding.

- Both feet stay above 17% of avatar height for 250 ms.
- CVR's upright value stays below 80% or CVR reports a non-standing posture for 120 ms.

To resume animation, CVR must report standing, upright must reach at least 85%, and at least one foot must
come down to 12% of avatar height or lower for 180 ms. The different thresholds prevent small movements
from repeatedly switching modes. The first valid sample after a tracking gap sets the state immediately.
A deep crouch or a floor calibrated too low can also trigger sliding. Turn off `AutoSlide` to skip these checks.

## Optional arm swing

In MelonPrefs, open **Soft Steps** and turn on **Swing free arms while moving**. This is off by default.
It uses the arm motion in your avatar's current locomotion animation. If the clip has no arm swing, the mod won't
add one, and a free hand can still move away from its controller.

Each arm eases into the animation over 180 ms and back to tracking when you stop. Picking up an object
immediately restores normal tracking for that hand. The other arm keeps swinging. Drop the object while
moving and the freed arm eases back into the current stride. Closing your fist alone doesn't count as
holding a pickup.

Enable **Swing only arms resting at your sides** to let each hand join the animation after it rests
beside the tracked hip for 160 ms. Raising a hand, reaching forward or extending it to the side brings
that arm back to tracking over 90 ms. A pickup still restores tracking immediately.

## Experimental avatar head bob

Turn on **Avatar head bob (experimental)** in MelonPrefs and adjust **Head bob intensity (%)**.
Start at 200% and compare with 0% while walking past a mirror. At 100% the chest contribution
matches v0.14.0. Increasing the intensity scales both the motion and its limit. At 200%, the
maximum offset in either direction is 1% of avatar height, capped at 2 cm.

SoftSteps follows the chest's rise and fall relative to the avatar root. When a walk or run keeps
the chest level, the difference in height between the animated feet supplies the rhythm. Clips
with very little vertical motion in either the chest or feet may still give a subtle result.

The effect fades out when you stop. It leaves the VR camera and tracked head target untouched
and skips the effect if the VR camera is attached to the avatar rig. The world in your headset
should stay steady. Turn the option off if you notice any discomfort.

If you still see no change, enable `DebugLog`, walk for two seconds and look for
`[SoftSteps] Head bob` in `MelonLoader/Latest.log`. The first number after the intensity shows
the requested vertical travel in millimetres. The second shows the final head bone's travel relative
to its tracking target after IK. Other IK adjustments can also contribute to this measurement.

## Trying it in VR

1. With ChilloutVR closed, put `SoftSteps.dll` in its `Mods` folder alongside your other MelonLoader mods.
2. Enable the game's running animation option for full-body tracking. Calibrate with both feet tracked.
3. Turn sideways to a mirror and start walking from a standstill. Watch the second foot as the first
   stride finishes. Try a slow walk and a full-speed start with the same settings.
4. Release the stick when the feet are far apart. The first stopped frame should keep that stride.
   Watch the trailing foot as the higher one lands, then try pressing forward again during the step.
5. Face the mirror with one foot ahead of the other. Start and stop a few times while watching your knees.
   Turn off only `SmoothLegRotation` to compare the same foot motion with the game's normal knee direction
   and leg twist.
6. Compare with `Enabled` off in MelonPrefs. With the game's full-body running animation option off, you should
   keep the usual continuous tracking in either case.
7. With arm swing enabled, walk with a pickup in your right hand. Only the left arm should swing.
   Drop the pickup while walking, then try the other hand and both hands together.
8. Enable `RestingArmsOnly`. Walk with your hands down, then raise one hand and reach out with it.
   Lower it beside your hip and check that it rejoins the swing.
9. Try turning from forward to sideways and quickly reversing the stick. Compare with direction smoothing off.
10. While seated in your playspace, move the stick and check that your body stays tracked. Try again standing up.
11. In flight and water, release the controls with both feet down. Lift and lower each foot in turn.
    Try moving again with a foot raised and check that a hand holding a pickup stays tracked.
12. Jump straight up with the stick centered, then try a running jump. Release the stick in midair
    and check that tracking resumes on landing. Repeat with the stick held forward through landing.

SoftSteps leaves calibration and in-game seats to the game. It doesn't change your avatar controller.

## MelonPrefs

| Setting | Default | Effect |
| --- | --- | --- |
| `Enabled` | On | Turns the mod on or off. |
| `DurationMs` | 320 | Time for both feet to return to tracking, from 100 to 700 ms. Also sets the base time for starts. |
| `StartTimePercent` | 80 | Start time as a percentage of `DurationMs`, from 50 to 100. Lower it for quicker starts without changing stops. |
| `HipDurationMs` | 180 | Time for the hips to switch, from 80 to 400 ms. Lower it if the hips lag behind. Raise it if the change still feels abrupt. |
| `LiftPercent` | 4 | Extra lift as a percentage of leg length, from 0 to 10. Set it to 0 to keep the blend without added lift. |
| `SmoothLegRotation` | On | Ease knee direction and thigh and calf twist during each step. Foot position and rotation still blend when this is off. |
| `HeadBob` | Off | Experimental. Follow a small amount of the chest animation with the avatar's head during VR movement. |
| `HeadBobIntensity` | 200 | Head bob strength in percent, from 0 to 400. Requires `HeadBob` on. |
| `ArmSwing` | Off | Use the avatar's locomotion animation for free arms. A hand holding a pickup keeps its normal tracking. |
| `RestingArmsOnly` | Off | With arm swing on, restrict it to free hands resting beside the hips. |
| `AutoSlide` | On | Return to tracking when low or when both feet stay raised. |
| `FloatingIdle` | On | Use the avatar's hover or swim idle and track each leg when its foot lifts. |
| `DirectionSmoothingMs` | 140 | Time for the VR locomotion animation to settle into a new direction, from 0 to 400 ms. Set to 0 to disable. |
| `DebugLog` | Off | Log one animation check per sustained movement. Works with `Enabled` off for comparison. |

## If an avatar slides instead of walking

Leave the game's full-body running option on. Turn on `DebugLog`, walk straight ahead for two seconds, then
stop. Turn off only SoftSteps' `Enabled` setting and repeat with the same avatar. Look for the two
`[SoftSteps] Locomotion` entries in `MelonLoader/Latest.log`. Turn off `DebugLog` when finished.

The check samples the walk from 0.75 to 1.5 seconds, after both transitions have finished.

- **Incoming leg muscle change** measures how much the humanoid leg pose changes before CVR applies tracking.
  A value near zero in both runs suggests little or no walk cycle is reaching the solver. It can't identify
  which animator layer or setting is responsible.
- **CVR released both legs** counts frames where the game set both tracking weights to zero before SoftSteps.
  **Max leg tracking weight** should also be zero afterwards during a steady walk. If the pose changes but
  the walk disappears only with SoftSteps enabled, keep both entries for comparison.

## What to expect

SoftSteps records the ankle or toe positions and rotations after local IK, relative to the player. It uses
those poses to guide the next step without moving the trackers or changing the avatar's animation clips.
On entry it keeps ChilloutVR's running weights throughout the leg solve and adds temporary foot offsets.
It also blends the previous spine pose into the current one before leg IK, keeping the head in place by default.
Leg smoothing adjusts the knee around the line between the hip and ankle, keeping the solved ankle in place.
When the leg is almost straight, SoftSteps leaves the knee direction to the game and still eases twist.
The lift scales with the avatar's legs. It doesn't lock feet to the ground or detect foot contacts in custom
animations, so some sliding or clipping can still occur.
