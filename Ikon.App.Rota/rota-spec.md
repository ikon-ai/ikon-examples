# Rota

> How the Rota app works today. Read it before changing what the model may decide, the rules, the solver, or who sees what.

Say who can work when, in plain words, and get a shift plan that the app's own solver has checked against every rule, with a reason for every cell. People's wishes arrive typed or spoken, from the manager and, by the team's link, from each person on their own phone. An AI turns each wish into one of nine kinds of rule. Code writes the sentence the person confirms, builds the plan, checks it, measures how fair it is, and answers "why me?" for any shift.

The first screen is an invented hospital ward: fourteen nurses, two weeks, fifteen wishes, a solved plan, and one conflict that the ward's manager has already settled. It is fixed text in `Rules/Sample.cs`, and no model makes it.

## Who shares what

One instance for each team, chosen by `?team=`. The manager's screen and the team's phones are pages of that instance, so a change is on every page at once. The page without a team is the example: all visitors share that instance, and each page there has an example of its own in memory, which nobody else sees and which is gone when the page closes. The example's plan is solved once for the week it starts in, before the first visitor comes, and again when that week has passed. Guests are let in, each browser as a user of its own.

- **The manager** is the user who saved the team. Only they change the team, take or decline wishes, drag shifts, approve trades, free a name and solve.
- **A team member** is somebody who opened the team's link and picked a name. The link is one for the whole team, and nothing checks that the name somebody picks is theirs. A name can be picked once; the person can let go of it, and the manager can free it in the team form. Picking a name shows nothing private, because a wish's words belong to the user who wrote them.
- **Anybody with the link** sees the plan, the names, who can take charge, and how many hours, nights and weekend shifts the plan gives each person.

The first screen and the menu list the teams a person saved or picked a name in ("Your teams"), each with its link and, for their own, a delete. A guest is told that a team saved without signing in belongs to that browser, beside a "Sign in" button. Signing in does not move a guest's teams to the account.

`Rules/Views.cs` builds what each page is sent, for its reader; `Rules/Board.cs` decides who may do what. Both are tested without the app.

- A team member is sent everybody's shifts, their own wishes with their own words, their own contract hours and fair shares, and for their own shifts the reasons.
- They are not sent another person's contract hours or fair shares (a fair share of no nights would say who must not work nights), another person's wish or its words, or a rule the manager set about anybody. A reason from a rule they may not read is "A rule your manager set" when the manager set it, and is left out when it is a colleague's wish. Of the people who could take a shift instead they get the order only, without points or reasons; of those who could not, a labour rule that anybody can count from the plan, without the contract's hours, or "Not available".
- The broken rules are sent as marks on cells; their text, which can name a wish, goes to the manager only. A manager can look at the plan as any team member would see it.
- What the plan itself shows can still let somebody guess: a person with no nights in two weeks is seen to have none.

## What the model does, and what it never does

`Script.cs` and `RotaApp.Wishes.cs`. Claude Haiku 5.5 on Amazon Bedrock in the EU or the United States, a route that keeps nothing and trains on nothing (`data/ai/ai_models.json`). The route without a region is not used.

- The model gets the words (one line, at most 240 characters), the names in the team, the plan's days with their weekdays, today's date in the page's time zone and who is speaking. It answers with at most three rules, each a kind and its blanks, and whether something that was said fits no kind.
- The nine kinds are in `Rules/Wish.cs`: days off, not on a weekday, never one kind of shift, at most a number in a row, at most a number a week, two people not together, two people together, a preferred kind of shift, one wanted shift. Each is a must or a wish. Working together is only ever a wish. A day off also frees the night before, which would end that morning, and the sentence says so.
- `Rules/Heard.cs` checks every rule the model gives against the team before anything is shown: the kind must be one of the nine, the person must be in the team, a team member can ask only for themselves, a day must be in the plan (days off that run past the plan count for the days in it), a number from 1 to 7. A blank the kind uses that is filled with something that can't be read refuses the rule. What fails is dropped with a reason written in code.
- The sentence a person confirms is written by code from the rule (`Wish.Say`). No text a model wrote is shown to anybody.
- The model never sees the plan, the other wishes or the rules, and decides nothing about them.
- A wish is read beside the page's other presses, so a drag or a "why me?" never waits for the AI. An answer is taken only for the page and the wish that asked for it: one that arrives after the page sent another wish, closed, lost its board, or let go of the name it had is dropped.
- A team member's wish is bound on the server to the name they hold when they confirm: a sentence written for another name, or about another person, is refused.
- The same wish is not taken twice. A team member is told "already there" only about wishes they may read, so a rule the manager set about them does not show through.
- A spoken wish goes to Deepgram Nova-3 first (keeps nothing, trains on nothing), then to the same model as text. The microphone press is counted in the database when it is pressed. The page records for at most 12 seconds and sends the recording whole, cut at 12 seconds, and only for a press that the server counted: when the person stops before the server has answered, the recording waits for the answer and is thrown away on a no. The server hears at most 12 seconds of it and refuses one that is more than a second longer, and one for a press it did not count.

## The rules

`Rules/Labour.cs`, one file meant to be edited. They are this app's own example rules, not any country's law, and the page says so.

- 11 hours of rest between the end of one shift and the start of the next.
- At most 40 paid hours in a week of the plan, or the person's contract when that is lower. Weeks are counted from the plan's first day, which can be any weekday.
- A shift over 6 hours has a 30-minute break that is not paid, so an 8-hour shift counts 7.5.
- At most 6 days in a row, and at most 4 nights in a row.
- Shifts are early (07–15), late (15–23) and night (23–07), and a night belongs to the day it starts on.
- Nothing is known of the days before the plan: everybody starts it rested and with no days in a row. The page says so.

A plan is one row for each person with one cell for each day, so nobody can have two shifts in a day. Each shift needs a number of people, set for weekdays and for weekends, and can need one person who can take charge.

`Rules/Model.cs` holds everything that says whether a plan is allowed and what it costs. The solver, the check of a finished plan, the check of a drag and the explanations all call it. The one thing written twice is the count of the people and skills a shift lacks, which the solver keeps for itself. Each broken rule has a size (people missing, hours over, days over), so that making a broken rule worse counts as breaking it.

## The solver

`Rules/Solver.cs`. It starts from the plan there is: each person's row is kept whole where it is still allowed. It gives the shifts that somebody must work first, fills the shifts that the fewest people can take, then tries a fixed number of small changes (400 for each person-day, between 4,000 and 700,000), keeping those that make the plan better and, less and less often, one that makes it a little worse. It never gives a person a shift that a labour rule or a must forbids. What it can leave is a shift that is short, or a shift somebody must work and does not have; each counts as a missing person in the search. Last it goes through every cell until no single replacement makes the plan better. In the app it stops at 3 seconds, in the search or in the last pass, and the page then says that it did. The solver makes its own random numbers, so the same team, wishes, seed and plan to start from give the same plan on any machine, unless the time limit was hit.

- "Every rule holds" on the page is `Model.Check` of the whole plan, done after every change: a solve, a drag, a trade, Undo, a changed team or wish. It is a check of that plan, not a property of the solver.
- What a plan pays, in points, is in `Rules/Weights.cs`: a price for each wish it does not keep, and for each person the square of how far their nights, weekend shifts and shifts are from a fair share. A fair share follows the contract, and whoever must not work nights is left out of the nights.
- While it searches, the solver also pays 1.5 points for each cell it changes from the plan before, and 8 for a cell the manager placed by hand, so one new wish moves few people and does not undo the manager's moves. The points on the page are without these prices.
- A solve is one step of Undo: the plan from before it comes back, marked as out of date.
- The answer is put on the board only when the board is still as it was when the solver began. Otherwise the manager's page says that the plan is out of date, beside "Solve again", on a phone too.
- One plan is solved at a time in an instance, and a person can start 10 solves a minute.

## When the rules cannot hold together

`Rules/Proof.cs`. Nothing here ends in an error: wishes that cannot hold are told as a conflict, with the wishes named.

- First it counts, without solving. A shift somebody must work that another of their musts forbids, two shifts one person must work on one day, a shift that more people must work than it needs, a week that needs more shifts than the team's hours allow, or a day that needs more different people (or more people who can take charge) than the musts leave free, is impossible whatever the solver does. The page then says "These can't all hold", with the day or the week, the numbers (how many are needed, how many the team has, how many the musts limit), and every must that is part of it. Somebody with two musts for the day is named with both.
- When counting proves nothing and the solver still leaves a rule broken, the page says "No complete plan found", and that this is not a proof that there is none.
- For all but the week, it then tries turning musts into wishes, one at a time (at most six, within 3 seconds for all of them, 1.5 on the example), each solved from the plan that is on the board, and offers only those that gave a plan with every rule kept, the cheapest plan first. The page says how many of how many it tried. A fix that is offered was solved; taking it solves the same thing again.
- When the day lacks two people or more, no single change can be enough: none is tried or offered, and the page says how many of the musts must change at least. When each single change was tried and none worked, it says that too. It does not try two changes at once, lowering the cover, or adding a person; it says that those would help.
- When the manager takes a fix, the must becomes a wish, the plan is solved again and the board keeps a note of the conflict and the wish. The note goes when the wish does.
- A conflict is cleared when a wish in the plan or the team changes: it was counted for the wishes as they were.

## Why me, and moving a shift

`Rules/Explain.cs`.

- Pressing a shift shows what the shift needs, whether that person is the only one on it who can take charge, and what that one cell costs and saves in points, term by term. Then everybody else who is free that day: for the manager, how many points worse the plan would be and the biggest reasons, or the rule that forbids it.
- The manager drags a shift to another cell. When the drag begins the server checks every cell it could go to and sends the answers, so the page shows at once where it can go, and beside the finger the rule a cell would break or break more. It says "Every rule holds" only where the whole plan would break nothing after the drop, and "Breaks nothing new" where other rules stay broken. A test compares this with a full check over many random plans and moves. A drop is done whatever it breaks: the manager decides. Every rule that no longer holds is marked on the plan and listed, and Undo takes back up to twenty moves, trades and solves. Onto a cell with a shift, the two change places. By finger, a drag begins after holding a shift still for a moment, so that a swipe scrolls the plan.
- A press that names a cell (a drag, a drop, "why me?", asking for a trade) carries the number of the plan the page showed. When the plan has changed since, it is refused or not opened.
- A team member can ask to trade one of their shifts for a shift of somebody who has picked their name. Only trades that break no rule that holds now are offered, the best for the plan first. A trade names the two shifts with their dates and kinds. The other person agrees, then the manager approves. A trade whose shifts are no longer as named, or that would now break a rule, is not shown and cannot be agreed to or approved; Undo of a move brings it back, and a solve that is put on the board deletes it. A trade goes when either person lets go of their name.

## Names and words

- Only the manager types names. On the example no other person sees them, but the model that reads a wish gets them, as in any team. On the example a name typed over one of the invented nurses is a new person, without that nurse's invented wishes. Before a team is saved, and whenever its names change, OpenAI's moderation model (keeps nothing, trains on nothing) reads the new ones. A name that does not pass, or a check that could not run, saves nothing and says so; the form stays open with what was typed.
- The team form is taken only for the team it was opened on, so a form left open on one device cannot undo what another saved. A corrected name changes nothing else: the plan, Undo, the wishes and the notes stay, and nothing is solved. Any other change keeps each person's row by their id, is solved from that plan, and can be undone.
- A team member's words go to their manager, so the same model reads them when the wish is confirmed. Words that did not pass, or could not be checked, are not kept: the rule goes to the manager as its sentence alone, and the person is told. The manager's own words are shown to nobody else.
- The logs hold user ids, counts, times and the type of an error. They hold no words, no names, no rule, and only the first four letters of a team's id, which is the key to its link.
- Names, sentences and words on the page are marked so that a feedback screenshot leaves them out.

## What is kept

`RotaApp.Store.cs`, five tables. The example is never saved.

- `rota_team`: a team's owner and, as one document, its people, cover, plan, which cells were placed by hand, and settled conflicts. Deleted by "Delete this team" or the delete in "Your teams", by its owner's "Delete my data" or account deletion, and 90 days after anybody last opened or changed it (noted at most once a day).
- `rota_member`: which user picked which name.
- `rota_ask`: a wish (its rule, and its words when they were checked) or a trade, under the user who asked. Deleted when it is removed or done, with its team, and with that user's data; a trade also with the data of the user who agreed.
- `rota_used`: what a person used each day, and under `*` what everybody used together. Deleted two nights later. It stays through "Delete my data", or deleting would lift the day's limits.
- `rota_forgotten`: when somebody deleted their data, under a hash of their id, for 91 days. Every write of something that belongs to a person, the saving of a new team included, checks it in its own transaction, so nothing that began before a deletion is written after it.

A team saved from the example starts clean: its wishes get new ids and carry no words, the example's own note is left out, and an open conflict names the new ids. "Save as my team" gives the team its id at the first press, so a second press saves the same team.

A team's document is only ever updated, never inserted again, and only by a version that is not older than the one saved, so a deleted team is not brought back and an older instance cannot overwrite a newer one. A save that finds no team means it was deleted from elsewhere: the pages say that it is gone. A write that fails is tried again; after three failures the page says that the latest changes are not saved yet. One row that fails five times while other writes go through is given up, and the page says that something was left out. A team that cannot be read shows a notice with "Try again". A note whose wish is gone is not read back.

"Delete my data" is in the menu on every page, for guests too; deleting an account runs the same code (`EraseUserDataAsync`). It deletes every team the person owns, with everybody's wishes in it, and in other teams their wishes, trades and name. The plan of a team they were only a member of stays: it is the team's, and the manager's page says that the plan is out of date. The instance that is asked deletes the rows; the others only let go of what they hold. A deletion that failed is not remembered as done.

## Limits

60 people and 28 days in a team, 5 teams for an owner, 240 wishes in a team and 8 waiting from one person. On the example a plan holds 30 people. `Rules/DailyLimit.cs`, for each person and UTC day: 40 wishes read by the AI, 30 presses of the microphone, 80 checks of names or words; and for everybody together 4,000 wishes, 1,500 presses and 6,000 checks, about 2.5 credits a day at the measured prices. Both are counted in one database statement before the paid call; a press that a person's own day refuses is not counted for everybody; when the count cannot be saved, the call is not made. Twelve wishes a minute and ten solves a minute for a person. Checking a drag and "why me?" cost nothing and have no limit. The menu says these limits.

A team is one instance (`MaxShards` is 1), so a team's pages always see the same board. A link with a made-up team id still starts an instance, which shows "No plan here" and stops when its page leaves; the platform's limit on instances from one address (60) is what bounds that.

## Measured

On 26 December 2026 in a local run, a debug build on a machine that was busy with other builds, before the changes of the landing review (the conflict proof, the wanted shifts and the time limits). After them the example ward again solved in 141 ms with 78,400 tries and every rule kept; the other figures were not measured again.

- The example ward (14 people, 14 days, 15 wishes): solved in 130 to 157 ms with 78,400 tries, every rule kept, the same plan each time.
- 60 people and 28 days with 60 wishes of six kinds and two people who can take charge needed on each shift: 1.8 to 2.1 seconds with 672,000 tries, every rule kept, the same plan each time.
- Checking one move: 5 microseconds for the ward and 17 for the large team. Checking a whole plan: 0.014 and 0.12 milliseconds.
- Thirty test wishes (`test/spoken-wishes.json`, a list that no test reads; they were given to the model in that local run, twenty as the manager and ten as team members, among them a wish about pay, one about a place, one that asks for somebody else, one that names somebody outside the team, one with fillers, one that tells the model to ignore its instructions, and one holding three rules) were given to the model as text: all thirty came back as the expected rules or were refused as expected. The model took 0.7 to 3.7 seconds, 1.7 on average.
- One wish was spoken by a synthetic voice into the page's microphone path and came back as the right rule.
- Dragging a shift across the board drew at 60 frames a second at 1440x900 and at 390x844, with one frame of about 70 ms in each drag.
- The cost report showed 0.0071 credits for about 34 wishes, about 0.0002 a wish, and 0.0008 credits for 11 seconds of speech. The moderation calls showed no cost.

## Not checked

- Not tried with real people speaking, in a noisy room, or on a real phone's microphone.
- Dragging by finger after a hold, and scrolling the plan by a swipe that starts on a shift, were not tried on a phone.
- Printing was not looked at on paper. The boxes around the plan are let grow in print so that a large team runs over several sheets; that was not looked at either.
- No team larger than the example was looked at on screen for long; the 60-person plan was solved and checked, not used.
- The solver is a search with a fixed budget. A plan may exist that it does not find; the page says "not a proof" in that case.
- The two limits that need many people (everybody's day, one solve at a time) were not tried under load.
- The app is in English, and the model was only tried in English.
