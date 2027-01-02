# On Air brand

A small modern radio studio after dark: sound-absorbing panels on the wall, one red light, and the script on the desk under a lamp.

- The studio is near-black blue-grey (`#0E1114`), with panels a shade lighter (`#161A1F`, `#1D2228`) and hairlines of `#2A3139`. Words are cool white (`#ECEEF0`), and what matters less is grey (`#98A2AD`).
- Signal red (`#FF4433`) is the ON AIR light, and red means "live" wherever it appears: the light, the segment that is on, the buttons that put something on the air or open a studio ("Listen", "Go on air", "New programme", "Open your studio"), the button to talk, and the top two lamps of a level meter. Nothing else is red.
- Each host has one colour, and it is theirs wherever their name appears: Nora amber (`#FFB224`), Felix cyan (`#3CCBDA`). They also differ by their initial and by their place on the desk, so nobody is told apart by a colour alone. People who break in are white.
- The desk is the top of the page. Each host has a microphone, drawn as a disc with their initial, and a tape that runs from right to left and shows the level of their voice as this page really plays it. A page with the sound off gets a dotted line for whoever speaks, never a made-up level. The wall behind is slats of panel, and the light colours the slats near it when it is on.
- The document is a sheet of warm paper (`#F2EEE6`, ink `#1B1D20`) on the dark desk. The passage that is being discussed is lit in marker yellow (`#FFE14D`) with an ink bar on its left, the other passages of the segment are in full ink, and the rest of the sheet is faded. The sheet scrolls by itself to keep the lit passage in view.
- The line that is being said is large, in the heading face. Earlier lines are small and grey, newest first. Above each line a small label in the host's colour says who spoke, and a grey one says what the checks did: "rewritten after a check", "read from the document", "cut short".
- Headings and the ON AIR light are Space Grotesk. Everything else is Inter. Times, counts, passage numbers and labels are JetBrains Mono, small capitals with wide spacing.
- Things move like studio equipment: levels follow the voice at once, a held peak falls back, the light comes up in a quarter of a second, the sheet glides to its passage. Nothing bounces or spins.
- Corners are small (6 to 10 pixels). No cards with shadows, no gradients except the glow of the light.
- One look, always dark.
- The icon is the red light with a dot, above an amber and a cyan tape, on the studio's dark.

The same colours are in the theme in `OnAirApp.cs`, in `StudioNodes.ColourOf`, in `frontend-node/src/lib/onair/palette.ts` and in `onair.css`, and they must match.
