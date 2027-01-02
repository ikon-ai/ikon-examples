# Intent

## What the app is for

A factory's sensors stream live to a wall screen, code spots what is going wrong before a person would, and an AI shift lead says it out loud and answers "what's wrong with line 2?". The plant here is simulated, and says so: three lines of twelve sensors with faults that develop over minutes. People who run a real plant swap `Plant/Feed.cs` for their own feed, or upload a recording. Everybody with a plant's link sees the same readings at the same moment, takes findings, and at the end of a shift gets a handover note written from the shift's log.

## Principles

- Code finds what is wrong, and the AI only puts it into words. A detector is arithmetic on the readings, tested, with a measured lead time and false-alarm rate. No model decides what is wrong.
- Nothing is said that was not measured. Every figure, line and sensor in a sentence is checked against the finding, and a sentence that fails twice is replaced by code's own.
- The shift lead never tells anybody what to do. What can be done is a fixed list of buttons, and stopping a line asks a person to confirm.
- The trouble spot grows and everything else recedes. When nothing is wrong, every tile has the same size.
- It says SIMULATION or RECORDING on every page. No figure on the wall is made up for show.
- A plant costs nothing while nobody watches, and goes on from where it stood.
- A name is shown to others only after it has passed a check. Questions and answers stay on the page of whoever asked.
- The page has little text, and a state is one word.

## Decisions

- 2026-12-27, builder: one plant per person, opened by link. A shift is 16 minutes of watched time with five faults, so a visitor sees a whole fault develop without waiting for an hour.
- 2026-12-27, builder: a plant is kept as its seed, its shift and what was pressed in it, and is played again from those. The simulation's readings are never stored.
- 2026-12-27, builder: a line that stops, by hand or by a trip, is put right while it stands and starts again by itself after 45 seconds, so the wall never ends up dead.
- 2026-12-27, builder: a look mends a filter, a fitting, a probe and a dead sensor. A worn bearing is only reported, because it can't be changed while the spindle turns.
- 2026-12-27, builder: an alarm is said in code's own words without asking a model, because it matters more to hear it a second sooner than to hear a nicer sentence.
- 2026-12-27, builder: what somebody pressed on another person's plant stays after they delete their data, as done by "Somebody", because the plant's readings depend on it.
- 2026-12-27, builder: the spoken lines of a plant count towards its owner's day, whoever is watching. Questions count towards whoever asks.
- 2026-12-27, owner: a finding is the app's promise also after people act. What is normal belongs to an operating state: after a line is slowed, stopped, started again or mended, the detectors learn anew and find nothing in the change itself, and a finding ends as "back to normal" only against the normal of the state the line is in, never because the line slowed.
- 2026-12-27, owner: the alarm names the sensor whose limit trips the line, taken from the detection and not from the fault's name.
- 2026-12-27, owner: a recording is watched at its own pace. A gap is a gap, rows out of order are sorted and counted on the page, a line that stops is a stop, and the caps on rows and columns are held before any row is read.
- 2026-12-27, owner: a sentence states each figure as what it is a figure of (quantity, unit, sensor, line), names only what the detection has, states no line state the plant does not have, never says all is normal while a finding is open, and never contains an order. A sentence that fails is rewritten once, and after that code's own is said.
- 2026-12-27, owner: a refused request counts towards nobody's day but, at most, its own person's, so one person can't use up everybody's.
