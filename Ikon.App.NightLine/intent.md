# Intent

## What the app is for

Night Line is a late-night radio station that never stops, for anybody who opens the page. An AI host talks between pieces of music, reads made-up weather and dedications, and takes calls live: a listener presses Call in, waits for their line, and talks to the host on the air. Everybody hears the same show at the same moment. It shows what IKON does that a web page with a chat box can't: one shared live broadcast with voices, where C# runs the show and an AI only fills in the words.

## Principles

- The show is the first screen. No menu, no sign-in, no instructions.
- C# owns the running order, the phone lines, who is on the air and for how long. The AI writes the host's words and nothing else, and every line is checked before it is said.
- Nobody hears a caller's voice but the recognizer. The others read the caller's words after a check, and hear the host.
- Everything the host reports is invented by the app, and she says so.
- Nothing a person says is kept. The only thing saved is the day's count of what costs money.
- With no page open the show stands still, and with nobody tuned in no AI is used.
- Music is made in the browser from numbers. No recording is ever played.
- Little text: a state is a lamp, a key or one word.

## Decisions

- 2026-12-26, agent, on the brief: callers have no names. A caller is "line 3", so nothing has to be typed before calling and no name has to be checked.
- 2026-12-26, agent, on the brief: one station for everybody, no private rooms. A full instance sends the next visitor to another with its own show.
- 2026-12-26, agent, on the brief: a link the host's AI writes is counted for one tuned-in listener in turn, so the cost of an evening grows with the audience and is bounded for each person.
