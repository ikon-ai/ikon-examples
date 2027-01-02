# Intent

## What the app is for

Somebody who has a hard conversation ahead of them at work: a price to defend, a raise to ask for, a review to give, an angry customer, a first sales call. They rehearse it aloud with an AI that plays the other side, has a voice, pushes back and keeps things to itself. Afterwards they see what happened as counted facts, with at most three comments tied to moments they can go back to and say differently. It is a serious tool for working life, and its first screen is already a conversation in progress.

## Principles

- C# runs the other side: its patience, its trust, its number, its limit, and what it has been asked and told. An AI only proposes a move and the words for it.
- The other side never goes past its limit, never tells what it was not asked, never moves its number before the person names one, and never agrees twice.
- A deal exists only when one side clearly takes a number the other put on the table, and code can point at both lines. No AI judges it. When the person's words are unclear, the other side asks.
- The voice never says more than the state gives: no agreement, no new number and no hidden fact in a line whose move does not give it.
- The debrief is counted from the timed transcript. An AI's comment is shown only when its quote is in the transcript and its numbers are counted ones.
- Any moment can be tried again, with the other side's mind exactly as it was. Trying again starts a new rehearsal and never changes or deletes one.
- The person's voice is never kept. Their transcript is theirs alone unless they give it a link.
- No legal, medical or financial advice, and no real people or companies.
- Little text. The meters can be ignored while talking.

## Decisions

- 2026-12-26, builder: the microphone stays open and the app finds each stretch of speech itself, so that talking over each other works both ways. A typed line is allowed too, and is never timed.
- 2026-12-26, builder: every scene is about one number. It makes the limit, the concessions and the outcome things that code can hold and check.
- 2026-12-26, builder: the other side's words come from an open model on Groq, because it answers in 0.5 to 1.1 seconds where Claude Haiku took nearly three. Code checks every move and line whatever the model. The comments stay with Claude Haiku on Amazon Bedrock.
- 2026-12-26, builder: the limit moves by one step either way between rehearsals, so somebody who knows a scene still doesn't know its limit.
- 2026-12-26, builder: "replay" of a moment means going back to it and saying it differently. The person's voice is not kept, so there is nothing to play back.
- 2026-12-26, builder: a debrief names the hidden facts that were missed. It costs the surprise of the next try and is the most useful line on the page.
- 2026-12-26, builder: per-person data is in database tables only. No per-user file state, so nothing is promised that the app cannot delete.
- 2026-12-27, builder: naming a number is never a deal by itself, however good it is for the other side. The other side takes it by its own move, so every deal has a line that offered and a line that took.
- 2026-12-27, builder: "Try again" makes a new rehearsal from that moment and keeps the old one. From a debrief it is one of the day's ten, and the forty turns count the lines it takes over.
