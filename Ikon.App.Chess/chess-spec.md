# Chess

> How the Chess app works today, and the rules its look and teaching follow. Read it before changing
> the board, the lessons, the duels or what is kept about people.

Chess is an app that teaches you to see what is happening on the board. You touch a piece and see what
it attacks, what guards it and what is in danger. You play computer opponents with different styles,
learn ideas and openings step by step, and play other people live.

## The engine

`Position` holds the rules: legal moves, check, castling, en passant, promotion and draws. `Search`
looks for the best move, and an `Opponent` changes how `Search` values a position, which gives each
opponent its style. `Coach.Analyse` turns a position into what the board shows: a grade and a reason for
every legal move, the threats, and what guards what. It all runs in the app, with no outside chess engine
and no language model.

## The board

The board is a custom React component in `frontend-node/src/lib/chess-board`. The server sends it one
analysed position, and the board shows a piece's reach and a move's effect without asking the server
again. The server checks every move that is played.

## Lessons

`Campaign` lists the chapters. A chapter in Basics teaches one idea in four steps: watch, play, spot and
alone. An opening or a defence has three: watch the line, play it with an arrow, play it from memory.

## People

Each person has their own instance of the app, with their games and progress. A duel is a `DuelCell` that
both players' instances connect to. The cell checks whose turn it is and whether the move is legal, and a
row in the database lets a restarted cell continue the game. `LobbyCell` pairs people who are waiting.
A finished duel changes both players' ratings once. What is saved and rated after a move is read from the
cell itself (`ReadAsync`), because the copy of the game in a player's instance can be a moment behind. Guests can play too, and each guest's browser counts as a person
of its own.

## Names and who is seen

Nobody's account name is read or shown. Each person plays under a game name: a nickname made from
their id (`Names.Nickname`, such as "Quiet Rook 47") until they choose one. A chosen name is cut to
letters, digits, spaces, hyphens and apostrophes, at most 16 characters, and checked by a moderation model
and a language model at the same time before it is saved. A name that is refused, or that could not be
checked, is not used, and the person is told so. A moderation answer that names no kind, or a kind without
a score, counts as not checked. The opponent in a duel, the person invited, and whoever opens a challenge link see the
game name.

"Show me to other players" starts off. Only a person who turned it on is listed under "Online now", can
be invited by others, and appears among "Top players". Turning it off takes them out at once. The lobby is
told last when somebody opens the app, and after telling it the app reads the person's row again, so a
lobby that can't be reached holds nothing else up and a person who has just deleted their data is not
listed again.

All of this is in the dialog behind **About**, on every page, and behind "Change" on the duel page. The
dialog also says what is kept.

## What is kept

| Table | What | Whose |
|---|---|---|
| `players` | The chosen game name and whether the person is listed | That person's |
| `ratings` | The rating, games and wins from duels | That person's |
| `used` | How many name checks the person asked for today | That person's |
| `duels` | A game between two people, with their ids and game names | Both players' |
| `challenges` | A position somebody made a link to | The author's |
| `forgotten` | When somebody deleted their data: a hash of the user id and a time, for one day | Nobody's: it holds no user id, and it has to outlive the account |

Lessons, settings and an unfinished game against the computer are values of each person that the platform
keeps (`_profile` and `_savedGame`): as files in a folder for each person, or as rows of
`ikon_reactive_storage` when the app's state is in its database.
`players`, `ratings`, `used` and `challenges.author_id` are declared as `[PersonalData]`.

**Delete my data** in the About dialog and the deletion of an account run the same code
(`ChessApp.People.cs`). The person's name, rating and challenge links are deleted, so the links stop
working. Their id and name are taken out of every duel: a game that is still being played ends as if they had resigned, a duel
that waits for an opponent is cancelled, and a finished one still says which colour won. They are also taken out of
running duels and the lobby. A
finished duel's row is final, so a late save from the other player can't bring the person back, and
ratings are worked out from the saved row, so a duel somebody left changes no rating. The deletion writes
its time into `forgotten`. A name that was being checked, a choice to be listed and a duel that any
instance began to save before that time are not saved after it: the save of a name checks the time in its
own statement, the save of a duel takes the person out first, and one person's saves and their deletion
take turns in the database (`LockPeopleAsync`). The button also
empties the person's lessons, settings and saved game. Only today's count of name checks stays when
they press the button themselves. Otherwise they could start the day's limit again by deleting their data.

The daily `CleanUpAsync` deletes names, ratings, duels and challenge links that nobody has used for 90
days, counts of name checks after two days and deletion times after one. It also deletes the lessons,
settings and unfinished game of a person who has not come for 90 days: every visit writes the day into the
profile (`Keeping.Seen`), so the newest of a person's files or rows says when they last came, and
`Keeping.Unused` picks the folders whose newest file is older. The app logs no names, and of an error only
its type.

The table `players` is made, and the account names in old duels are emptied, in one transaction at the
first start, so a start that fails halfway does both again.

## Cost

The only calls that cost money are the two checks of a chosen name. A person gets 20 a day (UTC),
counted in `used` in the same statement that allows the check. After that the name can't be changed until
tomorrow, and everything else works. Twenty checks cost well under a tenth of a credit by estimate.

## Rules for changes

- The board shows what is happening: light shows reach, red is danger, green is protection, magenta is a pin.
- The board explains itself. Screens have names and short labels, and no chess notation.
- The look is minimal, mostly black and white, with no borders or drop shadows. Night is the default look,
  and Paper and Terminal are the others.
- A whole game fits on the screen without scrolling, and the page does not jump when something appears.
- A move is made on the board, with no second tap to confirm it. "Preview moves" in the Style menu shows a
  move's effect for a moment before it is played, and is off by default. Puzzles, book lines and duels
  never preview.
