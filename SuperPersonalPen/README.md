# SuperPersonalPen

### Quicker ways to clear or undo your Personal Pen drawing.

Normally, clearing your drawing means opening the quick menu and pressing *Clear Pen*. This mod adds faster ways:

+ **Clear when the pen is turned off:** however you put the pen away (the quick menu toggle, the throw-away gesture,
  walking away from it, changing worlds), your drawing goes with it.
+ **Click your pen to clear (VR):** while holding the pen, point your other hand's ray at it and pull the trigger.
  Your drawing is cleared. Normally that trigger would pull the pen into your other hand; passing it over with grip or
  by touch still works. Other players' pens are left alone.
+ **Shake to undo (VR):** while holding the pen (and not drawing), shake it quickly back and forth, like loosening
  the ink. That undoes your last stroke, the same as the quick menu's *Undo Segment*.

Clearing only affects your own drawing, the same as a single click on *Clear Pen*.

+ **Pen juggling (VR, off by default):** a silly bonus game. Throw your pen away, and while it's still tumbling, summon
  it back with the point gesture. It comes back still spinning with its momentum, and the throw's poof timer starts
  over, so you can keep it going. Each summon scores a point, shown in a HUD message. Catch the pen or let it poof to
  end the round, and your score is compared with your best. Turn it on with `PenJuggle`. It needs the game's gesture
  summon for the pen turned on.
+ **Dip-to-colour palette (VR):** while you hold the pen, a small palette floats above your other hand, like a
  painter's palette. Dip the pen tip into it:
  + **Colours:** the big area is a rainbow from dark (bottom) to pastel (top), and the bottom left has greys. Drag
    around to fine-tune. The border shows your current colour.
  + **Thickness:** the wedge on the right sets the stroke thickness, thin at the bottom, thick at the top. The pink
    marker shows the current thickness.
  + **Rainbow strokes:** the striped swatch at the bottom makes your strokes cycle through the rainbow as you draw.
    Everyone sees the rainbow. Dip any colour to go back to a single colour.
  + **Player colour:** the swatch at the bottom right goes back to the game's default of matching your player colour.
  + **Eyedropper:** dip the crosshair swatch, then hold the pen tip over anything you can see: the world, other
    avatars, even the sky. The swatch and the palette border show a live preview. Pull the trigger to take that colour
    (that press doesn't draw). Dip the crosshair again, or any other part of the palette, to cancel.
  + **Brushes:** the bottom row picks a brush (a pink marker shows the current one):
    + **Pen:** normal strokes.
    + **Spray:** a spray can. Hold the trigger to spray tiny dots around the tip; they build up the longer you hold
      it. Spray uses your colour (rainbow works too) and thickness, and undo removes a whole burst.
    + **Calligraphy:** like a broad nib held at 45 degrees. Strokes going up and to the left or down and to the right
      are thick, the other diagonal is thin.
    + **Dashed:** a dashed line.

  Changes work the same as the game's own pen settings, so everyone sees them. The palette has no collider, so it never
  blocks your rays or grabbing. It's on by default; turn it off with `Palette`.

#### Shake to undo

A shake is a few fast flicks that keep changing direction, around roughly the same axis, either twisting the pen or
wagging its tip. The pen's rotation is measured relative to you, so turning and walking around don't count. Normal
pointing and drawing are too slow, or don't reverse often enough, to trigger it. Nothing is detected while you're
drawing, just after you pick the pen up, or with the pen menu open. After an undo it waits a second (`ShakeCooldown`)
before it will detect another shake. Lower it to undo several strokes faster by shaking repeatedly.

If it triggers by accident, raise `ShakeSpeed` or `ShakeCount`. If it's hard to trigger, lower them. Turning on
`DebugShake` logs every flick it sees, with its speed, angle and timing, to the MelonLoader console. That makes it easy
to see how close your shakes get.

---

#### How the eyedropper works

It doesn't read textures (most can't be read, and you'd miss lighting and shaders). Instead, while it's armed, a tiny
8x8 camera with a very narrow view renders from your head through the pen tip about 10 times a second, and the
colour is read back asynchronously, so the game never waits for it. It starts just past the pen tip, so your pen and
hand are never in the shot, and it ignores UI. It also ignores your own avatar unless you turn on
`EyedropperOwnAvatar`. When it isn't armed it does nothing. Main-camera
post-processing such as colour grading and bloom isn't applied, so in heavily graded worlds the picked colour can look
a little different from what you see.

---

## MelonPrefs

Look for **Super Personal Pen** in your in-game preferences menu. Your existing settings carry over
automatically the first time you use the grouped preferences.

### General (`SuperPersonalPen_General`)

+ `ClearOnPenOff`: clear your drawing when the pen is turned off.
+ `ClickPenClears`: pointing your other hand at the pen you're holding and pulling the trigger clears your drawing.
  Off means the game's behaviour.
+ `ShowHud`: show a HUD message when your drawing is cleared or a stroke is undone.
+ `Haptics`: buzz the hand holding the pen when your drawing is cleared or a stroke is undone.

### Brushes (`SuperPersonalPen_Brushes`)

+ `Brush`: `Pen`, `Spray`, `Calligraphy` or `Dashed`. Also pickable from the palette. Brushes also work on desktop.
+ `SprayRadius`: how wide the spray brush sprays, in metres at normal avatar scale (0.04 by default).
+ `SprayDensity`: spray dots per second (80 by default). Each dot uses 3 of the pen's roughly 131,000 trail points,
  so spraying fills the pen's memory faster than drawing lines.
+ `DashLength`: how long each dash is, in metres at normal avatar scale (0.03 by default).

### Palette (`SuperPersonalPen_Palette`)

+ `Palette`: the dip-to-colour palette on your other hand (on by default).
+ `PaletteSize`: how wide the palette is, in metres at normal avatar scale, from 0.05 to 0.4 (0.12 by default).
+ `PaletteHeight`, `PaletteForward`: where the palette floats relative to your other hand, in metres at normal avatar
  scale (0.1 above and 0.03 in front by default).
+ `RainbowLength`: with rainbow strokes, how far the pen tip travels for one full trip through the rainbow, in metres
  at normal avatar scale (0.5 by default).
+ `EyedropperOwnAvatar`: let the eyedropper pick colours from your own avatar (off by default, so it looks straight
  past you).
+ `PaletteColor`: the last colour you dipped, as `#RRGGBB`, or `rainbow`. Empty means the pen follows your player
  colour.

### Shake to Undo (`SuperPersonalPen_Shake`)

+ `ShakeToUndo`: turn shake to undo on or off.
+ `ShakeSpeed`: how fast each flick has to turn the pen, from 200 to 1000 degrees per second (400 by default).
+ `ShakeCount`: how many times the shake has to change direction, from 2 to 8 (3 by default, so left, right, left,
  right).
+ `ShakeCooldown`: how long to wait after a shake undo before another shake can undo, from 0 to 3 seconds (1 by
  default).
+ `DebugShake`: log what the shake detector sees, for tuning.

### Juggling (`SuperPersonalPen_Juggling`)

+ `PenJuggle`: the pen juggling bonus game (off by default). Its HUD messages show even with `ShowHud` off.
+ `JuggleBest`: your best juggling score. Set it to 0 to reset it.

---

# Disclosure  

> ---
> ⚠️ **Notice!**  
>
> This mod's developer(s) and the mod itself, along with the respective mod loaders, have no affiliation with the ChilloutVR team!
>
> -------
