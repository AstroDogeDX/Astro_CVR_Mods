# SwiftKeys 0.17.0

A Unity world-space keyboard for ChilloutVR on Windows (MelonLoader, Mono).
CVR still opens its Cohtml view and manages positioning, ray coordinates,
input locks and callbacks. SwiftKeys hides that mesh and handles key presses
on a world-space UI Toolkit document. The game UI files stay unchanged.

SwiftKeys reads CVR's Player Colours when the keyboard opens. The primary
colour sets the background and the secondary colours the suggestions,
caret and swipe trail. Turning off Colourize Menus uses CVR's default
charcoal and orange palette. Bright colours are toned down for readability.

## Desktop

- Type with your physical keyboard. The compact strip keeps the editable
  preview, suggestions, Clear, Stock and X. Enter submits. X or Esc closes
  SwiftKeys without toggling the main menu. The next Esc works normally.
  Click or drag in the preview to move the caret or select text.
- Press physical Tab to accept the leftmost suggestion, including mentions
  and spelling corrections. An empty slot leaves the draft unchanged.
- Tap **Expand** to show all keys or **Collapse** to return to the strip.
  Both keep your draft, caret and suggestions. Enable **Always open the full
  keyboard on desktop** (`AlwaysFullDesktop`) to start expanded each time.
- ChatBox and TTS open at the top center. Menu fields open at the bottom
  center. Both leave a 2% margin. The desktop offsets below apply only
  when expanded and are limited to keep the keyboard on screen. Changing
  layouts or pressing F9 resets temporary dragging, sizing and distance.
- SwiftKeys fades in and out. Closing releases input immediately. CVR's
  Cohtml fields give up focus on open and can run actions on submission,
  so SwiftKeys only commits the text when you submit.

## VR and placement

- Both VR controllers can point and type at once. Each hand has its own
  hover tint. Taps register on press.
  Overlapping letter presses stay separate taps, even if released out of order.
  Use one hand at a time for swipe words, moving, resizing and word deletion.
- VR main-menu fields open aligned to the main menu with CVR's keyboard distance
  adjustment, following [Tinyboard's approach](https://github.com/NotAKidoS/NAK_CVR_Mods/blob/main/Tinyboard/Main.cs).
  Each main-menu opening starts at the configured offset.
- In MelonPreferences under [SwiftKeys], adjust `VRMenuOffsetX`, `VRMenuOffsetY`,
  `VRMenuOffsetZ` or their `DesktopMenuOffsetX`, `DesktopMenuOffsetY`,
  `DesktopMenuOffsetZ` counterparts. Positive X moves right, positive Y moves
  up and positive Z moves farther away. VR follows the menu's tilt and
  scale. All default to zero. For example, set `VRMenuOffsetY = -0.1` to
  lower the keyboard only in VR. Moving the keyboard by hand does not change
  these settings. F9 returns to the configured offset.
- On desktop, drag the title to slide the keyboard parallel to the screen.
  The angle stays fixed. Scroll while dragging to adjust distance.
- In VR, grip the keyboard to move it in an arc facing you. Extend or retract
  your hand or use the menu scroll axis to adjust distance. The keyboard uses
  CVR's Minimum Menu Roll threshold. Release to hold the orientation steady.
  VR Comms remembers its own position and distance.
- Point at any corner to reveal a handle. Hold grip, trigger or the
  mouse button and pull outward to enlarge or inward to shrink (50% to 200%).
  Drag the middle of the left or right edge for width and the top or bottom
  edge for height. Release to save. F9 restores the current position defaults,
  distance, 100% size and original wide proportions, keeping your draft.
- Both renderers sort above CVR's HTML menu meshes. The keyboard takes pointer
  priority inside its visible rectangle and captures drags until release.
- Press F8 with the keyboard open to switch between UI Toolkit and Unity
  Canvas. Canvas is also the automatic fallback if Toolkit setup throws.
  SwiftKeys saves the renderer under UseToolkit in MelonPreferences.

## Text Comms

- Send or Enter passes the message to CVR's existing ChatBox and TTS
  callback, clears the draft and keeps SwiftKeys open. X or Esc ends
  the session. Disable PersistentComms to close after each send.
- In Text Comms, ↑ recalls older messages and ↓ returns to newer ones,
  then restores your unfinished draft. Physical Up and Down work too.
  Recalling a message never sends it. The last ten messages are kept in
  memory only, skipping consecutive duplicates. History resets on world
  change or mod unload. Other fields retain the left and right caret keys.
- Type @ and the start of a username to see up to three current players.
  Tap a name to insert the full mention with the player's capitalization.

## Typing

- The US ANSI typing area has a full number row and staggered letters.
  Corner legends show shifted punctuation. Shift applies once and Caps Lock
  stays active until toggled or the keyboard closes. On-screen Tab inserts a tab.
  On-screen Enter adds a line in multiline fields and submits otherwise.
  The bottom-right action always submits.
- Letters and swipe words capitalize at the beginning of a field, after
  a period, question mark or exclamation point, and on a new line. Tap Shift
  for a lowercase initial. Pasting and opening existing text preserve case.
  Set AutoCapitalize to false under [SwiftKeys] in MelonPreferences to
  default to lowercase. Shift and Caps Lock remain available.
- Double-tap Space within 350 ms after a word for a period and space.
  Drag across Space by 90% of a letter key to move the caret one character.
  Each additional character takes half a key.
- Flick down on any number or punctuation key to enter its corner
  symbol. Move at least 60% of a row, mostly downward. With Shift active,
  the hint disappears and tapping enters the displayed symbol directly.
- A swipe starts when the pointer reaches another letter at least one full
  key spacing from the press point. The fading trail and swipe matcher
  share a lightly smoothed path, with the exact ray position used on release.
  Drag over at least three letter keys and
  release to try a swipe. The matcher considers nearby start and end keys,
  the shape of the gesture and word frequency. The winner appears in your
  draft with a trailing space if there is room. Tap one of up to three
  alternative matches to replace that word. Space accepts the automatic
  space without doubling it. Typing punctuation or a symbol immediately
  after a swipe replaces the automatic space, including on downward flicks.
- Swipe just the letters of common English contractions such as "you've"
  and "don't". Typed suggestions also accept prefixes like "youv" or "you'v".
- While a swiped word is underlined, Backspace removes the whole
  word and its automatic spaces. This also works after choosing a swipe
  correction. Typing or moving the caret returns to character deletion.
- Drag left from Backspace just over one letter key width to delete the
  first word. Each additional word takes another 1.25 key widths.
  Slide back to restore words before releasing. Hold in place for normal
  repeat deletion.
- A likely spelling fix for a tapped word is highlighted in the left
  suggestion slot. Tap it to accept. AutoCorrect is off by default.
  Enabling it applies a short list of common typos such as "teh" at a
  space, sentence punctuation or submit. Other guesses require a tap.
- English completions use a local frequency list and some CVR terms.
  Next-word suggestions use a small set of common phrases. The subtitle
  vocabulary can include explicit words.
- The preview scrolls by measured text width. Click or pull the trigger
  in the preview to place the caret. Drag to
  highlight text in either direction. Hold past the edges to scroll long drafts.
  Backspace and Delete remove the selection. Typing or pasting replaces it.
  Copy uses the selection or the entire draft if nothing is selected.
  Prefilled text starts selected. On a physical keyboard, Ctrl+A selects all,
  Ctrl+X cuts a selection, Enter submits, Shift+Enter inserts a newline in
  multiline fields, and Esc closes.
- Stock returns the current draft to CVR for this field. Use it for IME,
  non-English layouts, history, or advanced selection. Hidden fields use
  the original keyboard automatically. The Unity font has limited glyphs.
- In MelonPreferences under [SwiftKeys], turn Swipe or Enabled off as needed.

## Build and test

From the solution directory in PowerShell 7 with the repo's managed references

```powershell
dotnet build SwiftKeys -c Release '-p:OutputPath=bin\Release'
./SwiftKeys/Test.ps1
```

Copy SwiftKeys/bin/Release/SwiftKeys.dll into the game's Mods folder.
With CVRPATH set, the repository's default build also targets Mods directly.
DoNotLockMyMods discovers tagged assemblies at startup. Restart once after
first install, then replace the DLL to reload. Unloading returns any active
SwiftKeys draft to the stock view.

SwiftKeys saves and unregisters its preferences on unload. On reload it
recreates the entries with current labels and defaults, keeping saved values.
Reset a setting to adopt a changed default. Reopen the SwiftKeys settings
page to see new controls. The optional menu integrations refresh cached
SwiftKeys controls in Mowods 1.0.1 and add numeric inputs to BTKUI's
MelonLoader preferences page. Wide and the saved manual positions stay hidden.

In-game checks still needed

1. Open main-menu search after turning away from the menu. Compare with
   Comms. Test roll, grip depth, edge and corner drags, then press F8 to
   compare renderers. Check text, trail and hit targets at each size.
2. Try typing and swiping hello, alternate controllers, and hold Back.
3. Check a prefilled field, paste at the character limit, and try multiline.
4. Submit to a test field, then cancel another and check movement is restored.
5. Check Stock retains the draft and a hidden field stays on CVR's keyboard.
6. Replace the DLL while open, reopen and check each tap registers once.

See [third-party notices](ThirdParty/NOTICE.md) for the MIT autocomplete
source and CC BY-SA 4.0 frequency data.
