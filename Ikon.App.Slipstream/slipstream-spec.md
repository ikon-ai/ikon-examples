# Slipstream

> How the Slipstream app works today. Read it before changing how a car drives, how a race is decided, what the commentator may say, or what a track may be.

People race eight cars on a big screen with their phones as wheels, or alone on the page, while a commentator talks about what they do. An AI makes a new track from a sentence.

## Rooms and screens

The page without a room is for racing alone: every window has a track of its own (`Paddock.cs`), and one instance serves up to 16 windows. "Race together" moves to an address with `?room=`, where everybody shares one instance and one track. In a room a page is one of three things:

- `?stage=1` is the big screen. It shows a QR code, and later the race.
- `?wheel=1`, which the QR code opens, is a phone that steers a car on the big screen.
- Neither: somebody elsewhere, with their car on their own screen.

`?track=` opens a certain track. Somebody who races alone also sees its best lap as a ghost.

People take the cars at the back of the grid, and computers drive the rest. A car whose driver does nothing goes back to the computer after a few seconds, and the driver gets it back at the first touch. So a race never stands still, and the page can start one before anybody has touched anything.

A room holds 16 pages (`MaxClients`). A 17th page would open a second instance of the room, with a race of its own.

## Why the big screen is split

Each person who steers with a phone, or with the keys of the big screen, has a part of it with their own car seen from behind: two people side by side, three or four in two rows, five or six three across, seven or eight four across. Television cameras show the whole race better, but nobody can steer a car that they see from the front, or that is out of the picture. A camera that holds everybody only works when the cars stay close together.

The television cameras have the parts that nobody drives in: the empty one when three, five or seven people race, and the part of somebody who has finished. They have the whole screen when nobody there steers, and behind the lobby.

## One set of rules for driving

`frontend-node/src/lib/slipstream/rules/drive.js` holds the shape of the road, how a car drives and how the computer drives it. The browsers and the server run the same file (`Rules/Road.cs`, through Jint), 60 steps a second. It reads no clock and no random source, and imports nothing. A car that rolls back over the line and comes forward again is in the lap it was in, with the time still running. The numbers to tune are in `FEEL`.

The server's race is the one that counts: starts, laps, crashes and results. A browser sends what its driver does and never where the car is.

- `RaceInput` is sent without a delivery guarantee. Each message repeats the last steps, so a lost message costs nothing.
- `RaceState` comes about 20 times a second with all cars. The browser starts from it and drives on to the present with the same rules (`run.ts`), so its own car answers at once. What the server saw differently is blended in over a few frames.
- A browser sends its steps a little ahead of time. The server tells it how early they arrive, and it keeps the lead as short as the connection allows.
- A phone has no picture to keep in step with, so what it sends counts at once.

## The commentator

Everything that may be said begins as a fact in C#, and no AI decides what has happened.

- `Rules/Watch.cs` looks at every step of the race and finds the news: a pass that has settled, a slingshot, a crash, a feud, a photo finish. A crash is counted together with earlier races of the same day, which a room keeps.
- `Rules/Caller.cs` decides what to say and when. News grows old in one and a half to five seconds, big news cuts off small, and silence is filled.
- News is said with a ready phrase (`private/phrases`, `Rules/Phrases.cs`), which needs no AI and starts at once.
- For quiet moments a language model writes a line ahead of time about one numbered fact from `Rules/Facts.cs`. The line is dropped when it holds a number or a name that isn't in its fact, when the people in it have changed places since, or when it is seven seconds old.

A written line also has to pass the safety check. It is written ahead, so the check delays nothing that anybody waits for.

When the model, the check or the voice fails, the ready phrases go on, and the words are always on the screen.

To add a language, add its phrases to `private/phrases` and its name to `Languages.cs`. The tests check that nothing is missing.

## Tracks

A track is a small record (`Rules/Track.cs`). The four ready ones are in `Rules/ReadyTracks.cs` and need no AI. For a new one a language model fills in `TrackDesign.cs`, and what a person wrote reaches it only as a wish. `TrackRules.Check` brings every number and colour within the limits. Then the computer driver completes a lap on the server, and a track it can't drive cleanly is made rounder until it can (`Rules/Proof.cs`). When no track comes, the old one stays and the page says so. A track that is finished while a race is on opens when that race is over, under its results (`Rules/TrackChoice.cs`). The track's name is checked like a person's, at the same time as the computer drives its lap. A name that is refused or could not be checked becomes "Mystery Track".

## What is kept

Tracks made from a wish, a person's best lap on each track when they race alone, and the results of a room, from which the season table and the commentator's memory are worked out (`Rules/Season.cs`). Each person's best counts, not only a lap that beats everybody (`Rules/LapBook.cs`), so a track still has a best lap when its fastest driver deletes their data. A lap from a room is never kept: it is the room's best lap until the room closes, and the public record knows nothing of it.

A person's name, the language of the commentary and whether they hear it are kept too. They are in the database because a room is another instance than the page for racing alone, and they have to be the same in both. Laps and results hold only the person's id, and the name is looked up, so a new name or a deletion counts everywhere at once.

What people say, write or are called never goes into the log.

## Names

The best lap's name goes to everybody and the commentator says names aloud, so a name is checked before anybody else sees it (`SlipstreamApp.Checks.cs`): by a safety model and by a language model, because the first hardly reacts to a bare name. Until it has passed, and when it is refused or the check fails, the person is "Number 8". A name in the database that was never checked is checked when it is read for others, and is a number until then. A start takes over the names that people are still typing, and only from a field that its person has changed (`Rules/NameFields.cs`), so a page that still shows an older name can't bring it back.

## Deleting and forgetting

"Delete my data" in the settings, on the phone's page too, deletes the person's name, laps, results and tracks. It is the same code that runs when an account is erased (`EraseUserDataAsync`). `Rules/Keeping.cs` is what makes it hold: everything written about a person goes through it, and it refuses whatever began before the deletion, such as a race that is still going on. All instances of the app hear of a deletion and do the same.

Every night what nobody has used for 90 days is deleted: names, tracks, rooms' results, and laps, but the best lap on a ready track stays, without its name.

## Limits

For each person and UTC day (`Rules/Allowance.cs`, counted in `slipstream_used`): 30 tracks from a wish, 60 races with a voice and 40 new names. In a room a race counts for whoever hears it first. After that tracks wait until tomorrow and the commentator goes on in writing. The count is the one thing a deletion leaves for the rest of the day, because deleting it would give a new day.

## The picture

`scene/stage.ts` draws everything with three.js, once for each part of the screen. `picture.ts` adds the glow and the colours at the end. A machine that can't keep up gets fewer pixels. All sounds are made in the browser (`sounds.ts`): the engine follows the revs of the car.

The colours of the cars are in `track.ts` and again in `SlipstreamApp.View.cs`, and the two lists must match.
