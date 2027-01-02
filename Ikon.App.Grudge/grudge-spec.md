# Grudge

> How the Grudge app works today. Read it before changing the fight, what the boss learns, what an AI may decide, or what is kept about people.

One enormous, vain boss, Duke Pomade, against everybody who comes. People throw cream puffs at his hair, dodge, hide behind lipsticks, help each other up and leap at his curls. Whoever is hit is flung and is back in two seconds. He watches how people fight, tells them so with the true number, and comes back in a new form that does something about it.

## The fight

`app/Ikon.App.Grudge/Rules` holds the rules, which know nothing about pages or AI. `Fight` decides everything 60 steps a second: where people are, what he does and who is hit. It reads no clock, so computer fighters can play a whole fight in no time. `Mover` moves a fighter, and `Kit` says when and where each attack strikes.

`Arena` runs the fight of one instance. The browser sends only what is pressed, and the server sends the arena back 20 times a second (`schema/`). A page moves its own fighter at once with `rules/move.js`, which has to do the same as `Mover`; a test compares the two.

Health grows with the people in the arena, and so do the falls they may have together. In a group, only the first three falls of one person count, so that a beginner can't lose it for all.

## Learning

**C# counts.** `Tally` counts dodges by side, throws by distance, attacks spent behind a pillar, who was helped and what hit. `Habits` finds what somebody does often enough that it is hardly chance. What he claims about people is a ready phrase with these numbers in it (`Phrases`, `private/phrases`), never a sentence from an AI, so that it is true. When he has lost a third of his health, and again after two thirds, he stops, says what he has seen and answers it for the rest of the round.

**An AI plans the next form as data.** After a round a model fills in a `FormDraft`: a title, looks, four to six moves and a boast. It gets the counts without names. `PlanRules` brings any plan within the limits and makes sure that it answers the two strongest habits. More answers would leave people no way to win. If the model fails or takes over nine seconds, `Planner` makes a form that answers the same habits. After a loss he keeps his title and looks, but gets new moves and 7% less health for each round he has won, down to 60%.

**Computer fighters prove that it can be beaten.** `Trial.Prove` lets them fight the plan and looks for a pace and toughness that are fair:

- an ordinary fighter wins at least 55%, alone and in a group of four. `Trial.Prove` aims for 85% at most when that fighter is alone.
- one who keeps a habit that the form answers wins at least 30%.

If neither the AI's plan nor the ready one can be made fair, he keeps his last one. Always helping the same friend and falling for the same attack have no computer fighter, so for those only the ordinary ones are tried.

`TrialTests` holds the balance with fixed seeds and few fights, so that it runs in about two seconds. Every ordinary style wins 40% or more of 20 fights against the first form. The next form answers every habit, and the one that `Trial.Prove` passes for dodging backwards still does, and leaves 30% to somebody who keeps the habit and 55% to an ordinary fighter. Whoever gives up hiding, or throwing from far away, wins at least 10 points more often against the form that answers it. Most of that difference comes from the habit itself and little from his answer, and the tests don't tell the two apart. If you change a move or a limit, these tests tell whether he can still be beaten.

## Talking to him

Between fights, and while he taunts, people can write or speak to him. A model words his answer and proposes a feeling and a promise, and `Temper` decides: one step of mood at a time, four answers for each person in a round, and one promise a fight, only when he has been flattered. Mood changes only how long he poses and how fast he is, and a promise is a slow start or lipsticks left standing. So an order to the AI can change nothing else.

## World boss and rooms

Without `?room=` everybody fights the boss of the world. An arena takes 16 people, and more people open more arenas. They all read the same form from the database before each round, and when two arenas beat the same form, the first win to be saved decides what comes next. If the end of a round can't be planned, said or saved, the next round opens all the same, with the form that the database has. With `?room=` friends have a boss with a history of his own. Anybody with the address can come in. `?card=` shows a win, and the link works for everybody who has it. The page doesn't tell which room the win was in. Whoever is named on it can take their name off there.

## What is checked

| What | How | When the check fails |
|---|---|---|
| A chosen name | A moderation model, then a language model, because a bare name says too little to the first | The name is not used, and the person is asked to try again |
| His answer | Short, no numbers, moderation | He says a ready line |
| His boast | Short, no numbers, no names, moderation | He says a ready threat |
| A form's title | Letters only, at most 26, moderation | He gets a ready title |

Moderation is tried twice. What it refuses is not shown, and neither is anything that it could not check. Until a name has been accepted, people have a nickname from `Words`, and an empty name brings it back. What people say to him goes to the model and is not shown to others.

## What is kept

`GrudgeApp.Store.cs` has the five tables:

- `grudge_person`: a chosen name, and whether the sound is off.
- `grudge_habit`: a person's counts against a boss, without the names of friends. He greets them with it when they come back.
- `grudge_winner`: who beat which form. The story and the cards show it with the name that the person has now.
- `grudge_used`: how much a person has used today of what costs money.
- `grudge_form`: every form of every boss. It holds nothing about a person.

All but `grudge_form` are declared as `[PersonalData]`. **Delete my data** in the name dialog and the deletion of an account run the same code, `GrudgeApp.People.cs`: the person's name, habits and wins go, and they have a nickname from then on. A fight that is going on is not stopped, but what it began to count before the deletion is not saved for them; `Keeping` sees to that in every instance. Only what they have used today stays when they press the button themselves, because a new count would give them a new day. The clean-up deletes it two days later.

The daily `CleanUpAsync` deletes a name and counts that nobody has used for 90 days, and a room with its forms and wins once nobody has fought there for 90 days. The story of the boss of the world stays, and whoever has been away that long is in it with a nickname. What people say is not saved or logged by the app.

## Cost

Ten minutes in one arena cost about 0.1 credits by estimate, most of it for his voice. The limits in `Allowance` hold for each person and day (UTC). They are saved, so neither a restart nor another room begins them again:

| What | Limit | After that |
|---|---|---|
| Rounds with his voice and a form planned by an AI | 100, counted for one person in the arena who has any left | Only his ready lines are spoken, the others are written, and `Planner` makes the form |
| Answers | 120 | He says a ready line, and the person is told to come back tomorrow |
| Greetings | 40 | He greets without the past |
| Names checked | 40 | The name can't be changed until tomorrow |

Somebody who uses all of it in a day costs about 5 credits.

## The picture

`frontend-node/src/lib/grudge` draws the arena: `game.ts` ties the pieces together, `hands.ts` reads keys, mouse and fingers, and `scene/` has the Duke, the room, the people, what flies and the warnings on the floor. All models are shapes made in code and all sounds are made in `sounds.ts`. The app credits three.js and its typeface in the name dialog.

## To make it your own

- **The boss**: `scene/duke.ts` and `scene/hair.ts` for his body, `scene/room.ts` for where he lives, and `branding/` and the theme in `GrudgeApp.cs` for the look around him. His name is in `GrudgeApp.View.cs`, `GrudgeApp.Rounds.cs`, `FormDraft.cs` and `grudge-view.tsx`.
- **His moves**: `Rules/Kit.cs` for when and where an attack strikes, with the same numbers in `kit.ts`, and `scene/duke.ts`, `scene/things.ts` and `scene/warnings.ts` to show it. `Plan.First` in `Rules/Plan.cs` is his first form. Run the tests afterwards, because they hold the balance.
- **His voice**: `Voice.cs` for the sound, `private/phrases` for his lines, `FormDraft.cs` for his character, and `Languages.cs` for another language.
- **His grudge**: `Rules/Tally.cs` for what is counted, and `Rules/Habits.cs` for what counts as a habit and which move answers it.
