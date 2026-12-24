# SuperPersonalPen

Draw with four brushes on desktop and in VR. Other players can see your brush strokes and rainbow colours
without installing the mod.

**Turning off the pen clears your drawing by default.** To keep it when you put the pen away, disable
**Clear when the pen is turned off** under **Super Personal Pen (General)**.

## Brushes

On desktop, choose a brush in **Super Personal Pen (Brushes)**. In VR, you can also dip the pen tip into the
bottom row of the palette above your other hand. The pink outline shows the active brush.

| Brush | What it draws |
| --- | --- |
| Pen | A continuous line using the game's standard pen. |
| Spray | Dots that build up while you hold the trigger. Undo removes the whole burst. |
| Calligraphy | Broad strokes in one diagonal direction and fine strokes in the other. |
| Dashed | Evenly spaced dashes that follow your stroke. |

## Colour palette (VR)

Hold the pen and dip its tip into the palette without pressing the trigger.

- **Colour** — Drag across the spectrum or the greyscale strip. The ring follows your tip and the border shows your colour.
- **Thickness** — Slide up the wedge on the right for thicker strokes or down for thinner ones.
- **Rainbow** — Dip the striped swatch to cycle through colours as you draw. Pick a solid colour to stop.
- **Player colour** — Dip the person icon to match your player colour again.
- **Eyedropper** — Dip the crosshair and aim the pink beam with the pen. Hold the trigger to steady your aim.
  The beam, bead beside the tip and palette border show the sampled colour. Release to pick it, or dip the
  crosshair again to cancel.

Under **Super Personal Pen (Palette)**, adjust `EyedropperSmoothing` (75 ms by default, 0 to disable) and
`EyedropperRange` (100 world metres by default, up to 500). The beam stops at the first solid hit or the camera's
draw distance. The eyedropper ignores UI and, by default, your own avatar. World colour grading can affect the match.

## Clear and undo (VR)

- **Clear your drawing** — Point your other hand at the held pen and pull the trigger. You can still pass the pen
  between hands using grip or touch.
- **Undo the last stroke** — Stop drawing and shake the pen quickly back and forth. If undo triggers too easily,
  raise `ShakeSpeed` or `ShakeCount`. Lower them if the gesture feels too difficult.

## Pen juggling (VR)

Enable **Pen juggling** and the game's pen summon gesture. Throw the pen and use the point gesture to summon it
back while it's still spinning. Each summon scores a point. Catch the pen or let it disappear to end the round.

## MelonPrefs

Look for **Super Personal Pen** in your in-game preferences. Existing settings carry over automatically.

| Category | Settings |
| --- | --- |
| General | Clear on pen off (`ClearOnPenOff`), click to clear (`ClickPenClears`), HUD messages (`ShowHud`) and VR feedback (`Haptics`). |
| Brushes | Choose a `Brush`, adjust spray size and dots per second (`SprayRadius`, `SprayDensity`) or set `DashLength`. |
| Palette | Toggle `Palette`, adjust `PaletteSize`, `PaletteHeight` and `PaletteForward`, set the distance per rainbow cycle (`RainbowLength`), include your avatar (`EyedropperOwnAvatar`) or edit `PaletteColor`. |
| Shake to Undo | Toggle `ShakeToUndo`, tune `ShakeSpeed` and `ShakeCount`, change the delay between undos (`ShakeCooldown`) or log flicks (`DebugShake`). |
| Juggling | Enable `PenJuggle` or set `JuggleBest` to `0` to reset your best score. |

Distances are in metres at normal avatar scale. For `PaletteColor`, use `#RRGGBB`, `rainbow` or an empty value
to follow your player colour.

---

# Disclosure  

> ---
> ⚠️ **Notice!**  
>
> This mod's developer(s) and the mod itself, along with the respective mod loaders, have no affiliation with the ChilloutVR team!
>
> -------
