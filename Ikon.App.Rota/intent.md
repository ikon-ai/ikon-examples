# Intent

## What the app is for

Whoever plans shifts for a team, and the team. People say who can work when, in their own words, typed or spoken, from the manager's screen or from their own phone. An AI turns each wish into one of nine kinds of rule and nothing more. The app's own solver then builds a plan that keeps every working-time rule and every must, shares nights and weekends fairly, and can say for every cell why that person is there and what the next-best choice would have cost. When the rules cannot hold together it says which ones, and which single changes it solved and found to work.

## Principles

- An AI translates and never plans. The sentence a person confirms, the plan, every check, every "why me?" and every fairness figure is the app's own tested code.
- "Every rule holds" is a check of the finished plan, not a promise of the solver. When a shift stays short the page says whether counting proves that no plan exists, or only that none was found.
- The working-time rules are one plain file (`Rules/Labour.cs`) and the prices of wishes another (`Rules/Weights.cs`). They are the app's own examples, not any country's law, and the page says so.
- The same team, wishes, seed and plan to start from give the same plan.
- A person sees everybody's shifts and only their own wishes. The words of a wish are for the one who said them and the manager, and a rule the manager set about somebody is the manager's.
- A name, and a team member's words, are checked before anybody else sees them. What could not be checked is not shown.
- The manager decides. A drag is done whatever it breaks, and the page shows what broke.
- The example ward always works, without a database or any AI.
- The pages have little text and one green.

## Decisions

- 2026-12-26, builder: the example is a hospital ward of fourteen for two weeks, with one conflict already settled. It is per page and never saved; "Save as my team" makes a team with a link.
- 2026-12-26, builder: one link for the whole team, and each person picks their own name. Nobody types a name except the manager. Picking somebody else's name shows nothing private: words belong to the user who wrote them. The manager can let go of any claim.
- 2026-12-26, builder: the rule kinds are nine and fixed. What fits none is refused with a list of what the app knows; it is never bent into a kind that means something else.
- 2026-12-26, builder: a wish's sentence is written by code from the rule, so no AI-written text is ever shown to anybody.
- 2026-12-26, builder: working together is only ever a preference.
- 2026-12-26, builder: a day off also frees the night before, which would end that morning.
- 2026-12-26, builder: the days of a plan are chosen before it is saved and stay with the team. Wishes and trades name them.
- 2026-12-26, builder: a trade needs the other person's yes and the manager's, and is checked against the rules at each of the three steps. It names the two shifts with their dates and kinds, and is void when either changed: the manager approves only what both agreed to.
- 2026-12-26, builder: solving again starts from the plan there is and pays for each cell it changes, so one new wish moves few people. A changed team is solved from the plan there is, each person keeping their row; a corrected name changes nothing else.
- 2026-12-26, builder: deleting a team's owner's data deletes the team with everybody's wishes in it. A team member's deletion takes their wishes, trades and name claim out and leaves the plan, which is the team's.
- 2026-12-26, landing review: "Every rule holds" is said only when a check of the whole plan finds nothing, after every change. A move that breaks nothing new on a plan with broken rules says "Breaks nothing new".
- 2026-12-26, landing review: the solver never ends in an error for a person. Wishes that cannot hold are a conflict with the wishes named; a fix is offered only after it was solved; when no single change is enough the page says so and how many must change.
- 2026-12-26, landing review: a page is sent only what its person may see. A team member is not sent others' contract hours or fair shares, or whose wish a rule is. "A rule your manager set" is said only of the manager's rules.
- 2026-12-26, landing review: a wish is bound on the server to the name its person holds when confirming. The manager can free a name that somebody picked.
- 2026-12-26, landing review: a person finds their teams again without the link, on the first screen. A team of somebody's own starts with none of the example's notes, words or wish ids.
- 2026-12-26, landing review: while the AI reads a wish, the page's other presses work. A recording that runs its full length is heard, cut at the longest.
- 2026-12-26, landing review: beside each person's daily limits there is one for everybody together, and solving is bounded: one plan at a time in an instance, ten solves a minute for a person, 30 people on the example.
