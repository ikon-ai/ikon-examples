# Intent

## What the app is for

Somebody who exercises alone props up a phone or a laptop, steps back and does squats, lunges, push-ups, a plank or overhead reaches. Good Form counts the reps, shows the angles that matter on a drawing of their body, and tells them one thing to change at a time. After the set it shows the best and the worst rep side by side as joints only, what tiredness changed, and one thing to practise. Anybody without a camera can watch sample sets.

## Principles

- The camera picture never leaves the device. Only joint positions go to the server.
- The rules in C# decide what counts and what is wrong. A model only words what they found.
- What the rules cannot judge is said to be not judged. Nothing is called fine that nobody looked at.
- One correction at a time, in plain words, readable from across a room.
- It is not medical advice, and it says so once.

## Decisions

- 2026-12-26, agent, on the builder's brief: heels are not judged, because the pose model's foot points read flat feet as lifted on a recording. Reopen when a tracker gives steadier feet.
- 2026-12-26, agent, on the builder's brief: the depths a rep must reach are set for what the pose model reports, which bends a deep knee or elbow about 15 degrees less than the picture shows.
