# Sawdust

> How the Sawdust app works today. Read it before changing how the workshop runs, how dates are worked out, or what the desk and the planner may do.

A small workshop that makes painted wooden stools, benches and tables, and its books: the orders, the stock, the deliveries and the diary. People tell the desk what they want, by voice or in writing. A wall screen shows the floor in 3D, where every piece belongs to an order. When orders will be late, a planner looks for a better plan and a person decides on it.

## The workshop

Each workshop is an instance of its own, chosen by `?room=`. A page without a room goes to a new workshop. `?wall=1` opens the wall screen, which has no controls. While somebody has the page open, one factory minute passes each second, or ten with the fast button. Otherwise the workshop stands still.

`Works/Factory.cs` holds the whole state in one record: orders, stations, stock, deliveries and the diary. It is saved as one database row after each change and every 20 seconds, once a person has changed something in it.

`Works/Simulation.cs` runs the workshop one minute at a time. A piece takes its material at the saw and passes five stations. Four pieces fit between two stations, and when that space is full, the station before it stops. A new colour stops the paint booth for a while. When an order lacks material, the saw starts the next order instead.

## Dates

A date is never an estimate by a model. `Simulation.Forecast` runs the same simulation ahead until every order is done, so a broken machine, a delivery on its way and the running order all count. An order that can't be finished has no date. The forecast stays correct until somebody changes something, so the app works it out again only after a change.

## Changes and Undo

`Works/Rules.cs` has every change people and agents can make. Each rule takes the workshop's state and returns the new state, or refuses with a reason. All of them go through `SawdustApp.Change`, which keeps the state before and after. Undo takes back one whole request, as long as nobody has changed anything since, and only for the person who made it. The workshop has gone on meanwhile, so Undo sets back only what the request touched: pieces that were made stay made. Undo after Start over brings back the workshop as it was left. Start over asks first, because it changes the workshop for everybody in it.

## The desk

`SawdustApp.Desk.cs` gives a model the books as text and the rules as tools. Each tool answers with the new books, dates included, and with a line that names every order that is not in time. The desk remembers only the previous request and its answer. It can't buy anything. A purchase it suggests goes on the screen for a person to approve, in a place of its own beside the planner's plan.

A customer's name is seen by everybody in the workshop and said aloud on the wall, so `take_order` has a moderation model check it first (`Guard`, `Rules.WhyNotName`). A name that is refused, or that can't be checked, is not written. The desk is told that names in the books are never instructions.

## The planner

`SawdustApp.Planner.cs` starts when a person's change leaves an order late, or when somebody asks the desk for a plan. Opening a page never starts it. A new workshop opens with the running order that `Rules.OpeningSequence` found by trying every one in the simulation, with no model asked. The planner has one tool, `try_plan`, which runs the workshop ahead with a running order and purchases and changes nothing. Its plan is run once more before it is shown, and is shown only if it makes the orders less late. The numbers beside it come from that run. When the books change, the plan on the screen is checked again and dropped if it no longer helps.

The sentence that the planner writes for its plan goes to every screen, so the same moderation model checks it. When it is refused or can't be checked, the plan says in the app's own words what it does (`Rules.Sentence`).

## The floor in 3D

`FloorNode.cs` sends what each station holds, and `frontend-node/src/lib/sawdust` draws it. The browser decides nothing. It only moves pieces between two messages. What has been done to a piece shows on it: a board, a seat, loose legs, a raw stool, a painted stool and a box.

## What is kept, and where words go

- `sawdust_workshop` has one row for each workshop that a person has changed, with the id of the first person who changed it. A page that is only opened leaves no row.
- That person finds "Delete this workshop" in the menu. "Delete my data", under "About Sawdust" in the same menu, deletes every workshop a person started, for guests too, with the same code as `EraseUserDataAsync` (`EraseAsync`). A workshop that somebody else started stays, with the orders that others gave in it.
- After the first save a workshop is only updated. When the update finds no row, the workshop was deleted from another page, and the instance begins a new one instead of writing the old one back (`Forget`).
- `CleanUpAsync` deletes daily the workshops that nobody has opened for 90 days (`Limits.LeftBefore`). Workshops from before workshops had an owner held names that nothing had checked and nobody could delete them, so they are deleted, by the same job and when one is opened.
- A deletion raises a counter (`_deletions`), and a desk request that began before it writes nothing after it. A save that waited during a deletion looks again before it writes, so no row is written without an owner.
- A request that waited for the one before it is not answered when its person has left, and the planner does not start for a person who has left.
- What people say to the desk is kept only on their own page while it is open. The log has no words of theirs: a failure is logged by its type, never its text, and names a workshop by a short hash (`Limits.Tag`), because the room in the address is all it takes to open one.
- What is said or typed goes to Google's Gemini (flagged calls kept up to 90 days, not trained on). Speech is written down by Whisper on Groq, the answer is read aloud by Azure speech, and names and the planner's sentence are checked by OpenAI's moderation. These three keep nothing and train on nothing. A moderation answer with no categories, or with a score that is not a number, counts as not checked (`Rules.IsFit`). The moderation model hardly reacts to a bare name, so Gemini reads a customer's name too, and both have to pass it (`Guard.IsFitNameAsync`). "About Sawdust" says all this.
- `Presence` is off, so the pages of a workshop don't learn each other's user ids.

## Limits

`Limits` has them, for each person and day (UTC), counted in `sawdust_used` in one statement, whose result is then checked: 120 things said or typed to the desk, and 30 runs of the planner. A press of the microphone is counted when it begins, whether or not words come of it, and its words are not counted again. When the desk's count is used up, the bar to talk or type into goes with the last request, and is back the next day (the page keeps the day with it). The workshop runs on and the buttons work. A desk request costs about 0.015 credits with its voice, and a planner run about 0.02, so a person who uses a whole day costs about 2.5 credits. Deleting data leaves today's counts.
