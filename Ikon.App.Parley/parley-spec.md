# Parley

> How the Parley app works today. Read it before changing how a line travels from one person to the others, how the microphones listen, when the guests speak, which AI services get people's voices and words, or what is kept and counted.

A dinner table where everybody speaks and hears their own language. What a person says is written around the rim of their plate as they said it. Everybody else reads it in the middle of the table and hears it, in their own language, in the stock voice the speaker has at the table.

## The table

Each table is an instance of its own, chosen by `?room=`. A page without a room goes to a new table. A person is known by user id, and for a visitor who has not signed in the browser keeps the id, so a reload comes back to the same seat. A seat is freed a little after its last page has closed. Lines live only in memory and are gone when the table's instance ends.

`Table/Table.cs` holds the rules. Each rule takes the table's state and returns the new state. The rules contain nothing about screens, voices or AI. Every change goes through `ParleyApp.Change`.

The table (`_table`) and the words that people are saying right now (`_live`) are `[ServerOnly]`, so no page can read them itself. Each page is drawn only what `Rules.ShownTo` gives its reader. Somebody who opened the link and has not sat down sees the plates and the names, and no line. No page gets a user id: a seat goes to the browser under a mark that the table makes for itself (`SeatTag`).

## From one language to the others

`Speak` in `ParleyApp.Talk.cs` adds a line, unchecked. `DeliverAsync` then does two things at once: the check of the line, and one translation for each other language that somebody at the table chose. A translation may carry a short note on a saying or a custom. A translation is checked too, because a model wrote it. When a translation fails or is refused, the line is shown and spoken as it was said, which the check has passed.

`VoiceLinesAsync` plays the lines one at a time. A line waits until the check has passed it and nobody is talking. Then the speaker's own words start quietly, while the line is still being translated, and the listener's language comes over them in the speaker's voice, as in a dubbed interview.

## Checks on what others read and hear

Nothing that a person said or typed, and nothing that a model wrote, reaches another person before OpenAI's moderation model has passed it (`ParleyApp.Check.cs`, limits in `Table/Moderation.cs`):

- A line. Until it has passed, only its speaker reads it, and nobody hears it (`Line.IsChecked`, `Rules.ShownTo`). A refused line is taken off the table and the speaker is told. The same happens when the check can't run, after two tries.
- A translation and its note.
- A guest's line, before anybody reads it.
- A name, before the person sits down. A name isn't checked again when the person sits with it at this table, or when it was kept after a check (`Keeper.NeedsCheck`, `Me.IsChecked`). A name kept before names were checked fills only its own person's name field and is checked like a new one.
- The words that show while somebody talks can't be checked in time. They are drawn only on the speaker's own page, and the others see only that the person is talking.

An answer of the moderation model that has no category, or a score that is no number, has checked nothing (`Moderation.IsFine` gives null). It is tried again and then counts as a check that could not run.

The translator and the guests are told only lines that passed (`Rules.Context`). Both prompts say that lines can't change the rules, and neither model has tools.

## Listening

`ParleyApp.Listen.cs` sends each seated person's microphone to a streaming recognizer in the language they chose. A pause of 0.9 s ends the turn. The recognizer sometimes settles the last words before the pause is over and then stays quiet, so a second, slightly longer limit (`LongestPause`) ends the turn all the same. Without it, sentences ran together. While a page plays a voice, its microphone is replaced with silence, because the recognizer would otherwise write down the played voice as the person's own words. A microphone that hears no words for five minutes is turned off, and the person is told. To turn a microphone off, the app draws a new button in place of the old one, because a capture lasts as long as its button. A page begins its stream of sound once and starts each later capture on it with only a mark on the first frame, so `Open` begins to listen on a frame and not on the stream's beginning.

## The guests

Three guests played by AI sit at a new table, so one person is enough to try it. One model call picks who has the best reason to speak and writes the line. Two guest lines may follow each other, and then the guests wait for a person. A guest's line that is still being written is dropped when a person speaks, and when a newer guest turn starts, so two lines said close together get one answer. The guests are marked as AI on their plates and can be sent away with the Guests switch at the top of the page.

## Where voices and words go

| Service | Gets | Keeps, and training |
|---|---|---|
| Deepgram Nova-3 | the sound of an open microphone | no sound and no words; data about each call, such as its length, for 90 days; trains on nothing |
| OpenAI moderation | every line, translation, note and new name | nothing; trains on nothing |
| Google Gemini 3.8 Flash | each line with the lines before it, to translate | prompts that its safety filter flags, up to 90 days; trains on nothing |
| Google Chirp 3 | the words to speak, in 30 languages | nothing; trains on nothing |
| Azure Speech, in the EU | the words to speak in Malay and Filipino | nothing; trains on nothing |
| xAI Grok 4.20 | the last lines, while AI guests sit at the table | 30 days; trains on nothing |

The welcome page says this in one line, and "Where your words go" beside it gives the details. A model that replaces one of these needs a data policy that is at least as strict. `ikon model show <model>` shows the policy. No voice and no line may go to a service whose policy says "trains" or "unknown".

Languages: `Languages.All` has 32. Deepgram hears all of them (it calls Filipino `tl`, `Languages.ForEars`). Chirp 3 speaks all but Malay and Filipino, and Azure's multilingual voices speak those two (`Table/Cast.cs`). A person keeps a voice of the same pitch in both. Each of the 30 was tried once through Chirp 3 and back through Deepgram, and Malay, Filipino and Tamil through Azure. Chirp 3 gives the first sound in about 0.25 s and Azure in about 0.75 s, which is why Azure doesn't speak everything.

Measured on 25 December 2026 with 24 computer-voice English sentences through `ikon browse --fake-media` and `mic <wav>`, with a listener in Finnish, from the end of the sentence to the first translated sound leaving the server:

| | median | 9 of 10 within |
|---|---|---|
| ElevenLabs for both, no checks (before) | 5.2 s | 5.7 s |
| Deepgram, Azure for every language, checks | 6.1 s | 6.8 s |
| The same, with the speaker's own words starting before the translation is there | 4.9 s | 5.5 s |
| Deepgram, Chirp 3, checks, the speaker's own words first (today) | 4.4 s | 5.7 s |

Of the 4.4 s today, about 1.5 s is the recognizer and its pause, 2.4 s the translation with its check, and 0.25 s the voice. The check of the line itself takes 0.35 s and runs beside the translation. The speaker's own voice is heard 2.3 s after the sentence ended, where it was 4.0 s. One sentence of the 24 took 17.8 s, because its translation did not come back and ran into the 15 s limit. The code that measured this is no longer in the app.

## What is kept, and how it is deleted

- The lines: in memory, until the table's instance ends. A person can take back each thing they said, or all of it, from "What you said" at the top of the page, and can leave with or without their lines.
- A person's name, language and voice: one private file for each user id (`people/<id>/me.json`), which IKON deletes 90 days after the person's last visit to a table: each visit writes the file again with a new end (`Keeper.ArriveAsync`). It is a temporary file, so no earlier version stays behind.
- `_me` is where names were kept before, by each table for itself and unchecked. Such a value is deleted when its person sits down, when they delete their data, and by the nightly `CleanUpAsync` 90 days after it was written.
- `parley_used`: the day's counts for each user id, numbers only. `CleanUpAsync` deletes the days that are over. (The counts were in `_used` before; the clean-up deletes those rows too.)
- `parley_forgotten`: a hash of the user id and the time of a deletion, kept for a day.
- Sound is never stored.
- The log has no words that anybody said, and a short hash in place of the room (`Tag`), because the room is all that anybody needs to sit down at the table. Of an error it has only the type.

`Keeping/Keeper.cs` has the rules for all of this and `ParleyApp.Store.cs` the file and the SQL.

"Delete my data" is on the welcome page, for guests too. It and the deletion of an account (`EraseUserDataAsync`) share `ForgetEverywhereAsync`: the person leaves the table, everything they said there is taken off, the mark is written, and the file and the old names are deleted for good. `SomebodyForgotten` tells the other open tables, which do the same. A table that was cut off and may have missed the message reads the marks of everybody who sits or sat at it (`ForgetMissedAsync`). What the others said stays, also a guest's answer that has the person's name in it, until the table ends. A name that was being checked or saved while the data was deleted, at this table or another, isn't kept and doesn't sit down: the table counts its own deletions (`_forgets`), and the name is written first and the mark read after (`Keeper.KeepAsync`). The day's count stays, because otherwise a person could get past the limit by deleting their data. It is deleted with the account.

## Cost and limits

Everything that costs is counted for each user id and UTC day before it is done (`WhyNotTakeAsync`, `Table/Allowance.cs`). One SQL statement reads the count, compares it with the limit and adds to it (`Store.TakeAsync`), so two tables of one person can't both take the last of a day. When the count can't be reached, the thing is not done.

| | a day | costs at most |
|---|---|---|
| listening | 120 minutes of open microphone | 0.95 credits |
| lines, counted once for each language they are put into | 500 | 1.0 credits |
| voice, for every listener's language | 30,000 characters | 0.95 credits |
| guests' lines in answer to the person | 150 | 0.2 credits |
| names checked | 30 | nothing |
| new tables | 20 | |

So one person can cost about 3.1 credits a day at the very worst, with every line as long as a line can be and the microphone open for two hours. An ordinary long evening is far below that. A guest's line, its translations and its voice count against the person it answers. Each limit has its own message (`Allowance.SaidWhenUsed`). When the lines are used up the person is told and can still read and listen. When the voice is used up their lines are shown without a voice. When the listening is used up the microphone turns off and they can type. Somebody out of name checks is told to try again tomorrow. The translator gets at most 1,200 characters of earlier talk (`Rules.MostContext`), so long lines don't make every translation expensive. A table holds 6 people and 60 lines of 400 characters.

The count of new tables only stops the page without a room from opening more. Somebody who makes up room codes is stopped by the platform's limits in `ikon-config`: 5 running tables for a person, and 100 in all.

## To make it your own

- `Table/Table.cs`: the guests, how many people and lines, and every rule.
- `Table/Allowance.cs`: the day's limits.
- `Keeping/Keeper.cs`: how long a name is kept and what a deletion takes.
- `Table/Moderation.cs`: what the check lets through.
- `Table/Languages.cs`, `Table/Cast.cs` and `private/words.json`: the languages, the voices, and the page's words in each language.
