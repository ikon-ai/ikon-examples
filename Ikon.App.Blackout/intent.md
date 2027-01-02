# Intent

## What the app is for

People who sit in a room together, or alone, and want ten tense minutes. The room they are in becomes an escape room: the lights "go out", an AI has looked at a few photos and found real things to hide a chain of locks on, and they walk about pointing a phone at the lamp and the bookshelf while a clock runs and a voice on the intercom teases them. It must be clear at a glance on a phone, feel like a finished game, and make people in one room talk to each other.

## Principles

- The locks, the clock and what counts as solved are real, tested code. An AI only says which things are in the room and puts words in the voice's mouth.
- Every lock has exactly one answer, and C# proves it before anybody plays.
- A clue is beyond argument, or it is not used.
- Friends in one room each see different clues, so they have to talk.
- A photo is only for the AI that looks at it: nobody else sees one, and none is kept.
- The sample room always works, without a camera and without any AI.
- Little text. Dark, torchlight, tension.

## Decisions

- 2026-12-26, builder: no names for people. Nobody types a name, so none has to be checked, and nobody is shown to the others as anything but a number of people in the dark.
- 2026-12-26, builder: a thing is one of a fixed list of kinds, with at most two plain words of the AI's own about it, which are checked before anybody reads them. A thing that is not on the list is not used.
- 2026-12-26, coordinator: in a person's own room the clues are about what they see: colour, material, size, where a thing stands and what it is beside. Clues about the letters of a name are the last resort.
- 2026-12-26, builder: a clue is never about something people could argue over (whether a rug is for sitting, whether a clock runs on electricity). It is only about what is known of the answer, and it only rules out a thing of which the opposite is known; whatever nobody is sure of stays in until another clue rules it out.
- 2026-12-26, builder: a scan that shows nothing clear costs no time. A scan that clearly shows the wrong thing costs twenty seconds.
- 2026-12-26, builder: the voice is never told an answer, so it has none to give away. A hint comes from the rules and costs thirty seconds.
- 2026-12-26, builder: a page without a camera, or whose daily camera looks are used up, taps the thing in the list instead. The game is never stuck behind the camera.
