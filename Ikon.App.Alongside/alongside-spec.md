# Alongside

> How the Alongside app works today. Read it before changing the machine, what the agent may do, or how the chat and the call share one conversation.

Your coffee machine is broken, and Ines, an AI, helps. She writes, rings you on the page, and then looks at the machine with you, where she has a hand of her own beside yours. It is one conversation all the way through, and all of it also works by writing only.

## The machine

`Machine/Machine.cs` holds the machine: its faults, its display and what every press does. It knows nothing of people or AI, so a press does the same whoever makes it. The agent asks for steps ("open the lid") and not for presses, because the same press switches a part one way and then back, and asking for the same step again must do nothing.

`frontend-node/src/lib/machine` draws the machine in three.js from its state and makes its sounds. It decides nothing.

## What Ines may do

The person decides what Ines may do. Before Ines sees the machine she knows only what she is told, and she asks to see it with a card. The person lets her look, or look and press, and can stop it at any time. Only the person can order the new pump, with a button of their own. The tools in `AlongsideApp.Case.cs` refuse whatever hasn't been allowed, so the limits don't depend on what the model decides.

Ines's hand moves first, and the part moves when the hand reaches it.

## Chat and call

`AlongsideApp.Case.cs` runs the case and the written answers. `AlongsideApp.Call.cs` runs the call, on `Ikon.Voice`. Both read the same lines, the same facts and the same tools, and what happens on the machine is told to the one in use. If something happens while an answer is being written, that answer is not shown. Only the newest answer is shown, and it covers everything before it.

The browser asks for the microphone when the person answers or calls. Counting a call's first minute waits for the database, and a call does not begin for a page that was closed during that wait (`CallRules.For`). A call ends when its page closes.

## Whose turn it is

`Ikon.Voice` asks a judge, at every change on the line, whether the customer has finished speaking. Unless a conversation is given a judge, that is the Jev model, reached through OpenRouter, which gets every word of the customer and may keep them for a time that depends on who serves the call. `app.Voice.Answer` has no way to give a conversation its judge, so the app makes the `VoiceConversation` itself, sets `Judge` and runs it.

The judge is `Call/PauseJudge.cs`, which runs in the app and sends nothing anywhere: the customer has finished when no voice has been on the line for 0.7 seconds, and typed words are finished when they are sent (`CallRules.IsTurnOver`). It cannot tell a pause in the middle of a thought from the end of one, so a customer who stops to think may be answered too early. `Ikon.Voice` drops such an answer when the customer goes on. It also picks no filler word, so "one moment" is no longer said while an answer is made, and it does not tell a voice in the room from the customer.

Measured in Front Desk, which has the same call, on 26 December 2026 with twelve sentences in a computer's voice, from the last sound of a sentence to the first sound of its answer: the median was 3.2 seconds with Jev and 2.7 seconds with the pause judge. The sentences had no pauses inside them, so this says nothing about a customer who stops to think. `front-desk-spec.md` has the rest. A call of three sentences in this app was answered three times.

## The voice

`Call/PageVoice.cs` speaks what Ines says with Google Chirp 3 (the voice Aoede), which keeps nothing and trains on nothing. `Ikon.Voice` has no setting for the voice: its `PhoneLine` always speaks with ElevenLabs, whose policy on training is not known. So `PageLine` uses `PhoneLine` only to listen, with Azure speech recognition, and sends everything that is said to `PageVoice`. The filler words of `Ikon.Voice` ("one moment") are spoken once for each language and kept in memory for everybody. They are made when the first call in that language begins, not when the page opens.

Measured in Front Desk, which has the same call: the first sound of the voice comes about 0.3 seconds after the text is ready, the same as before, and Azure's voices took about a second.

## Where the words go

- What is written and said goes to Anthropic's models (Claude Haiku answers, and Claude Sonnet reads a call after each reply), which don't train on it. Anthropic keeps what it gets for up to 30 days, and a conversation it flags for abuse for up to two years (`data/ai/ai_models.json`).
- Sound from the microphone goes to Azure speech recognition, and what Ines says to Google Chirp 3. Neither keeps it.
- Nothing else gets the words. Deciding when the customer has finished is done in the app.
- The "About" button on the page says this, and what is kept.

## What is kept

A case and its conversation are kept in memory only, and no sound is saved. When a case closes, a short note of what was wrong and what helped is kept for the person, so that Ines knows it the next time: at most 10 notes, each for 90 days (`Keeping/Keeping.cs`).

Each person has one row in the table `alongside_person`: their notes and what they have used today. `AlongsideApp.Store.cs` reads and writes it.

- **Delete my data**, under "About" and there for guests too, empties the notes and the conversation on the page. What was used today stays, because otherwise a person could start the daily limit again by deleting their data.
- Nothing from before a deletion is kept after it. The row counts the person's deletions (`forgotten`), and every save names the count it knows in the same statement, so a save that began before a deletion writes nothing, on whichever instance the deletion was made. In the instance, an answer or a turn of a call reads the count of `Deletions` when it begins, and a case it closes after a deletion leaves no note. A deletion waits until the row has been read.
- Deleting an account deletes the row (`[PersonalData]`), and `EraseUserDataAsync` empties the notes with the same code as the button. Notes are only written into a row that exists, so a late note doesn't bring a deleted person back.
- Every night `ForgetOldAsync` deletes the rows of people who have not opened the page for 90 days. It also deletes the notes that were saved before the table existed (the platform's `ikon_reactive_storage`) when they are 90 days old. Notes of a person who comes back sooner are moved to the table.
- The logs hold user ids and the type of an error, never its message, and nothing that was said or written.

## Limits

`Limits` in `Keeping/Keeping.cs` has the numbers. Each person has 15 minutes of calls and 100 written answers a day (UTC). A minute is taken when it begins, and the call ends when none is left. An answer is taken before a model is called. The count is saved before it is used, and when it can't be saved nobody is answered. When the day is used up the page says so, and the machine still works by hand.

A minute of a call costs about 0.2 credits at the most and an answer about 0.01, by estimate and not measured, so somebody who uses the whole day costs about 4 credits. Typed text is cut at 1,000 characters. A call lasts 10 minutes at the most.

Opening the page calls no AI. The first press on the machine calls a model once, which makes the first answer faster, and it is counted as an answer.

Guests are let in, and each is a person of their own with their own day. The platform limits what all guests of the app together may spend.
