# Front Desk

> How the Front Desk app works today. Read it before changing the call, the hotel's rules or the picture of the hotel.

A person calls Hotel Kaarna, a made-up hotel in Lapland, from the page, and an AI receptionist books them a room and things to do. They can talk or type. The hotel is drawn beside the call: a window is lit when somebody sleeps in the room that night, and the person's own window lights up when their room is booked. Pressing a window says whether that room is free, and a keyboard, a screen reader or an agent gets the same rooms as a list.

## The call

`PageCall` is a phone call whose other end is the browser: the page's microphone and its speaker. `PageLine` puts typed words into the same conversation, and starts speech recognition only when sound comes from the microphone. `Ikon.Voice` holds the conversation over them as it does over a real phone line, so the same receptionist could answer a phone number.

A call lasts ten minutes at most, and ends when its page closes. A person has one call at a time, on one screen. Counting a call's first minute waits for the database, and a call does not begin for a page that was closed during that wait (`CallRules.For`).

## Whose turn it is

`Ikon.Voice` asks a judge, at every change on the line, whether the caller has finished speaking. Unless a conversation is given a judge, that is the Jev model, reached through OpenRouter, which gets every word of the caller and may keep them for a time that depends on who serves the call. `app.Voice.Answer` has no way to give a conversation its judge, so the app makes the `VoiceConversation` itself, sets `Judge` and runs it.

The judge is `Call/PauseJudge.cs`, which runs in the app and sends nothing anywhere: the caller has finished when no voice has been on the line for 0.7 seconds, and typed words are finished when they are sent (`CallRules.IsTurnOver`). It cannot tell a pause in the middle of a thought from the end of one, so a caller who stops to think may be answered too early. `Ikon.Voice` drops such an answer when the caller goes on. It also picks no filler word, so "one moment" is no longer said while an answer is made, and it does not tell a voice in the room from the caller.

Measured on 26 December 2026 with twelve English sentences in a computer's voice, through `ikon browse --fake-media` and `mic`, from the last sound of a sentence to the first sound of its answer. With Jev the median was 3.2 seconds, and one sentence of the twelve got no answer. With the pause judge the median was 2.7 seconds, and all twelve were answered. Jev had a filler word said before three answers, 1.3 to 3.4 seconds after the sentence. Neither call dropped an answer for beginning too early. The sentences had no pauses inside them, so this says nothing about a caller who stops to think.

## The voice

`Call/PageVoice.cs` speaks what the receptionist says with Google Chirp 3 (the voice Aoede) in English, Finnish and German. Google keeps nothing of the text and trains on nothing. `Ikon.Voice` has no setting for the voice: its `PhoneLine` always speaks with ElevenLabs, whose policy on training is not known, and the greeting has the guest's name in it. So `PageLine` uses `PhoneLine` only to listen, with Azure speech recognition, and sends everything that is said to `PageVoice`. The filler words of `Ikon.Voice` ("one moment") are spoken once for each language and kept in memory for everybody. They are made when the first call in that language begins, not when the page opens.

Measured on 25 December 2026 with 24 sentences in a computer's voice, eight in each language, through `ikon browse --fake-media` and `mic`: the first sound of the voice came 0.35 seconds (median) after its text was ready, the same as with ElevenLabs. Azure's multilingual voice took about a second. From the end of the caller's sentence to the first sound of the answer the median was 2.6 seconds before and 3.1 after. The language models take most of that time, and the computer was much busier during the second measurement, so that difference says little about the voice.

## The receptionist

`Reception` says who the receptionist is and which tools they have. The tools are the only way to change a booking. A change waits until the caller has finished speaking. A cancellation needs the caller to have spoken after being asked if they are sure. When the hotel refuses something, it throws a `HotelException`, whose message tells the receptionist why.

After a call a language model writes at most four short notes about the guest, which the receptionist has at the next call.

## The hotel

`Hotel` holds the rules and one person's bookings. Its other guests, and the places they take in the activities, are computed from the room and the date. They are the same every time, are stored nowhere, and are shared by everybody.

## Where the words go

- What is said and typed goes to Anthropic's models (Claude Haiku answers, and Claude Sonnet reads the call after each reply). After a call, a model of OpenAI writes the notes. None of them trains on it. Anthropic and OpenAI keep what they get for up to 30 days, and Anthropic keeps a call it flags for abuse for up to two years (`data/ai/ai_models.json`).
- Sound from the microphone goes to Azure speech recognition, and what the receptionist says to Google Chirp 3. Neither keeps it.
- Nothing else gets the words. Deciding when the caller has finished is done in the app.
- The "About" button on the page says this, shows what the desk remembers of the person, and has "Delete my data".

## Data

Each person has an instance of their own, and one row in the table `frontdesk_guest`: their bookings, their name and notes, the language of the call and what they have used today. `FrontDeskApp.Store.cs` reads and writes it, and `Keeping/Keeping.cs` has the rules. Sound and transcripts are not stored.

- A stay that is over is dropped when the person opens the page.
- "Start over" and "Delete my data" are the same thing, there for everybody: the bookings, the name and the notes go. The language of the call stays, and so does what was used today, or deleting would give a new day.
- Nothing from before a deletion is kept after it. The row counts the person's deletions (`forgotten`), and every save names the count it knows in the same statement, so a save that began before a deletion writes nothing, on whichever instance the deletion was made. In the instance, `Deletions` refuses a booking or the notes of a call that began before the deletion. A deletion waits until the row has been read.
- Deleting an account deletes the row (`[PersonalData]`), and `EraseUserDataAsync` empties it with the same code as the button. Only a row that exists is written, so a late note doesn't bring a deleted person back.
- Every night `ForgetOldAsync` deletes the rows of people who have not opened the page for 90 days. It also deletes what was saved of a guest before the table existed (the platform's `ikon_reactive_storage`) when that is 90 days old. A guest who comes back sooner is moved to the table.
- The logs hold user ids and the type of an error, never its message, and nothing that was said or typed.

## Limits

Each person has 15 minutes of calls a day (UTC), counted in `Allowance`. A minute is taken when it begins, and the call ends when none is left. The count is saved before the minute is given, and when it can't be saved no call begins. When the day is used up the page says that the reception has closed, and the hotel and the bookings can still be looked at.

A minute costs about 0.2 credits at the most (two language models, a recognizer and a voice), by estimate and not measured, and the notes after a call about 0.01. Somebody who uses the whole day costs about 3 credits. Typed text is cut at 1,000 characters. Opening the page calls no AI.
