# SuperUniversalScaling

### Better height controls for desktop and VR, using the game's Universal Scaling.

Everything goes through ChilloutVR's own Universal Scaling, so world rules (scaling turned off, height limits) and your
smooth scaling setting still apply.

This mod replaces the separate DesktopScaling and BetterUniversalScaling mods. On its first run it carries over any
settings you saved in them, so remove the old DLLs from your `Mods` folder.

---

## Desktop

+ **Shift + Scroll** makes you taller or shorter, 5% per notch by default. It stops at your avatar's own height on the
  way past it.
+ **Shift + Middle Click** on a player copies their avatar height, like the quick menu's *Copy Height*. On anything
  else it puts you back to your default height. Zoom ignores Shift + Middle Click.
+ **Shift + Ctrl + Middle Click** does the same with the mouse pointer. Hold Ctrl to release the cursor as usual,
  then click a player without aiming the camera at them.

## VR

The Universal Scaling gesture works the same way (grips, or grips and triggers, then move your hands in and out), and
adds:

+ **Copy height** — Aim your headset at a player's head or torso, then stack your hands while holding the gesture.
  Tilt your head up or down to target players above or below you. The gesture checks your aim when your hands stack.
+ **Reset height** — Aim at empty space and stack your hands in front of you to restore your default height.
  You can look up even if your hands drop below your field of view. Unstack and stack again to repeat the gesture.
+ **Steady height while turning:** scaling only happens while your hands are side by side, within 30° of level. While
  you turn them toward the copy position your height stays put, so controller jitter can't change it. When you turn
  them back, scaling carries on from your current height.

World rules, gesture settings, snapping and the hand span indicator all keep working, and so do mods that change the
grip check, like [IndexScaleGrip](../IndexScaleGrip).

---

## MelonPrefs

### Desktop (`SuperUniversalScaling_Desktop`)
+ `Enabled`: turn the desktop controls on or off.
+ `StepPercent`: how much each scroll notch changes your height, from 0.5 to 50%.
+ `InvertScroll`: off means scroll up makes you taller.
+ `SnapToDefault`: stop at your avatar's own height when scrolling past it.
+ `ShowHud`: show the new height as a HUD message.
+ `ExtendedLimits`: go past the normal 0.2 m to 5 m range, down to 1 cm and up to 10 km (the range the game allows
  OSC). Worlds that turn scaling off or set their own limits still win. Heights outside the normal range apply
  instantly, without smoothing.
+ `MiddleClickCopy`: turn Shift + Middle Click copying on or off.
+ `DebugLog`: log every scaling step, for troubleshooting.

### VR (`SuperUniversalScaling_VR`)
+ `Enabled`: use this mod's version of the gesture. Off means the game's own gesture, unchanged.
+ `CopyGesture`: turn the stacked hands copy and reset on or off.
+ `GazeAngle`: how close to the centre of your view a player has to be to count as looked at, from 2 to 45 degrees
  (12 by default).
+ `ExtendedLimits`: go past the normal 0.2 m to 5 m range, down to 1 cm and up to 10 km. Worlds that turn scaling off
  or set their own limits still win.
+ `ShowHud`: show a HUD message when a height is copied or reset.

---

# Disclosure  

> ---
> ⚠️ **Notice!**  
>
> This mod's developer(s) and the mod itself, along with the respective mod loaders, have no affiliation with the ChilloutVR team!
>
> -------
