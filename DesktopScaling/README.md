# DesktopScaling

### Change your height in desktop mode with Shift + Scroll, using the game's Universal Scaling.

Everything goes through ChilloutVR's own Universal Scaling, so world rules (scaling turned off, height limits) and your
smooth scaling setting still apply.

#### Controls (desktop mode):
+ **Shift + Scroll** makes you taller or shorter, 5% per notch by default. It stops at your avatar's own height on the
  way past it.
+ **Shift + Middle Click** on a player copies their avatar height, like the quick menu's *Copy Height*. On anything
  else it puts you back to your default height. Zoom ignores Shift + Middle Click.
+ **Shift + Ctrl + Middle Click** does the same with the mouse pointer. Hold Ctrl to release the cursor as usual,
  then click a player without aiming the camera at them.

#### Settings (MelonPreferences, `DesktopScaling` category):
+ `Enabled`: turn the whole mod on or off.
+ `StepPercent`: how much each scroll notch changes your height, from 0.5 to 50%.
+ `InvertScroll`: off means scroll up makes you taller.
+ `SnapToDefault`: stop at your avatar's own height when scrolling past it.
+ `ShowHud`: show the new height as a HUD message.
+ `ExtendedLimits`: go past the normal 0.2 m to 5 m range, down to 1 cm and up to 10 km (the range the game allows
  OSC). Worlds that turn scaling off or set their own limits still win. Heights outside the normal range apply
  instantly, without smoothing.
+ `MiddleClickCopy`: turn Shift + Middle Click copying on or off.
+ `DebugLog`: log every scaling step, for troubleshooting.

---

# Disclosure  

> ---
> ⚠️ **Notice!**  
>
> This mod's developer(s) and the mod itself, along with the respective mod loaders, have no affiliation with the ChilloutVR team!
>
> -------
