# Intent

## What the app is for

Somebody at home with something broken and their hands full: a dripping tap, a wobbly chair, a bike brake that rubs. They photograph it, answer at most two questions, and get a job card and then one step at a time, drawn, read aloud and moved on by saying "next". It must be readable at arm's length on a phone, honest when it does not know, and it must send people to a professional for the jobs that hurt people.

## Principles

- The job card's shape, the order of steps, the ticks, the time and what happens next are real, tested code. An AI proposes the diagnosis and the wording.
- Mains electricity, gas, boilers, a motor vehicle's brakes or structure, what holds a building up, ladders and roofs, and asbestos are never walked through. Rules in code decide it, from the person's words and the AI's, in six languages, and an AI's own warning is final.
- The app never guesses. When the AI is not sure what the thing is, or what is wrong with it, there is no card.
- Nothing is cut to fit: a card, an answer or a piece of sound that does not fit is refused whole, and the person is told.
- A photo is only for the AI that looks at it. None is saved, and a link carries none.
- Every drawing is made by the app from a few words. No AI draws.
- The three sample jobs always work, without a camera. People wrote their cards, and no AI is asked for them.
- Little text, big type, one orange thing to press.

## Decisions

- 2026-12-26, builder: one open job for each person. A second job means ending the first, so nothing has to be chosen between or lost track of.
- 2026-12-26, builder: hands-free listens in the browser and sends only short pieces of sound between two silences, each counted before a recognizer gets it. The browser's own speech recognition is not used, because we can't control where it sends the sound.
- 2026-12-26, builder: spoken commands are read by rules, not by a model. More than six words is talk and no command.
- 2026-12-26, builder: a brake is a hazard only on a motor vehicle. A bicycle's brake is an ordinary repair, and one of the sample jobs.
- 2026-12-26, builder: a step ladder counts as a ladder. The rule would rather refuse a job from a stool than walk somebody up a ladder.
- 2026-12-26, builder: the stronger model writes the card, because the card is the diagnosis. The quicker one looks at photos.
- 2026-12-26, builder: a link carries the card only (the thing, the fault, what is needed, the steps), after a safety model has read it. Never the photo, the note or the answers.
