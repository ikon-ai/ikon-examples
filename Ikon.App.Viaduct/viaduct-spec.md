# Viaduct

> How the Viaduct app works today. Read it before changing the rules, the solver, the engineer or the picture.

Viaduct plans a raised metro line through the real Helsinki. A person drags the line's bends. The curves, piers, heights,
stations and price are worked out again as they drag, and whatever stops the line from being built is shown in red. An AI
engineer can take over and move the line until it can be built. A train runs on the line, and a person can ride it.

Each person has one line, and nobody else sees it. The app needs a sign-in and has no shared links, lists or names.

## The place

`scripts/build_site.py` makes the data from open sources: `public/site` holds the ground, buildings, streets, water and
protected areas, which the browser loads itself, and `private/ground.bin` the depth to bedrock, which only the server needs.
`World/Site.cs` answers questions about a point. The sources and their licences are in `site.json`, and the app shows them.
The buildings and streets are from OpenStreetMap, so `site.json` is shared under its licence, the ODbL. Depth to bedrock is
modelled, and homes are estimated from floor area.

## The line

`Plan` is all a person decides: the bends, and the what-ifs, such as less money or a higher sea. `Viaduct` works out the rest from the plan alone, so the same
plan always gives the same line. It picks the cheapest row of spans that keeps piers off streets, buildings and protected
ground, the stations that reach the most homes, and rail heights within the steepest slope. `Problems` lists what stops it
from being built. `Rules` holds every number, and both the checks and the engineer's briefing read them there. Prices are
round figures that make the choices matter. They are not an estimate.

## The engineer

`ViaductApp.Engineer.cs` runs a language model that chooses where the line bends. `Briefing` gives it the rules and a map
drawn in letters. The model tries a line, reads the problems that are left and tries again. The model aims at a gap, and `Settling`
finds the exact metres by moving the bends a little and keeping what works. If any problem is left when the model
stops, a last, longer search tries to solve it. The model never decides whether a line can be built: `Viaduct` does.

Every window that the person has open shows each try. Nothing is saved until the engineer is done, so Stop goes back to the line as
it was. The finished line is one change, and Undo takes it back.

## The picture

`frontend-node/src/lib/viaduct` draws the place with three.js, and `ViaductNodes.cs` sends it the line. While a bend is
dragged, the browser sends its place several times a second, and the server skips the places that arrive while it is working. The
plan is saved when the bend is let go. The bends are also ordinary buttons that appear when they get the keyboard's focus,
for people who don't use a pointer and for agents.

## What is kept

`ViaductApp.Store.cs` has the three tables, and `Keeping/Keeper.cs` the rules for them:

- `viaduct_kept`: a person's line, which is its bends and what-ifs, and when they last came.
- `viaduct_used`: how many times a person asked the engineer on a day.
- `viaduct_cleared`: when somebody deleted their data, as a hash of their user id, for a day.

The first two are declared as `[PersonalData]`, so deleting an account deletes them. **Delete my data** in the "Where the
city comes from" dialog deletes the person's line and what Undo remembers, stops their engineer and shows the line that
everybody starts with. Only today's count of requests stays, because a new count would give them a new day. Deleting an
account leaves the same mark as the button. The engineer works for minutes, and a line it began before a deletion is not
kept after it, in whichever instance the deletion ran.

The daily `CleanUpAsync` deletes the line of whoever didn't come for 90 days, counts of earlier days and marks older than a
day. Lines used to be a value that IKON keeps for each user. Such a line moves to the table when its person comes, and
the clean-up deletes the ones that nothing has written for 90 days. The clean-up reaches them when the platform keeps such
values as rows of `ikon_reactive_storage`, which it finds by the app's scope key. When the platform keeps them as files, each
is in its user's own part of the app's files and can be listed only with that user's id, which the app doesn't have for
somebody who never came back. Those files stay until the account is deleted.

## Where words go

What a person types to the engineer goes to OpenAI (`Gpt63Astra`) with their line and the map of the place. A request is
cut to 300 characters on the server (`Allowance.Cut`), whatever the page sends. OpenAI keeps
it for up to 30 days and doesn't train on it. The dialog says so, with what is kept and for how long. The app saves
nothing a person typed, and its logs hold the kind of a failure but not its text, which could repeat a request.

## Cost

Only the engineer costs money. A person gets 6 requests a day (UTC), counted in `viaduct_used` in one step before the
engineer starts, so neither a restart, another window nor two quick presses give more (`Allowance`). After that the page
says that the engineer is back tomorrow, and bending the line, the what-ifs, Undo and the ride go on working. One request
was measured at 0.4 credits, most of it for the briefing with its map, and one that uses all 20 steps is about 1 credit
by estimate. So a whole day costs about 2.5 credits and at the very worst about 6.
