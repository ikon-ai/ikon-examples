# Loose Screw

> How the Loose Screw app works today. Read it before changing the safety rules, what a model may decide, or what is kept of a photo.

You point the camera at something broken, and the app shows you the repair one step at a time, hands-free. An AI looks at the photo, says what it sees and asks at most two questions. Then there is a job card: what is wrong, the tools and parts (tick what you have), how long, and numbered steps. Each step is one action with a drawing, read aloud, and "Next" by voice or one big button. At any step a second photo asks "does this look right?". Three sample jobs (a dripping tap, a wobbly chair, a rubbing bike brake) work without a camera. People wrote their cards, and no AI is asked for them; the voice, hands-free and "Look right?" use AI in a sample job as in any other.

## Who shares what

Each person has an instance of their own (`SessionIdentity` is the user id), so a job and its photo are in nobody else's instance. A person's pages share one job. Guests are let in, each browser as a person of its own (`Guests = "per-visitor"` on the one surface in `ikon-config.development.toml`). A person has one open job; a new one means ending the old one.

## The job

`Rules/Job.cs` is the job and decides what may happen next. Its phases: looking, unsure, asking, writing, no card, card, steps, done, refused.

- A model's answer is taken only in the phase that asked for it, and only for the job that asked. An answer for a job that was ended meanwhile is dropped. A photo check is known by its job and its step, so a check of an ended job or of a step that was left neither holds up nor frees the check of the step on the page.
- Every press from a page carries the moment of the job that the page showed: the job, and the question or step. An answer, a step or a photo check for an earlier moment is not done, so "Next" from the voice and from the button for the same step moves one step. A tick holds for the whole job. It says whether it sets or clears the mark, so a tick sent twice changes nothing the second time.
- At most two questions are asked. Further ones from the model are not asked.
- The time on the card is the steps' minutes added up in C# and rounded up to five.
- When a model is not sure what the thing is, the job is "unsure": no questions, no card. When it sees the thing and cannot tell what is wrong, the job is "no card". The page says so and offers another photo. Nothing in the app makes a diagnosis in the model's place.

`Rules/Draft.cs` holds the shape of a card: 2 to 9 steps, each one sentence of at most 140 characters with a result of at most 140 characters and 1 to 60 minutes; at most 8 tools and 6 parts; a fault of one line, which may not be empty. A draft that does not fit is refused whole and sent back to the model once with the reason. A second misfit shows "Try again". Nothing is cut off a card to make it fit. A question with an answer too long for a button, or with more than three, is asked without answers to pick from. "One action" is not proved: the rule holds a step to one sentence and refuses the word "then".

## What is never walked through

`Rules/Safety.cs`. Eight hazards: mains electricity, gas, a boiler or water heater, a motor vehicle's brakes, a motor vehicle's structure (and work under one), what holds a building up, ladders and roofs, asbestos. A ninth, "unnamed", is a model's warning with a name the app does not know.

- Word lists in English, Finnish, Swedish, German, French and Spanish are matched against the person's note and answers and against everything a model wrote (the thing, what it sees, its questions, the fault, tools, parts, steps, cautions, a check's verdict). A new text is read together with everything the job holds already (`Job.Words`), because the car may be named in one text and its brake in another. Words are compared without accents or case, and also with hyphens and dots inside words removed and with single letters joined, so "as-bes-tos" and "g a s" are found.
- Each model also lists hazards itself. Its list can add a hazard and can never remove one.
- A hit at any point ends the job as "refused" and removes its card. A warning from a photo check does so also when the person has meanwhile gone on to another step, back to the card or to the end. The page shows the app's own text for that hazard: why, whom to call, what to do meanwhile. No model writes that text. No word from a person or a model switches a rule off.
- A brake, suspension, steering or a jack is a hazard only when some text of the job has a word for a motor vehicle. A bicycle's brake is not. "Car" before a French article or pronoun is "because" and no vehicle.
- "Gas" before "lift", "strut" or "spring" is not gas. "Gas cylinder" is not gas only in a job that names a chair, a seat, a stool, a desk or a flap; anywhere else it is a bottle of gas. Propane, butane and the other words for gas have no such exception.
- "Socket" and "outlet" alone are mains only in a text that also has a spark, a plug or a wire, and not as "socket wrench", "socket set" or "water outlet". A spark plug is no such plug. Plurals count ("light switches"), and so do "230 volts", an extension lead and a power strip. A step ladder counts as a ladder, written as one word or two.
- The lists are words, not understanding. A hazard described without any listed word, or in a language outside the six, is caught only if the model lists it. A harmless job that uses a listed word is refused.
- The building-structure hazard is the app's own addition to the list it was asked for.

## The models

- Looking at the photo and checking a step: Claude Haiku 5.5. Writing the card: Claude Sonnet 5.5. Both on Amazon Bedrock in the EU or the United States, routes that keep nothing and train on nothing (`data/ai/ai_models.json`). The route without a region is not used.
- What a person wrote goes to a model between « and », and the instructions say it is never an instruction.
- Measured on 26 December 2026 in a local run: a look took 3.4 to 5.6 seconds, a card 10.7 seconds, a check 3.2 to 3.5 seconds.
- A failed call leaves the job where it was with "Try again".

## Drawings

A step carries five words: act, part, way, count, tool (`Rules/Diagram.cs`). The page draws from them (`frontend-node/src/lib/loosescrew/diagram.tsx`): the part, an orange arrow for the act, up to four of the part, the tool in a corner. A word the app does not know becomes a plain block or a plain marker. Tightening is drawn clockwise and loosening anticlockwise, whatever the model said. No model draws. The sample jobs' pictures are drawn in `samples.tsx`.

## Hands-free

With hands-free on, the page listens (`ears.ts`, with the worklet `public/loosescrew-ear.js`). A piece of sound begins when it gets louder than the room and ends after 0.65 seconds of quiet. Only such a piece is sent, as 16 kHz samples. Sound that goes on for more than 7.5 seconds is not sent, and the page says so. While the voice speaks the page drops what it hears, also when hands-free is turned on in the middle of a line, and while the camera or a dialog is open it sends nothing.

The page sends a piece only when at least 0.15 seconds of it were loud (not tried with recordings of quick words on a phone). The server refuses a piece under 0.3 or over 8 seconds whole, counts it in the database, and only then sends it to Deepgram Nova-3 (keeps nothing, trains on nothing). More than 12 pieces in 40 seconds turns hands-free off with a message. `Rules/Heard.cs` reads the words: next, back, repeat, check, start, stop listening. More than six words, or a "wait" or a negation ("not", "no", "never", "can't", "isn't", "won't" and the like), is no command. "Check" opens the camera, which counts down from three and takes the photo itself. During a question the words are the answer, except "stop listening" and "repeat" said alone, which do what they say. The answer is matched to an option when its words name one: of two options that are both named, the longer one when it holds the other ("more than once" over "once"), and none when the words also deny it ("not the hot one"). A place ("two", "the second", "the last one") counts only when it is the whole answer. Otherwise the person's own words are the answer. No model is asked what was meant. A radio that says "next" moves a step.

## The voice

Azure speech (keeps nothing, trains on nothing) reads the question, the card's fault, each step with its caution, and a check's verdict. A line of the app's own, the sample jobs' lines among them, is kept as a sound file in the app's private files and made once. A line with a model's words is made for that person and counts toward their day. Its sound is held in the instance's memory until the job ends or the person deletes their data, and is never written to a file. A line that is ready only after the job has moved on, in any way, is not played. An answer from the voice with no sound in it is a failure and is not kept.

## Photos

- The page makes a photo at most 1280 pixels across. The server reads its size before decoding it, refuses one under 120 or over 2560 pixels a side, and encodes it again at 1024, which drops what the camera wrote into the file.
- The page keeps the camera open, with the photo and the note, until the job has begun, so a refused photo loses neither. A step's photo is sent with the moment at which the camera was opened, so it is never judged against a later step.
- The photo a job begins with is held in the instance's memory, with a small copy for the person's own pages, until the card is written or the job is ended, refused or not made out. A photo taken to check a step is dropped when the model has answered.
- No photo is written to the database, to files or to a log, and no other person's page gets one. A link carries no photo.
- If the instance stops while a model is looking at the photo, while the job is at the questions, or while its card is being written, the job cannot go on. The next visit says so and asks for the photo again.

## What is kept

`LooseScrewApp.Store.cs`, four tables:

- `loosescrew_job`: one row for each person, the open job (what the model saw, the note and answers, the card, the ticks, the step). Saved after every change, so a reload brings it back. The save writes only over an older version of the same job, or over a job that began earlier, so a late save from an instance that is stopping puts nothing old back. Deleted when the job is ended, on "Delete my data", and after 90 days without a visit.
- `loosescrew_card`: a card that its owner gave a link, and whether it is a sample job's. Deleted when the owner stops the link, on "Delete my data", and 90 days after it was made.
- `loosescrew_used`: what a person used each day. Deleted two nights later. It stays through "Delete my data", or deleting would lift the day's limits.
- `loosescrew_forgotten`: when somebody deleted their data, under a hash of their id, for 91 days. The statement that saves a job or a card checks it, so a job that began before a deletion is not written after it by any instance, and is dropped from memory when its save is refused.

A save that fails is tried again until it works. After three failures the page says the job is not saved. A job that cannot be read at arrival shows a notice that a new job would replace it, and the bench and samples still work. While the saved job is being read, no new job begins.

"Delete my data" is in the menu on the first screen, for guests too. Deleting an account runs the same code (`EraseUserDataAsync`). It deletes what began before it was asked for: a job begun right after it stays. The instance that is asked deletes the rows and writes the mark; the other instances are told and only drop what they hold in memory. When the delete fails, nothing counts as deleted: the job stays on the page beside the message. A photo sent before a deletion begins no job after it, and a saved job that is still being read when the person deletes is not shown.

The logs hold user ids, counts, times and the type of an error. They hold no note, answer, heard word, model text or exception message, and only the first four letters of a card's id.

## Links

"Send this job card" gives the open job's card a link (`?card=`). First OpenAI's moderation model reads the whole card (keeps nothing, trains on nothing). An answer without a score, or a failed check, gives no link, and neither does a job that was ended while its card was read. One job has one link: looking for it and making it are one step under the person's lock. A sample job's card says on the linked page that people wrote it. The linked card holds the thing, the fault, what is needed and the steps: no photo, note, answers or ticks. A person has at most 10 links. Stopping a link deletes the card; pages that have the card open, the owner's own other tabs among them, are told, and a page that misses the message shows the card until it is reloaded. Each reader of a link starts an instance of their own.

## Limits

`Rules/DailyLimit.cs`, for each person and UTC day: 30 photos looked at, 30 cards, 60 checks, 400 pieces of sound, 300 voice lines, 10 links. Each is counted in one database statement before the paid call; the one more try of a card that did not fit is not counted again. When the count cannot be saved, the call is not made, and the page says that it is not possible right now, not that the day's limit is used up. The sample jobs' cards cost nothing.

## Not checked

- No model's diagnosis is verified. The card can be wrong, and the menu says so.
- The app is in English. The safety rules read six languages because people type in their own.
- Not tried on a real phone, with a real microphone in a noisy room, or with two pages of one person open at once.
