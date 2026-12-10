# BetterUniversalScaling

### The VR scaling gesture, plus a quick way to copy someone's height or reset your own.

This keeps ChilloutVR's Universal Scaling gesture working the same way (grips, or grips and triggers, then move your
hands in and out), and adds:

+ **Copy height:** while holding the gesture, turn your hands so one is above the other. You copy the avatar height of
  the player you're looking at, like the quick menu's *Copy Height*.
+ **Reset height:** do the same with nobody in view and you go back to your default height.
+ **Steady height while turning:** scaling only happens while your hands are side by side, within 30° of level. While
  you turn them toward the copy position your height stays put, so controller jitter can't change it. When you turn
  them back, scaling carries on from your current height.

World rules, gesture settings, snapping and the hand span indicator all keep working, and so do mods that change the
grip check, like [IndexScaleGrip](../IndexScaleGrip).

#### Settings (MelonPreferences, `BetterUniversalScaling` category):
+ `Enabled`: use this mod's version of the gesture. Off means the game's own gesture, unchanged.
+ `CopyGesture`: turn the stacked hands copy and reset on or off.
+ `GazeAngle`: how close to the centre of your view a player has to be to count as looked at, from 2 to 45 degrees
  (12 by default).
+ `ExtendedLimits`: go past the normal 0.2 m to 5 m range, down to 1 cm and up to 10 km (the range the game allows
  OSC). Worlds that turn scaling off or set their own limits still win.
+ `ShowHud`: show a HUD message when a height is copied or reset.

---

# Disclosure  

> ---
> ⚠️ **Notice!**  
>
> This mod's developer(s) and the mod itself, along with the respective mod loaders, have no affiliation with the ChilloutVR team!
>
> -------
