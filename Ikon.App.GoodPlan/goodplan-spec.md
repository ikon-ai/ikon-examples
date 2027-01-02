# Good Plan

> How the Good Plan app works today. Read it before changing the rules, how comics are judged and made, or how the pages work together.

A party game. Something absurd is about to go wrong, everybody says their plan, and an AI tells in a short comic how each plan went. It works for one person alone and for a room full of phones.

## Rooms and pages

Each game is an instance of its own, chosen by `?room=`. A page without a room gives itself one before it connects (`frontend-node/src/lib/comic/room.ts`), so the first screen is a game already. A page with `?album=` shows only that album. The person who has been there the longest is the host, whose page has the sound on. The host can make a page the big screen: it shows the QR code, and nobody waits for a plan from it.

## The rules

`Game/Rules.cs` holds the rules and the limits. Each rule takes a `Game` and gives the next one, and none knows about pages or AI. Every change goes through `GoodPlanApp.Change`, because phones answer at the same moment. A `WhyNot` method says why something can't be done.

A game has three rounds. A plan that works gives 300 points, half works 200 and backfires 100. A plan whose comic the host skipped before it was written counts like a lost comic: 200. When that comic is written after all, the plan gets the points the judge gave. A vote gives 100 more. There is a vote only when somebody has two plans to choose from that aren't their own.

## Making a comic

`MakeAsync` in `GoodPlanApp.Studio.cs` starts when a plan is sent, so that most comics are ready before their turn. One call judges the plan and writes the whole comic. Then the three pictures and the four spoken lines are made at the same time.

`Game/Verdict.cs` checks what the judge gave before it counts: three panels, a reason, and a quote that really is in the plan. Words that only claim a result, or give orders to the judge, can only backfire. A refused comic is written once more by a second model, and after that a comic about a lost comic is told.

The illustrator gets the hero's portrait and the situation's picture, so that both look the same in every panel. A second company's illustrator takes over when the first is late or refuses. A room draws at most five pictures of comics at once, in the order in which the comics are told. The comics of a round have at most 24 pictures. A situation that somebody wrote gets one of its own, and at most five of those can wait. Its picture is kept under its writer and not in an album, because it waits from one game to the next.

## Telling a comic

`RunAsync` in `GoodPlanApp.Show.cs` runs a round. It sends a `Beat` for each step, and every page plays the step by itself: first the picture and the sound, then the narrator (`BeforeWords` there and `BEFORE_WORDS` in `story.ts` have to be the same). The narrator reads the plan before the first panel, beside the hero, which also hides most of the waiting. When a picture or a voice doesn't come in time, the show goes on without it.

The sounds are made in the browser (`sounds.ts`). The names in the enum `Sound` are the ones the writer can choose from.

## All ages

Names, plans, situations, described characters and every picture are checked by a moderation model with `Rules.IsForAllAges`. Slapstick scores high on plain violence, so that category has a looser limit. A name is read by a second model too, because the first hardly reacts to a bare name.

What the AI writes is checked in the same way: a whole comic at once, and a situation as the AI put it. The pictures and voices of a comic are begun during its check, so the check takes no time that anybody sees, but nothing is shown or read aloud before it has passed. A comic that doesn't pass, or that nobody could check, becomes the one about a lost comic.

A check that fails is tried once more. If it fails again, the text or the picture is refused: a plan can be sent again, and a picture counts as not drawn. The host can remove a comic, a waiting situation or a whole album. A comic that is removed stops being made (`Game/Workshop.cs`), so the pictures that aren't drawn yet aren't paid for.

## Albums and what is kept

After each round the comics are saved as an album: the words in the app's private files, the pictures and voices in its public ones. It is written again when a picture or a voice of a told comic comes late. Whoever has the link can open it. A host keeps the last 12. `Game/Gallery.cs` knows where everything is. An album says who made what only by a hash.

- The one who made a comic can take it out of the album, and so can the host.
- "Delete my data", where a person chooses their character, is there for guests too. It removes their name, character, comics, the situations they wrote that still wait and the albums they hosted, with the same code as `EraseUserDataAsync`. Only today's count of comics stays, or deleting would lift the limit.
- A game can be going on while somebody deletes something on another page. Each removal leaves a mark for a week, and a game looks for marks after it has written its album. An album whose host has deleted their data is not written again, so the comics of that game so far are gone.
- Every Monday albums and described characters that nobody has used for 90 days are deleted, and so are the pictures of games that nobody finished and, after a week, those of situations that people wrote.
- The pictures are public files, so an address that somebody has already opened can work for up to a day after a comic is removed.
- The log has ids and reasons, never a plan or a comic.

## Limits

`Game/Allowance.cs` lets one person have 30 comics a day, which is ten games, 10 situations of their own and 6 described characters. The count follows the person into every room. A comic costs about 0.12 dollars, nearly all of it pictures, so a person can cost about 4 dollars a day.

Plans, names and looks go to language models, illustrators and a narrator whose companies don't train on them. `ikon model list` shows each model's terms, so read them before you change one.

## To make it your own

- `public/situations/situations.json` and the pictures beside it: what goes wrong, in each language.
- `Game/Cast.cs` and `public/cast`: the characters.
- `Game/Script.cs`: how the judge judges, the jokes, the drawing style and the narrator.
- `Game/Languages.cs`: the languages of the narrator.
