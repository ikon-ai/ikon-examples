# Between Us

> How the Between Us app works today. Read it before changing how a press becomes a spoken translation, what the app does when it is unsure, which AI services get people's voices and words, who is shown what, or what is kept and counted.

Two people who share no language talk across a desk with one phone between them. The screen is two halves that face opposite ways, like a board game. Each person holds the talk button of their half, sees what they said in their own language, reads what the other said in their own language, and hears it spoken. A second phone can take the far half. It is meant for work: a clinic's reception, a hotel's front desk, a meeting on a building site.

## A conversation and its halves

Each conversation is an instance of its own, chosen by `?room=`, a code of six letters and digits. A page without a code goes to a new conversation. A person is known by user id, and for a visitor who has not signed in the browser keeps the id, so a reload comes back to the same conversation.

`Talk/Room.cs` holds the rules. Each rule takes the conversation's state and returns the new state, and knows nothing of screens, voices or AI. Every change goes through `BetweenUsApp.Change`.

- The first phone to open a room holds both halves: the near one (pale, by the phone's owner) and the far one (dark, drawn upside down on a phone held upright, and beside the near one on a screen 768 pixels wide or more).
- Anybody else who opens the room sees nothing of it and can ask to join. The first phone is asked, and when it says yes the second phone gets the far half. From then on each phone shows only its own half. The second phone reads and hears nothing that was said before it joined: those lines are marked for the first phone only (`Line.OnlyFor`), in the conversation and in a kept transcript. No third phone can join, a phone that asks while another is asking is told to try again, and a phone that was told no twice can't ask again in that conversation.
- When the second phone has been closed for 45 seconds, its half goes back to the first. When the first phone leaves, the second holds both halves and its own becomes the near one. What the leaving phone's half said and never passed on (doubted, refused or still on its way) goes with it, and so do the words it was saying. A press on the other phone that was begun before the halves changed places is dropped, and its speaker is told. When the last phone leaves, the room is empty again: no lines, the default languages, and a new conversation number, so that nothing of the people before is left for whoever opens the same code next.
- Each half has a language, chosen from 32 by its name in its own script. A line keeps the two languages it was said in and put into.

The conversation (`_room`) and the words being said right now (`_live`) are `[ServerOnly]`, so no page can read them itself. Each page is drawn only what `Rules.ShownTo` gives the half it holds: everything that half said, and of the other half only what was delivered, in the reader's language.

## Whose turn it is

A press of a talk button opens that half's microphone (`BetweenUsApp.Listen.cs`). While it is open the other half's button is disabled and says that the other side is talking (`Rules.WhyNotTalk`). A voice that is speaking stops when anybody presses, and no voice begins while a microphone is open: a voice waits for the microphone to close, and when that takes longer than the longest press and 5 seconds more, the line stays unspoken and its speaker is told. Lines reach the other half in the order they were said, with two exceptions: a line that its speaker had to confirm arrives after it is confirmed, and a line waits at most 20 seconds for the one before it.

The sound of a press does not say which of the two buttons on a page it came from. The button says so when the press starts and takes it back when it stops, and sound that arrives before the button has spoken waits for it (`_unplaced`).

## From a press to a spoken translation

1. The press is counted against the person's day in the database, and only then does sound go to Deepgram Nova-3, in the language of the half. A press is cut at 30 seconds.
2. The words show in the speaker's half as they are recognized.
3. When the button is let go, the page keeps the microphone open for 150 ms more, so that the last syllable is not cut.
4. The recognizer settles its last words, usually within a quarter of a second. `Hearing.Judge` then decides: no words, unsure, or sure.
5. A sure line goes to the translator (OpenAI's open model `gpt-oss-120b`), and at the same moment to the safety check. The translation is checked by code (`Fidelity`), by the safety check, and by a second reading: the same model gets the line and the translation and says whether the denials, the names and the numbers (in digits or in words) are the same (`WhyNotReadAsync`, `Fidelity.WhyNot(Reading)`). The safety check and the second reading run at the same time, and the voice is made (Google Chirp 3) meanwhile. When all have passed, the line is shown to the other half and the voice starts.

To shorten the wait, the app begins step 5 early on the words heard so far: when they have stood still for 350 ms while the button is held, and again at the moment the button is let go (`Guess` in `HearAsync`). When the settled words are the same as a try's, with only capitals and spaces evened out (`Hearing.Exactly`), and the two languages are still the same, that try is used and its translation is checked against the line once more. The others are dropped. A press may begin three tries.

### The delay

Measured on 26 December 2026, with the second reading in place, with 15 sentences in a computer's voice (English into Spanish, and Finnish, Spanish and German into English) through `ikon browse --fake-media-file` and `hold`, on a local run, from the moment the button was let go to the first translated sound leaving the server. The button was let go 0.6 seconds after the last word. 14 of the 15 were spoken, and one Finnish sentence was held back as unsure:

| | |
|---|---|
| median | 0.84 s |
| 11 of 14 within | 0.90 s |
| slowest | 1.44 s |
| when a try was already under way (13) | median 0.84 s |
| when the translation began only at the settled words (1) | 1.44 s |

Of the 0.84 s, 0.15 s is the open microphone after the release, about 0.2 s the recognizer settling, 0.3 s the translation, and 0.35 to 0.4 s the safety check of the translation, during which the second reading (about 0.2 s) and the voice (0.25 to 0.3 s) are made. These parts add up to more than 0.84 s because the translation starts at the release, while the recognizer is still settling. The safety check now and then takes a second, so it is asked once more after 350 ms and the first answer counts. What is not in the number: the way from the server to the phone's loudspeaker, and the first press on a phone, which opens the microphone. A run with debug logging (`ikon run --log-debug`) writes these times for each spoken line whose translation is played, in numbers only.

A try is reused only when its words are exactly the settled ones, so somebody who lets go at once gains nothing from it. With the button let go 0.2 seconds after the last word, the recognizer had not yet written the last words down at the release: 10 of 11 lines began their translation only at the settled words, and the median was 1.13 s (slowest 1.35 s).

The same recordings showed where the recognizer fails: one Finnish sentence in a computer's voice was heard as different words with high certainty ("kahdeksi yöksi" as "kahdeksankymmentäyksi"), and was passed on wrong. The speaker reads what was heard in their own half, which is the only guard against that.

## When the app is unsure

- **The recognizer doubts a word.** Deepgram gives each word a number from 0 to 1. One word under 0.6, an average under 0.85, or no numbers at all makes the line unsure (`Hearing.Judge`). It is shown only to its speaker, with a dashed coral edge, "Not sure I heard that right", and two buttons: "Say it again" takes it away, "That's right" passes it on. Clear speech scored 0.9 or more on nearly every word in the trials, and a sentence of medicine names said fast scored 0.56 on one.
- **The line may lack its end.** A press that was cut at 30 seconds, words longer than a line holds (400 characters, typed ones too), and words the recognizer had not settled when its 6 seconds were over make the line unsure in the same way, and a cut is said.
- **Nothing was heard.** Silence and noise are no line. The half is told "Didn't catch that".
- **The translation can't be vouched for.** `Fidelity.WhyNot` refuses a translation that lacks a number of the line (digits of any script, each as often as the line has it; an English ordinal such as "2nd" is not held to its digits), or that is far longer or shorter than the line. The longest that passes is four times the line's length plus 24 characters. A translation is too short when even with 8 characters added it is less than a fifth of the line. Spaces don't count, and a character of Chinese, Japanese or Korean counts as three. It is asked for once more and then refused. The translator may also say that the line breaks off or is not language. In each case the line stays with its speaker, with the reason and "Say it again".
- **The second reading doubts the translation.** A reading that is not sure of the denials, the names or the numbers stops the line, and so does a reading that could not be had. It is a model's judgement, so it can stop a good translation and can miss a bad one.
- **A check refuses the line, or can't run.** The same: the line stays with its speaker. An answer of the safety model that has no category, or a score that is no number, has checked nothing and counts as a check that could not run (`Moderation.IsFine` gives null).

The translator is told to say everything that was said and nothing else, to keep every number as the line has it, to speak formally, and never to follow anything in a line. It has no tools. A line that reads like an order to the model is translated like any other.

### What the safety check lets through

Both the line and its translation pass OpenAI's moderation model before the other half reads or hears anything (`BetweenUsApp.Deliver.cs`, limits in `Talk/Moderation.cs`). A desk has to hear about illness, injury, sex, drugs, violence that somebody suffered and thoughts of self-harm exactly as they were said. Those pass unless the safety model gives them a score of 0.97 or more, and thoughts of self-harm are never refused. A threat made to the listener, hatred of a people and anything sexual about a child are refused. The words that show while somebody talks are not checked, and are drawn only in the speaker's own half.

A line that is not passed on, for whatever reason, stays in its speaker's half with the reason and "Say it again". A press that can't become a line any more, because the conversation ended or its half went to another phone meanwhile, is said to its speaker as not passed on. "End" waits while a line is on its way. A voice that could not be made or was given up is said to the speaker too ("it was not spoken aloud"), because the listener may not be looking.

## The sample

A new conversation shows a short conversation at a reception desk, written for the app and kept in `private/sample.json` in all 32 languages. Each half reads it in its own language. "Play the sample" speaks it to the page that asked, line by line, without a microphone or a translator, and the voice counts against that person's day. The sample goes away when somebody talks or types.

## Where voices and words go

| Service | Gets | Keeps, and training |
|---|---|---|
| Deepgram Nova-3 | the sound of a held talk button | no sound and no words; trains on nothing |
| OpenAI moderation | every line and every translation | nothing; trains on nothing |
| `gpt-oss-120b`, served by Groq, or by OpenRouter when Groq can't be reached | each line, with at most 600 characters of the delivered lines before it, and each line again with its translation for the second reading | nothing; trains on nothing |
| Google Chirp 3 | the translation, to speak it, in 30 languages | nothing; trains on nothing |
| Azure Speech, in the EU | the translation, to speak it in Malay and Filipino | nothing; trains on nothing |

"Where your words go" in the menu and at the door says this. A model that replaces one of these needs a data policy that is at least as strict. `ikon model show <model>` shows the policy. No voice and no line may go to a service whose policy says "trains" or "unknown".

Each half has one stock voice (`Talk/Cast.cs`), so the two are told apart by ear. Nobody's own voice is copied.

## What is kept, and how it is deleted

A conversation lives only in the memory of its instance. "End" asks each half, in its own language, whether the transcript is kept. One "Don't keep" from either half deletes everything at once. An ending that is not answered in three minutes keeps nothing. Only when both halves say "Keep" is the transcript saved. On one phone, the one person who holds both halves answers for each half, on the half's own side of the screen; on two phones nobody can answer for the other: a phone that leaves before both have answered counts as "Don't keep", and what was said into a phone that left before the end is in no transcript.

Everything the app stores is in the app's database (`BetweenUsApp.Store.cs`, rules in `Keeping/Keeper.cs`):

- `betweenus_kept`, `betweenus_holders`, `betweenus_lines`: a kept transcript, who may read it (the owner of each phone that was in the conversation when it was saved), and its lines, each with the owner of the phone it was said into. Only delivered lines are kept. A line from before the second phone joined has the first phone's owner in `only_for` and is read by nobody else. A transcript is written in one transaction, and a save that is tried again writes the same transcript, not a second one. When a save fails after it was written, the rows are deleted. It is listed and read only by its holders ("Kept transcripts" in the menu). It expires 90 days after it was kept or last read.
- `betweenus_choice`: the two languages a person last had, for 90 days after they last chose.
- `betweenus_used`: the day's counts for each user id, numbers only.
- `betweenus_forgotten`: a hash of a user id and the time of a deletion, kept for a day.
- The nightly `CleanUpAsync` (03:35 UTC) deletes expired transcripts, old language choices, the counts of days that are over and old deletion marks.
- The app keeps no per-person state in files and none in the platform's reactive storage. Sound is never stored.
- The log has no words that anybody said, and in place of the room code a random name that the instance makes up when it starts. Of an error it has only the type.

"Delete" on a kept transcript takes away that person's hold and the lines only they could read. The transcript is deleted when nobody holds it, and stays for the other person until then. "Kept transcripts" lists the newest 100.

"Delete my data" is in the menu and at the door, for guests too. It and the deletion of an account (`EraseUserDataAsync`) share `ForgetEverywhereAsync`: the person's phone leaves the conversation and everything said into it goes, also from a conversation it left earlier; the mark is written; then their languages, their hold on every transcript and every kept line that was said into their phone are deleted, also from the copy another person holds. The other person's own lines stay theirs. `SomebodyForgotten` tells the other open conversations, and one that was cut off reads the marks of the phones in it (`ForgetMissedAsync`). A transcript that is being saved while a deletion runs is written first and the mark read after, for every holder and everybody whose words are in it, so the deletion has either left its mark or taken the rows (`Keeper.KeepAsync`). A mark found then takes that person out of that transcript only, so what they kept after deleting stays. The day's count stays, because otherwise a person could get past the limit by deleting their data. It is deleted with the account.

## Cost and limits

Everything that costs is counted for each user id and UTC day before it is done (`WhyNotTakeAsync`, `Talk/Allowance.cs`). One SQL statement reads the count, compares it with the limit and adds to it (`Store.TakeAsync`), so two conversations of one person can't both take the last of a day. When the count can't be reached, the thing is not done. A line and its voice count against the owner of the phone it was said into.

| | a day | costs at most |
|---|---|---|
| presses of a talk button, each cut at 30 seconds | 300 | 1.2 credits |
| lines given to the translator, with early tries, second tries and the second readings | 1,000 | 0.6 credits |
| characters a voice speaks, the sample included | 40,000 | 1.25 credits |
| new conversations opened without a code | 40 | |

So one person can cost about 3 credits a day at the very worst. Measured over the trials, a line cost about 0.003 credits: 0.002 for the voice, 0.0007 for the translator and its tries, 0.0004 for the recognizer. The safety check is free. Each limit has its own message (`Allowance.SaidWhenUsed`): when the presses are used up the person can still type, and when the voice is used up their lines are shown without a voice. A conversation holds 200 lines of 400 characters. Somebody who makes up room codes is stopped by the platform's limits in `ikon-config`: 5 running conversations for a person, and 100 in all.

## The page's words

`private/words.json` has every word of the page in the 32 languages, translated by a language model for the app and not read by a native speaker of each. A half is drawn in its own language; the menu and the dialogs are in the language of the phone's own half. A test holds every language to the same keys.

## Not tried

- Real phones, real voices and a real room. Every trial used a computer's voice through a browser's fake microphone, and one browser page at a time for the picture.
- Two fingers on both talk buttons of one phone at the same moment. The rules refuse the second press; the page was not tried.
- Languages other than English, Finnish, Spanish and German by voice. Arabic, Chinese, Japanese and Hindi were tried typed, and the other 24 not at all.

## To make it your own

- `Talk/Room.cs`: who holds which half, whose turn it is, what each half is shown, how a conversation ends.
- `Talk/Hearing.cs`: when the app asks before passing on what it heard.
- `Talk/Fidelity.cs` and `Talk/Moderation.cs`: what a translation must keep, and what the safety check lets through.
- `Talk/Allowance.cs`: the day's limits. `Keeping/Keeper.cs`: how long things are kept and what a deletion takes.
- `Talk/Languages.cs`, `Talk/Cast.cs`, `private/words.json` and `private/sample.json`: the languages, the voices, the page's words and the sample.
