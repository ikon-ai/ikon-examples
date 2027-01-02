# Ringer

> How the Ringer app works today. Read it before changing the rules, how the Ringer imitates people, what it may show, or how the pages work together.

A party game. Everybody answers the same question. An AI, the Ringer, writes an answer as one of them, and the others guess which of the two is real. It works for three to eight friends on their phones, and for one person at a table of made-up characters.

## Rooms and pages

Each game is an instance of its own, chosen by `?room=`. A page without a room gives itself one before it connects (`frontend-node/src/lib/ringer/room.ts`), so the first screen is a riddle already: a ready one about a character, from `private/ready.json`. A page with `?card=` shows only that card. The person who has been there the longest is the host, whose page has the sound on. The host can turn their own page into the big screen, which only shows the game.

`RingerApp._game` holds which answer is real. It is `[ServerOnly]`, because any page can read an app's other reactives, and a page gets only what its own view draws. Until the reveal the two answers are drawn in the same way, with the same keys, sizes and drawing time.

## The rules

`Game/Rules.cs` holds the rules and the limits. Each rule takes a `Game` and gives the next one, and none knows about pages or AI. Every change goes through `RingerApp.Change`, because phones answer at the same moment. A `WhyNot` method says why something can't be done.

A right guess gives 100 points. The person who was imitated gets up to 200, by how many were fooled, and the Ringer up to 100. The rounds are in `Rules.RoundsFor`: written, drawn, spoken, and a last one in which the Ringer's own answer lies among everybody's under made-up names. Nobody draws when nobody has drawn a face, because the Ringer would have no hand to copy.

With fewer than three people, characters from `private/writers.json` fill the table. Their answers are written there, so they need no AI, and their guesses are made by `Game/Detective.cs`. They write in English, so that game is in English.

## Imitating

`RingerApp.PutOn` begins the imitations when a round begins, and the drawing when the game begins, so that they are ready when people are. `Forger` lets a model write three drafts from the person's own lines. Then plain code works on them: `Game/Habits.cs` counts how the person writes, corrects each draft to match those habits and puts the closest draft first. For drawings a model gives a few points for each stroke, and `Game/Hand.cs` draws them with the size, the shake and the open rings of the person's own drawings.

A spoken answer is kept only as text. Both answers get the same capital and full stop, and nobody's voice is recorded or imitated. The Ringer has one voice of its own.

What gave each person away (`Game/Tells.cs`) is counted from what they wrote, against the rest of the table. When no habit differs enough, the page says so.

## What may be shown

- Everything a person writes, draws or asks is checked before others see it.
- A name, a drawing and a question for the table are read by a second model besides the moderation model, which lets the names of tyrants through. When a check fails, the person is asked to try again and nobody sees anything.
- An imitation has to pass a moderation model and a reader (`Guard`, `Game/Checks.cs`). The reader comes from another company than both writers. Only when it fails does its stand-in read, and that one is the same model as the second writer. When nobody could check, the imitation isn't shown.
- The person sees the imitation after they have answered, and can throw it away for nine seconds. The next draft takes its place, or somebody else is imitated. One that its person has not had on their page is never shown.
- When there is no imitation in time, the round goes on without it.

## What is kept

The room is in memory only. It is forgotten two minutes after the last page has closed, unless somebody comes back before that (`Game/Vacancy.cs`), and what people write is never logged. The Ringer's ready lines are kept as sound files.

A card is the only thing about a person that is saved, by their own press. It holds nothing by anybody else, so a duel with a friend's question never gets on one (`Rules.BestOf`). The person on it can delete it. `Game/Cards.cs` keeps the cards, and deletes those that nobody has opened for 90 days.

"Delete my data" is on the pages where people sit down and wait, at the end of a game and on a card, for guests too. It deletes the person's cards and takes them and everything they wrote out of the room, with the same code as `EraseUserDataAsync`. Their lines are in the riddles of a game that is on, so that game ends and the others are back in the lobby. A game can be open on another page meanwhile, so a deletion leaves a mark for a week, and whoever writes a card looks for marks afterwards.

## Limits

One person can start 20 games a day at all tables together (`Game/Allowance.cs`). The count is saved with the person, and deleting one's data doesn't lift it. A game costs about 0.10 dollars, so a person can cost about 2 dollars a day.

What people write, draw and say goes only to models whose companies don't train on it. `ikon model list` shows each model's terms, so read them before you change one.

## Measuring the imitation

`RingerApp.Measure.cs` plays riddles about the six characters and lets two models from other companies than the writer's find the real answer. Guessing finds half. Run it on a local run:

```
ikon browse --text-only --step-timeout 500 --timeout 560 --steps 'as boss+admin: call measure [3,"ringer","",48]'
```

The first number is how many lines the Ringer has read. `"plain"` asks the model without any lines, and `"other"` uses another character's real answer. Both show whether the judges can tell people apart at all.

Results of December 2026, 48 riddles and two judges a run. The judges always know eight lines by the character:

| The fake answer | Lines read | Real one found |
|---|---|---|
| The model's plain answer | 0 | 96 of 96 (100%) |
| Another character's real answer | - | 89 of 96 (93%) |
| The Ringer's imitation | 1 | 126 of 192 (66%) |
| The Ringer's imitation | 3 | 120 of 192 (63%) |
| The Ringer's imitation | 6 | 111 of 192 (58%) |

So the imitation works: a judge who knows the character does only a little better than guessing (50%). More lines seem to help, but the step from 66% to 58% can still be chance. An imitation takes 2 to 3 seconds, and the slowest took 10.

The characters' answers were written by an AI too, and the judges are AIs. So this compares models and prompts, and says little about how often friends are fooled.

## To make it your own

- `private/questions.json`: what is asked, in each language.
- `private/writers.json`: the characters, and `private/ready.json`: the riddles of the first page.
- `Game/Script.cs`: how the Ringer imitates and what it must never do.
- `private/lines.json`: what the Ringer says.
- `Game/Look.cs`, the theme in `RingerApp.cs` and `frontend-node/src/lib/ringer/actor.ts`: the colours and the figure.
