# Astro's ChilloutVR Mods

A collection of small, random mods made by AstroDoge.

---

## [MouseLock](MouseLock)

On desktop, double-tap **Ctrl** to stay in mouse mode. Double-tap again to exit.
Holding Ctrl still works as usual.

---

## [DoubleTapSprint](DoubleTapSprint)

With VR sprint set to **Hold**, push the movement stick twice in the same direction and hold the second push to sprint.
A single push walks. Release the stick to stop sprinting.

---

## [Dithered Lookalikes](DitheredLookalikes) (experimental)

Smoothly dither between remote players' lookalikes and full avatars on first load and as they cross the distance hider threshold.
The blend lasts 300 ms by default and can be adjusted in MelonPreferences.

---

## [SoftSteps](SoftSteps) (experimental)

*Smooth full-body tracking transitions for walking, running, jumping, falling, flying and swimming.*

With full-body running animations enabled, the feet take turns switching between your trackers and the animation.
You can adjust how long the transition takes and how high each foot lifts. Optional arm swing lets free
arms follow the animation while hands holding pickups stay tracked.
SoftSteps can ease direction changes, keep raised hands tracked and switch to sliding when you sit or lie down.
While hovering or floating, lift one foot to take control of that leg during the idle animation.

---

## [SuperUniversalScaling](SuperUniversalScaling)

*Better height controls for desktop and VR, using the game's Universal Scaling.*

On desktop, Shift + Scroll changes your height, and Shift + Middle Click on a player copies their height (or resets
yours when there's nobody there). Hold Ctrl to click players with the mouse pointer instead of aiming. In VR, turn your
hands so one is above the other during the scaling gesture to copy the height of the player you're looking at, or to
reset your own with nobody in view. Both have an optional setting to go past the normal height limits.

---

## [SuperPersonalPen](SuperPersonalPen)

*Four brushes for desktop and VR, plus a floating colour palette and pen gestures in VR.*

Draw with Pen, Spray, Calligraphy or Dashed. In VR, dip the pen into the palette above your other hand to change
brushes, adjust thickness, paint rainbow strokes or sample colours from the world. Shake to undo or click the held
pen to clear. By default, turning the pen off clears your drawing in both modes. There's also an optional VR juggling game.

---

## [IndexScaleGrip](IndexScaleGrip)

*Makes the Universal Scaling gesture easier on Valve Index controllers.*

The scaling gesture needs a very hard squeeze on Index controllers. This makes it use the game's own Index grip strength
setting (the one for grabbing objects) instead!

---

## [TurnKeys](TurnKeys)

*A super niche mod to turn using the keyboard in desktop mode.*

You can now turn using Q/E without needing to touch the mouse and... that's all!

---

## [ScrollZoom](ScrollZoom) (obsolete)

> **Obsolete:** ChilloutVR now does this natively, so this mod is no longer needed or maintained.

*A rather simple mod to control zoom level on desktop using the scroll wheel!*

Additional options include switching from 'hold' to 'toggle' for zooming, the maximum zoom distance and amount of zoom per wheel turn.
Current zoom level is passed to CVR's parameter stream as `Zoom Factor` - so could be used to drive animations via Motion Time!

---

## [BringMeBoost](BringMeBoost) (obsolete)

> **Obsolete:** ChilloutVR now does this natively, so this mod is no longer needed or maintained.

*A quick 'n' dirty fix for missing a missing input.*

Adds the missing VR input for `Input Car Boost` making the parameter stream actually useful.

---

## [LocalVisemeFix](LocalVisemeFix) (obsolete)

> **Obsolete** — ChilloutVR has fixed the local lip-sync issue, so this mod is no longer needed.

This mod matched local lip-sync thresholds to those used for remote voices without changing microphone sensitivity.

---

## Building

In order to build this project follow the instructions (thanks [@Daky](https://github.com/dakyneko) & [@kafeijao](https://github.com/kafeijao)!):

- (1) Install `NStrip.exe` from https://github.com/BepInEx/NStrip into this directory (or into your PATH). This tools
  converts all assembly symbols to public ones! If you don't strip the dlls, you won't be able to compile some mods.
- (2) Follow the instructions below to [Set CVR Folder Environment Variable](#set-cvr-folder-environment-variable)
- (3) Run `copy_and_nstrip_dll.ps1` on the Power Shell. This will copy the required CVR, MelonLoader, and Mod DLLs into
  this project's `/ManagedLibs`. Note if some of the required mods are not found, it will display the url from the CVR
  Modding Group API so you can download.

### Set CVR Folder Environment Variable

To build the project you need `CVRPATH` to be set to your ChilloutVR Folder, so we get the path to grab the libraries 
we need to compile. By running the `copy_and_nstrip_dll.ps1` script that env variable is set automatically, but only
works if the ChilloutVR folder is at the location `D:\SteamLibrary\steamapps\common\ChilloutVR`.

Otherwise you need to set the `CVRPATH` env variable yourself, you can do that by either updating the default path in
the `copy_and_nstrip_dll.ps1` and then run it, or manually set it via the windows menus.


#### Setup via editing copy_and_nstrip_dll.ps1

Edit `copy_and_nstrip_dll.ps1` and look the line bellow, and then replace the Path with your actual path.

```$cvrDefaultPath = "D:\SteamLibrary\steamapps\common\ChilloutVR"```

Now you're all set and you can go to the step (3) of the [Building](#building) instructions!


#### Setup via Windows menus

In Windows Start Menu, search for `Edit environment variables for your account`, and click `New` on the top panel.
Now you input `CVRPATH` for the **Variable name**, and the location of your ChilloutVR folder as the **Variable value**

By default this value would be `C:\Program Files (x86)\Steam\steamapps\common\ChilloutVR`. 
Make sure it points to the folder where your `ChilloutVR.exe` is located.

Now you're all set and you can go to the step (3) of the [Building](#building) instructions! If you already had a power
shell window opened, you need to close and open again, so it refreshes the Environment Variables.

---

# Disclosure  

Here is the block of text where I tell you this mod is not affiliated with or endorsed by the ChilloutVR team.

https://docs.chilloutvr.net/official/legal/tos/#7-modding-our-games

> This mod is an independent creation and is not affiliated with, supported by or approved by the ChilloutVR team. 

> Use of this mod is done so at the user's own risk and the creator cannot be held responsible for any issues arising from its use.

> To the best of my knowledge, I have adhered to the Modding Guidelines established by the ChilloutVR team.
