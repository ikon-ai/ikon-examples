# Demake

> How the Demake app works today. Read it before changing the console, its games, the game maker or what the app keeps about people.

Demake is a made-up game console in the style of the 1980s. Its games run on the server, the
browser draws them with a small Rust chip, and up to four people play on one console from a link.
Making new games is switched off: see "Making a game".

## The console

`DemakeApp` runs one console per room at 60 ticks a second. A tick reads the pads, calls the game's
`Update` and `Draw` against a `Chip`, and sends the drawing commands it recorded to every client in
the room. No picture is sent: `demake-console.tsx` feeds the commands to the chip in `console/`, which
draws the pixels and makes the sound. No game code runs in the browser. The console sleeps while nobody is connected.

A game is a class that derives from `Cart`. It gets nothing but the `Chip`, so its limits are the
console's: 384x216 pixels, 64 colours, five voices and 256 bytes of save per player. A game that
throws or runs too long is restarted, and after three failures in a row the console goes back to the shelf, the game that lists the others.
`BuiltIn` lists the games that come with the console, and the shelf is the first of them. Only these games run.

## Rooms and pads

The instance is keyed by `Room`. `room.ts` gives a first visit a room of its own and keeps it in the
browser, and the Invite button copies a link with the room in it. A browser that cannot keep the room
gets a new one on every visit, never a room shared with strangers. Whoever has a room's link can play in it.
The first button a person presses takes the next free pad.

## Making a game

Nobody can make a game. The "Make a game" button opens a dialog that says so, and the app has no
path from a visitor's words to code that runs.

The reason is where a made game would run. `Maker/` holds the pipeline: `CartForge` asks a language
model for the source of one `Cart` class, `CartCompiler` compiles it, and the game would then run
inside the server's own process, with the server's rights. Two things stand between such a game and
the server:

- `CartFence` looks at what the compiler made of a game, never at the text, and refuses what is not allowed. A game has no
  attributes, namespaces, `using`, `extern`, `unsafe`, pointers, `stackalloc`, `typeof`, `async`,
  `lock`, `#` directives or query expressions. Every type and member it names, calls or gets as a
  value must be on the lists in that file (plain C#, collections, LINQ, maths, text and the chip's own
  types by name), or belong to the game. The language is pinned to C# 13.
- `CartGuardWriter` adds a call to `CartGuard` to every loop and function, and around every number
  that sets the length of a new array, text or list. The guard stops a frame after 20 million steps,
  64 MB of allocations, an array over 16 MB, or a call stack that runs out.

`CartFenceTest` holds the games written to get out. Most are refused when they are compiled, and the
ones that only loop or ask for memory run and are stopped by the guard. Its tests lower the guard's
step and byte limits (`CartGuard.LimitSteps`, `LimitBytes`), which nothing else does. That closes the
ways to the computer that were found. It does not make the process safe to share with a stranger's program, and
the fence cannot be made to:

- One call into the framework is one step, however long it runs. A sum over sequences joined to
  themselves thirty times never returns, and no thread in .NET can be stopped from outside.
- The framework calls itself as deep as a game's data is nested and does not check the stack. The
  hash of tuples nested a hundred thousand deep ends the whole process, for every room on it.
- The memory a game keeps from frame to frame cannot be told apart from the server's own, so a game
  that keeps a little more each frame fills the 256 MB of an instance within its per-frame limit.
- .NET has no security boundary inside a process. The lists are the only thing between a game and
  the server's files, network and database, and a list of names can be wrong in one place.

So making games stays off until a made game can run where it can do no harm: in a separate process or
sandbox without the server's rights, or in the browser. Games that earlier versions kept (`made-carts`) are not
loaded, listed or run, and are deleted with the rest of the old state (see "What is kept").

## Names and what others read

A player's name comes from the link (`?name=`). `PlayerNames.Clean` keeps its letters and digits, at
most eight, in capitals. It is not stored or shown to anybody else until `Checker.IsGoodNameAsync` has
passed it. That method asks OpenAI's moderation model and a small language model (Gemini 3.5 Flash-Lite, then GPT-5.4
mini if that fails). A moderation answer without scores counts as a check that did not run. Until then, when the answer is no, and when the check cannot run, the player has
the seat's name (P1 to P4) and a line on their own page says why.

## Questions to a language model

A game can ask the chip a question (`Chip.Query`, `Chip.Choose`), and the answer arrives a few letters
at a time. The answer is only text or a choice, and the game decides what it means. THE LAST BEACON uses
it for small talk. The question is the game's own text; nothing a player typed is in it. The model is
Claude Haiku 5.5. Its free answer is checked by the moderation model before the room sees it, and a
choice is one of the game's own lines. An answer that fails the check, or cannot be checked, comes back
to the game as a failed query, which every game draws.

## Limits

Counted per user id and UTC day in `demake_use`, and per room in `demake_room`, in the statement that reads the count:

- 200 answers a day for the games of one person (the player on the first pad that is held), and 400 for a room.
- 20 name checks a day for one person.

After that the games get failed queries and play on, a line on the page says so, and a new name is
not checked. A long evening of THE LAST BEACON asks about a hundred questions. One answer costs up to
about 0.01 credits and a name check about 0.001, so one person costs at most about 2 credits a day.
"Delete my data" does not reset the counts. No route the app uses trains on what it gets.

## What is kept

- `demake_score`: the five best scores of each game in a room, each with the player's user id and checked name.
- `demake_room`: when a room was last opened, and its count of answers today.
- `demake_use`: one person's counts for a day.
- A player's saved games, as per-user state the platform keeps (`player-saves`), for guests too while their browser keeps its guest identity.

The About dialog on the first screen says where names and questions go and what is kept. Its "Delete
my data" button, which works for guests, deletes the person's scores in every room and their saves,
and the rooms that are open drop them at once (`SomebodyForgotten`). A running game holds what it read
of a save in its own memory, so each of those rooms also restarts its game when the person holds a pad
there or the game has read or written their save (`SavesInPlay`), and keeps nothing the old game
writes for them. Deleting an account does the same through `EraseUserDataAsync`. One person's deletion
never touches another's scores.

A score is on its board from the frame that made it and its row is written afterwards. A room that
reads its scores again, after a signal it missed, keeps the scores whose rows are not written yet.

`CleanUpAsync` runs daily. It deletes the scores of a room nobody has opened for 90 days, counts older
than yesterday, and persistent state untouched for 90 days: saves, and the scores and made games that
earlier versions of the app kept there.

The log holds the kind of an error and never its text, and a room only as a short hash.
