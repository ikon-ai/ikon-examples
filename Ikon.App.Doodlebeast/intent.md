# Intent

## What the app is for

Somebody draws a creature on paper, shows it to the camera, and it climbs off the page and walks about a small paper world, where friends' creatures meet it. It is for anybody with a pen and a few minutes, alone on a phone or together around a large screen. It must do three things well: keep the drawing exactly as it was drawn, make it move in a way that fits what it has, and be safe to open by a link.

## Principles

- The creature is the person's own lines and colours. No model ever redraws it.
- A model proposes, code decides: where the parts are, what a meeting becomes, what may be shown.
- Nothing a person drew, and nothing a model wrote, is seen by others before it is checked.
- Only the drawing on the paper is kept. The photo is not: one chosen with Photo is in a temporary file only until it has been read.
- Little text: one button to start, and each state is shown as one or two words.

## Decisions

- 2026-12-25, agent, on the builder's brief: creatures babble in a voice the browser makes, and no speech service reads their lines aloud. A babble needs no service that hears or stores words, costs nothing and suits a paper puppet.
- 2026-12-25, agent, on the builder's brief: anybody in a meadow can send any creature home, because a meadow is shared by link among friends and has no owner. Only its maker can rename or delete a creature.
- 2026-12-26, agent, on the builder's brief: writing is no creature. Words on the sheet stay on the sheet, and a sheet with only words gets a kind answer, because a letter that walks about as a creature is a mistake nobody asked for.
- 2026-12-26, agent, on the builder's brief: a name that its maker typed stays in the meadow where it was typed. On the creature's own page and in a friend's meadow it has the name it was made with, so that nothing a person typed travels with a link.
- 2026-12-26, agent: speech is heard by Whisper at Groq. A press is recognised as a whole when it ends, which Google's Chirp 3 can't do, and Groq keeps nothing either.
