# Hum

> How the Hum app works today. Read it before changing how a hum is heard, how the parts are written, or how devices stay in time.

Somebody hums a tune, and a band of five puppets plays it within about two seconds, with drums, bass, chords and a second voice around it.

## Rooms

The page without a room is for one person: every window has a `Band` of its own, and one instance serves them all. "Friends" moves to an address with `?room=`, where everybody shares one instance and one band. `?song=` opens a kept song, which waits for a press on Play because a browser is silent until somebody touches the page.

## From a voice to notes

The browser does all of it, in `frontend-node/src/lib/hum/hearing/`: `pitch.js` finds the pitch every 10 ms, `notes.js` turns pitches into notes, `beat.js` finds the tempo, the bar and the swing, `key.js` the key, and `tune.js` puts it together. A hum without pitches is read as knocks. Only the notes go to the server (`HumTune`). The recording stays in the page, and goes to the server only when the singer ticks the box in the Keep dialog.

The page keeps the recordings of its last 21 hums by number, as many as there are steps to undo. The band remembers which hum its tune came from (`Take` in `Band.cs`), also after an undo, so the box is offered only to the singer of that tune and the recording that is sent is the one of that tune.

These files are plain JavaScript, so that the tests run them through Jint. `node scripts/check-hearing.mjs 60` hums made-up tunes with computer-generated voices and prints how much of them is recognised correctly. Run it after any change there.

## From notes to a band

`app/Ikon.App.Hum/Music/` has the rules, without any UI: `Harmony` chooses the chords that carry the tune at the lowest cost, `Voices` leads the chords and writes second voices and answers, `Bassist` and `Drummer` follow the style in `Styles`, and `Arranger` puts them into rounds. `Desk` adds the small human differences, which depend only on the place of a note, so every device plays the same. The result is a `Score`.

Every change goes through a `Direction`: a press, a plain phrase that `Words` understands, or the AI's `BandIdea`. `Directing.Apply` keeps it playable. A new tune is played by the rules at once. The AI's name, chords and instruments come in at a bar line some seconds later, and not at all when somebody has changed the song in the meantime.

## What others read

- What the AI writes, a name for a tune or a line about a wish, is read by a moderation model before anybody sees it (`IsShownAsync`). The music never waits for that: it changes first, and the words follow about a third of a second later. Words that are refused or can't be checked are left out, and a ready line stands in for the reply.
- A name that a person gives a song is checked by the moderation model and by a second model, because the first hardly reacts to a bare name (`IsFineNameAsync`, `NameIdea`). Keeping doesn't wait for it. The song is stored with `is_checked` false, and until the name has passed, everybody but its owner sees "My tune" (`SongName.Shown`). A refused name becomes "My tune" for good, and the owner is told. A song that was stored before there was a check is checked when somebody opens it.
- Wishes are read by a model that doesn't train on them, and nothing a person wrote or hummed is written to the log.

## What is stored, and how it is erased

- `hum_song`: a kept song as notes with its name, and the singer's voice when the singer chose that. `hum_used`: how many AI answers and kept songs a person has had on one day.
- The shelf deletes one song with its voice. "Delete my data" in the About dialog, for guests too, deletes every song of the person. Only today's count stays, or deleting would lift the limit. It runs the same code as `EraseUserDataAsync`, which the platform calls when an account is deleted.
- `Keeping` makes sure that a song whose keeping began before a deletion is not written after it. Every instance of the app hears of a deletion (`SomebodyForgotten`), deletes once more after its own last write, and takes the link away from a band that plays one of the songs, also from its undo steps.
- Every night `CleanUpAsync` deletes the songs that nobody has opened for 90 days and whose owner has not been in the app either.

To add a style, add it to `Styles.All`. To add an instrument, add its notes to `scripts/make-sounds.py`, its range to `Sounds.cs`, its loudness to `sound/mixer.ts`, and its shape to `scene/instruments.ts`.

## In time together

The server has one clock. Each browser asks for the time again and again and believes the answer that came back fastest (`clock.ts`). The server never says "play now". It sends a `HumCue`: the whole score, and the moment on the clock when one of its bars begins, far enough ahead for every device (`Timeline`). `sound/live.ts` plays the old cue up to that moment and the new one after it.

A person on the pads hears their own press at once. The others hear it one bar later, at the nearest sixteenth, because no network is fast enough to bring the press to them sooner and still in time with the music. The pads hold only notes that fit the chord of the bar (`Pads.cs`).

## The sound

The instruments are single recorded notes in `public/sounds`, made by `scripts/make-sounds.py`, which also names the sources. `sound/mixer.ts` is the mixing desk for both the live sound and the download, with a calculated room and a ceiling that nothing passes. `sound/bank.ts` finds the true start of every note, because decoders move them by some milliseconds.

## Limits

The app waits up to 12 seconds for an AI answer. `Music/Allowance.cs` gives one person 300 AI answers a day, counted by user id in every room: one for each wish and one for each tune that is hummed. After that simple phrases go on working, and a new tune is played by the rules alone. A person can keep 60 songs a day and have 100 on the shelf. An answer costs about a seventh of a cent and a name check about a tenth, so one person can cost about 50 cents a day. A hum is at most 22 seconds. Named artists and songs that exist are declined kindly.
