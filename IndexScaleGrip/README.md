# IndexScaleGrip

### Lets Valve Index controllers use the Universal Scaling gesture without squeezing so hard.

ChilloutVR's Universal Scaling gesture (grips, or grips and triggers, then pull your hands in and out) needs both grips
past `0.5` before it does anything. On Index controllers that takes a very hard squeeze.

The game already has a setting for how hard you need to grip an Index controller to grab things (the Index grip
strength, saved by the game as `ControlIndexGripStrength`, from 0 to 100 and 50 by default). This mod makes the scaling
gesture use that same setting, so if grabbing objects feels right to you, scaling will too.

#### Details:
+ Only Index controllers are affected, each hand on its own. Other controllers behave like they always have.
+ It never asks for *more* than the game does. If your Index Grip Strength is above 50, scaling still uses 50.
+ The trigger part of the grip + trigger gesture is not changed.
+ Changing the setting in-game takes effect right away.

There is nothing to configure in this mod. Lower the game's Index Grip Strength to make the gesture lighter, and raise it
(up to 50) if you start scaling by accident.

---

# Disclosure  

> ---
> ⚠️ **Notice!**  
>
> This mod's developer(s) and the mod itself, along with the respective mod loaders, have no affiliation with the ChilloutVR team!
>
> -------
