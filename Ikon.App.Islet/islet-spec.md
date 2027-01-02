# Islet

> How the Islet app works today. Read it before changing the painter, the paint box, the island or the drawing.

Islet is a tiny pixel island. Say what should live there, and an AI writes a small program that paints it. The
picture grows beside the program while the program is written, and then the thing is put on the island. No image
model is involved. Because a thing is a program, it can move, light up at night and be changed by asking.

Each person signs in and has one island, which nobody else sees.

## A thing is a program

`Painting/paintbox.js` holds the colours and the drawing functions, and is put in front of every program.
`Painting/painter.md` tells the model how to use them. A program names its thing, gives its size, says where it
`lives` (land, walks, water, swims or flies) and has a `paint(t)` that is called for each of eight frames.

`Studio` runs programs with `Ikon.Agentic.Compute`: a program reaches nothing but its own pixels, and is stopped
when it uses too much time or memory. Islet gives a run no files and no functions of the app. `SandboxTests` checks
this: a program that tries to use the network, the server, files, the clock, chance or code made at run time is
stopped, and one run leaves nothing for the next.

A picture comes back as one letter per pixel. The paint box keeps it within its size, but the paint box runs inside
the program, which can change it. So `Studio.PaintAsync` checks what comes back: the size, the number of frames, the
length and letters of each frame, and where the thing lives. A name is cut to 40 characters. `Studio.SoFar` closes the
open blocks of an unfinished program so that it can already run, which is how the picture grows.

`IsletApp.Paint.cs` asks the model, Gpt63Astra. When a program fails, its error and line go back to the model, three
tries in all. A change sends the thing's present program with the wish.

## The island

`Painting/island.js` paints the ground. `Island` reads that picture to know what is land and what is sea, which
decides where a thing may stand and where a new one is put.

Only the programs and their places are saved (`IslandSave`). The pictures are painted again when the app starts,
so a change to the paint box changes what is already on people's islands. Undo puts back the last move, change
or removal.

## What is kept, and when it is deleted

`IsletApp.Keep.cs` keeps three tables in the app's database. The first two are declared as `[PersonalData]`:

- `islet_island`: a person's programs and their places, and the day of their last visit. An island that was never
  changed has no row. A change is saved before the page shows it.
- `islet_used`: how many tries a person has asked of the painter today.
- `islet_deleted`: when an account was deleted, as a hash of its user id, for a day.

What a person typed is not saved. It is cut to 300 characters on the server (`Allowance.Cut`), whatever the page
sends, and goes to OpenAI, which writes the program, keeps the words for up to 30 days and
doesn't train on them. The app's log has the person's user id and the number of characters they typed, never the
words, and of a failed program only the kind of failure and its line. "About Islet" on the island says this.

- **Delete my data**, under "About Islet", deletes the person's island row with the same code as
  `EraseUserDataAsync`, and the island is as it was at the start. A painting that was on its way is stopped and
  isn't put down, and neither is an Undo that was waiting. Today's count of tries stays, or deleting would lift the
  limit.
- The daily `CleanUpAsync` deletes the islands that nobody has visited for 90 days, and the counts of days gone by.
- When an account is deleted, the platform deletes its rows in the first two tables. `EraseUserDataAsync` runs in
  an instance that is nobody's and leaves the time in `islet_deleted`. Every save checks that mark in its own
  statement, so a painting that was on its way in the person's own instance is not saved after the deletion.

Islands were first kept as each person's own state (`_save`). One that was changed moves to the database when its
person next comes, and the page waits for the old state to load before it shows an island. When the platform keeps
such state as rows of `ikon_reactive_storage`, the daily job deletes the old islands that nothing has written for 90
days, which it finds by the app's scope key. When the platform keeps it as files, each is in its user's own part of
the app's files and can be listed only with that user's id, which the app doesn't have for somebody who never came
back. Those files stay until the account is deleted.

## Limits

`Painting/Allowance.cs` gives one person 20 tries a day (UTC). Tries are counted, not paintings, and a change to a
thing counts like a new one. A try is counted and checked in one statement before the model is asked. When the
count can't be made, the model isn't asked. After the last try the painter says that it is done for today, and
moving, removing, undo, night and downloads go on working.

A try is one call to the model (`MaxRetries = 0`) and may use 6,000 tokens of output. A thing's program is about 1,500, so a painting costs about 0.1 dollars and a
day of 20 about 2. If every try used all of its 6,000 tokens, a day would cost 5.6 dollars. An island holds 40 things, and a
program has 3 seconds, 48 MB and 24,000 characters.

## The picture

`frontend-node/src/lib/islet` draws the island on a canvas in its own pixels: the sea, the coast, shadows,
walking, swimming and flying, and the night with its lights. `IsletNodes.cs` sends it the things. Walking about
happens only in the browser; the saved place is where a person put the thing, and the server checks that it fits.
The things are also ordinary buttons that only screen readers, keyboards and agents see.
