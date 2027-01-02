# Telltale brand

The wall of a modern control room at night: one dark surface, many quiet traces, and a single place that is lit when something is wrong.

- The wall is blue-black (`#0A0E13`). Panels sit a shade above it (`#10161D`, raised `#18212B`) with hairlines of `#232E3A`. Words are cool white (`#E6EDF3`), and what matters less is slate (`#8593A3`).
- A healthy trace is a calm cyan (`#6FC3D8`), thin, with nothing under it. Cyan is also "somebody has this": the dot beside a name, the chart an answer points at.
- Amber (`#F5B544`) is an early warning: the trace of a sensor a detector has found, the band of readings that triggered it, its tile's frame, the button that takes it. Amber also marks a line that runs slowed, the main button of a page or dialog, and "Sound" while the voice is off. Red (`#FF5747`) is an alarm limit and a line that tripped or was stopped. The buttons that stop a line or delete data for good have the platform's own red. Nobody is told something by colour alone: a finding also has a word ("EARLY", "RISING", "ALARM") and its tile is larger.
- The trouble spot grows and everything else recedes: the tile of a line's worst open finding takes about four tiles' room and draws its baseline, the window that triggered it and, once the reading is near it, its alarm limit, and the other tiles of the wall dim to under half. When nothing is wrong, every tile is the same size and the wall is even.
- Figures are large enough to read across a room and never jump: JetBrains Mono with tabular digits. Labels are Barlow Condensed, small capitals with wide spacing. Sentences (the shift lead's line, the log, dialogs) are Barlow.
- Things move like instruments. Traces glide to the left without a step, sixty times a second. A tile grows in half a second and eases. An alarm's frame breathes once a second. Nothing flashes, bounces or spins.
- Corners are small (4 to 8 pixels). No shadows, no gradients except the fade under a lit trace.
- The page says SIMULATION beside the plant's name whenever the readings are simulated, and RECORDING when they are played from a file.
- One look, always dark.
- The icon is one cyan trace that turns amber and rises, on the wall's dark.

The same colours are in the theme in `TelltaleApp.cs`, in `frontend-node/src/lib/telltale/palette.ts` and in `telltale.css`, and they must match.
