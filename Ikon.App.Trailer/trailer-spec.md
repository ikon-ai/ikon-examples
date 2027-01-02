# Trailer

> How the Trailer app works today. Read it before changing the script, the cut, the making of a film, what is checked, kept or counted, or the player.

A person says what a film is about in a sentence, and gets a trailer of about half a minute with pictures, a narrator, music, cards and a title. One press then turns each picture into filmed footage. They can ask for a change, share a link and delete a film. Three films made with the app ship in `public/samples`, so there is something to watch at once.

## The script and the cut

A language model writes a `Script`: the title, the look, the cast, the kind of music, the narrator and 5 to 7 scenes. `Scripts.Check` refuses one that can't be cut, and the writer tries again with the reason.

`Cut.Of` decides when everything happens. The narrator decides the length of a shot, so a picture never leaves before its line ends. The player and the music both follow the same cut.

## Making a film

`TrailerApp.Studio.cs` makes the parts at the same time where it can. The first picture is drawn alone, because the others are drawn from it to keep the same cast. The music waits for the voices, because they decide how long the film is. A part that fails is made once more, and a second failure stops the film and tells the person. A part that a model declines is not asked for again, and the film stops there.

Filming costs far more than the rest, so it starts only when the person presses Film it. One video model is asked once for each shot (`Filming.ShootAsync`). When it declines a picture, or the check refuses the clip, the shot stays a picture for good (`Shot.IsStill`): no other model is asked, because that would film what the first one's safety filter stopped. The person is told that the shot stays a picture. A shot that only broke can be filmed again.

A change is a new film. `Film.From` keeps every picture, clip and voice whose words are the same in the new script, and copies their files. The old film stays in the list.

## Where the words, pictures and sound go

| What | To whom | What they do with it |
|---|---|---|
| The sentence the person types | OpenAI, for moderation and for the writer (`Gpt63Astra`) | Kept 30 days against abuse, not trained on. The app does not keep it: it is not in `film.json` |
| The script, for the check | OpenAI's moderation, always, and Google (`Gemini35FlashLite`). Also OpenAI (`Gpt54Mini`) when Google fails or refuses | Not trained on |
| Each picture, for the check | The same three as the script | Not trained on |
| Each clip, for the check | Google (`Gemini35FlashLite`) | Not trained on |
| The descriptions of the pictures | Google (`Gemini31FlashLiteImage`) | Not trained on |
| The narrator's lines | Google (`Gemini38FlashTts`) | Not trained on |
| The pictures, to be filmed | Google (`Veo31Fast`), on its route in the United States | Not trained on |
| The music | ElevenLabs (`ElevenLabsMusicV25`) | It doesn't say whether it trains. It gets only words that `Films/Scores.cs` holds, and two numbers |

The video model has a second route, through a company that may train on what it gets. That route is global only, and `ShootAsync` names the United States as the region, where only Google's route exists. No model of the platform makes music to a given length on a route whose terms are clear, so the music was kept and its text made the app's own: the writer picks one of six kinds by name (`Scores`), and anything else it writes there gives the usual kind.

The page says this under About, and every trailer has "Made with AI" under the screen and in the text that Share sends.

## What is checked

Nobody but its maker opens a film before every part of it has passed (`Film.IsChecked`, `Film.MayBeOpenedBy`). `Guard.cs` checks:

- the sentence the person typed, by a moderation service, before the writer reads it;
- everything in the script that somebody reads, hears or sees drawn (`Scripts.Told`), by moderation and by a language model that refuses public figures, findable private people, existing characters, private details and accusations. An invented character with a full name is fine;
- each picture before it is stored, by moderation and by a language model that looks at it;
- each clip before it is stored, by a language model that watches it. The moderation service takes no video.

A language model's refusal counts only when a second reading agrees (`Verdicts.ConfirmedAsync`): the first reader is small and answers at once, and it sometimes refused the invented name of a character, which ended harmless trailers. The second reading is by the other model, or for a clip by the same one, and it gets time to think. A refusal by the moderation service needs no second reading.

Something that is refused stops the film, or leaves the shot a picture. Every refusal is logged at info with who refused and why: the moderation service's categories, or one of the reader's reasons in `Verdicts.Reasons`, never words from the trailer. A moderation answer without scores, and a reader's answer that doesn't say whether the thing is fine, count as a check that didn't run (`Verdicts.OfModeration`, `Verdicts.OfReader`), and the check is tried a second time. When a check can't run, the film is kept for its maker only, and Check to share runs the check again. A film from before films were checked has no mark and is treated the same. A changed film is checked again.

## Limits

`Films/Allowance.cs` counts for each person and day (UTC), in the table `trailer_use`. Everything is counted before it is made, each part together with its check, in one step with the row locked (`TakeAsync`), so two pages can't both take the last one.

| Part | A day |
|---|---|
| Attempts of the writer | 5 |
| Pictures | 21 |
| Lines of the narrator | 24 |
| Pieces of music | 4 |
| Filmed shots | 7 |
| Checks | 100 |

That is about three new trailers, some changes and one trailer filmed. Somebody who uses all of it costs about 5.1 credits: 2.6 for the video, 1.0 for the pictures, 0.7 for the music, 0.6 for the scripts, 0.1 for the narrator's lines and 0.1 for the checks. A trailer costs about 0.5 credits, and filming it about 2.6. When the day is used up the person is told so, and watching, sharing and deleting go on. "Delete my data" leaves the count.

## Files, links and deletion

A film's media are in the app's public files and its `film.json` in the private files, under `made/<film>`. The film's id is a random number, so a link says neither who made it nor how to find another one. The table `trailer_film` says whose each film is, when it was last opened and whether it was finished. Films from before that are under `made/<a hash of the maker>/<film>`, and get their row when their maker next opens the app. Those films were saved with the sentence their maker typed. `film.json` is written again without it when the film gets its row and when its maker is shown it (`Film.WithoutIdea`); the platform keeps the replaced content for 30 days, and nobody can restore it.

A film's pictures and voices are public files from the moment they are written, so the film gets its row before the first of them (`Filming.MakeAsync`), marked as not finished. A making that fails deletes the files and the row. When the instance stops in the middle, the row stays, and the daily `CleanUpAsync` deletes the files of every film that is still not finished a day after it began. "Delete my data" finds such a film by its row as well: it deletes the files written so far, and leaves the row without the person's id, so that the clean-up also finds what the making writes after the deletion.

Only the maker can film, change, check or delete. A person keeps at most 24 films, and the oldest is deleted after that.

- Deleting a film deletes its files at once, without the 30 days in which a deleted file can otherwise be restored, and its link stops working. A copy of a picture or clip that a browser or a network has saved can be served for up to two days.
- "Delete my data" under About deletes all of a person's films this way. It runs the same code as the deletion of an account (`EraseAsync`).
- A film can still be in the making when its maker deletes their data. The deletion leaves a mark in `trailer_gone`, under a hash of the id, for a week, and a film that began before the mark is not saved (`Film.MayBeKept`).
- A film that nobody has opened for 90 days is deleted by the daily `CleanUpAsync`, with the counts and marks of past days. Opening means that somebody was shown the film (`Filming.OpenAsync`): by a link, by a press on its poster, or as the maker's newest film when the page opens. It is noted at most once a day.

The log has a short hash of a film's id, never the id, and never what somebody typed or a model wrote.

## The player

`frontend-node/src/lib/trailer` plays a film in the browser. The player keeps time by the sound, and each frame shows the shot, card or title that belongs at that moment. A shot shows its clip when it has loaded, and its picture before that. A browser starts sound only after a press, so a film opened from a link waits at its poster. Each browser window shows its own film. All of a person's windows share the list of films and the progress of a film that is being made. The values the page is drawn from are `[ServerOnly]`, so a browser gets what the screen shows and nothing else of a film.
