# Alibi

> How the Alibi app works today. Read it before changing the logic of the cases, how suspects answer, or how the pages work together.

A detective game. Somebody did something absurd, three to five suspects were around, and at least two of them lie. Players question them aloud in their own words, lay two statements against each other to catch a lie, and name the culprit. It works alone and for a room full of phones.

## Rooms and pages

Each room is an instance of its own, chosen by `?room=`. A page without a room gives itself one before it connects (`frontend-node/src/lib/alibi/room.ts`), so the first screen is a case already. `?case=` opens a certain case in a new room, and `?time=` and `?questions=` say what the sender needed. The person who has been there the longest is the host, who chooses the language. Any page can be the big screen: it shows the QR code, has no vote, and is the only one that makes the sounds meant for everybody.

## The truth of a case

A `Plot` (`Game/Case.cs`) says who was where at four times, who lies about which time, and what each thing proves. Things never lie, and a suspect lies at most once. The culprit lies about the time of the deed. An innocent suspect lies too, and only their confession catches the culprit.

`Plotter.Make` makes random plots until `Logic.WhyNotFair` finds no fault in one: every lie can be caught, the culprit can't be caught at once, and `Suspicion.WhoCould`, which goes through every way the day could have gone that fits the cards, ends with one culprit. No AI takes part.

`Rules` (`Game/Play.cs`) holds the rules of play. Each takes a `Play` and gives the next one. A pair that doesn't fit costs one question, a hint two and a wrong name three. Naming is possible when somebody has been caught. A vote is counted when everybody has voted or after 30 seconds, and `Rules.IsVote` keeps the clock of a vote that is over from counting the next one.

## The words of a case

`WriteAsync` in `AlibiApp.Cases.cs` writes a case ahead. It starts with the first question of a case when the room has had none written yet, or when no case is left that nobody in the room has played. It also starts when somebody asks for the next case and there is none. The AI gets the finished plot and writes the people, the places and the texts (`Script.Writer`). `Wording.WhyNot` checks that the texts say what the plot says. A refused draft is written again with the reason. There are four attempts in all, the last two by a second model. The moderation model checks the words and the drawing of the room.

A written case stays in the app's private files for every room with that language. The two cases in `private/ready` need no AI and come first. Each has a file for every language in `Languages`.

## How a suspect answers

`Testimony.BriefOf` gives the AI the suspect's own day and nothing else. A lie is in it as if it were true, and the culprit's brief doesn't say who did it, so no trick question can bring that out. `Testimony.Check` then compares the answer with that day. It refuses an answer that names a place or a person that isn't in the day, and a second model tries once more. The times that the answer told turn up as cards on the board.

The question and the answer are moderated together, once, while the voice is made, so the check adds no wait. Nothing is heard before they pass, and nobody but the person who asked sees the question before then (`_asked` is that person's own copy). A refused question is never shown to the others. When the check fails twice, the question can be asked again. Calling a suspect a liar scores high on harassment, so `Rules.IsForAllAges` allows a higher score for harassment.

A suspect who is caught, and every suspect when the case closes, is cut short (`Talk.Hushed`): the answer that was on its way is cancelled and not counted.

Every suspect fidgets about one time, also the honest ones, so nerves are no proof.

## What reaches the browser

`_play` is `[ServerOnly]`. The pages are drawn from `Screen.Of`, which holds the culprit and the ending only when the case is closed, and the text of a thing only when somebody has picked it up. `_detectives` and `_mine` hold user ids and are `[ServerOnly]` too.

## What is stored, and how it is erased

- For each person, one value that follows them into every room (`_mine`): the names of the cases they have played, at most 200, and today's count of questions and new cases. Nobody types a name: a detective gets the name of an animal for the visit.
- What people ask is kept in memory while its case is on, so that a suspect remembers it. It is never saved and never logged.
- Written cases and their drawings are made by AI from a plot, hold nothing from a person, and are kept for every room. They don't expire.
- "Delete my data" in the menu is there for guests too. It empties the list of played cases and removes what the person asked in the room. Only today's count stays, or deleting would lift the limit. The case that is on is not added to the list again when it ends (`Rules.Forget`, `Rules.WhoRemembers`).
- When an account is deleted, the platform erases `_mine` itself. The app keeps nothing else about a person, so it has no erasure handler of its own.

## Cost and limits

`Game/Allowance.cs` lets one person have 300 questions and 12 new cases a day, counted by user id in every room. Beginning a case counts as ten questions, because its confessions and its ending are spoken. A question costs up to about 1.5 cents, nearly all of it the voice, and a new case up to about 25 cents, so one person can cost at most about 7.50 dollars a day. An evening of six long cases uses about 170 of the 300. On top of that, a person can ask 15 questions a minute.

At the limit the person reads "You have asked enough for today. Come back tomorrow for more." Somebody with no new cases left gets the ready ones again, with "That was the last new case for today."

## The figures

The page draws the suspects from the lists in `Game/Look.cs` (`figure.tsx`), and `acting.ts` has a pose for each `Mood`. The mouth follows the voice. Laying two cards that contradict tears the figure in two (`suspect-view.tsx`). The times in `ClashAsync` and in `ClashView` belong together.

## To make it your own

- `Game/Script.cs`: the worlds, the humour, how suspects talk and the style of the drawings.
- `private/ready`: the first two cases.
- `Game/Look.cs` with `figure.tsx` and `look.ts`: hats, clothes and colours. `things.tsx`: the things.
- `Game/Cast.cs`: the voices.
