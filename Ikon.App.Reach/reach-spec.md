# Reach

> How the Reach app works today. Read it before changing the journeys, the planner or the map.

A person puts a pin on a map of the Helsinki region and sees how far they get in 15, 30, 45 or 60 minutes by public transport and on foot, and how many people live there. The vehicles of the real timetable move on the map, and the area grows as they travel. The person can ask for a change to the city, such as closing the metro, and the map shows what they gain and lose.

Each person has their own trip and changes, and nobody else sees them. The app needs a sign-in and has no shared links, lists or names.

## The city

`scripts/build_city.py` makes the data from open sources: one weekday of HSL's timetable in `public/city`, which the browser and the server both read, and residents and jobs by 250 m square in `private/people.json`. The sources are in `network.json`, and the app shows them. The map itself comes from OpenFreeMap, which needs no key, so the app's content policy allows it.

## The journeys

`Timetable` is a day of the city with a person's changes made to it. `Timetable.From` finds how soon you reach every stop, with at most five rides and a minute for each change. After a ride you walk at most 1.2 km. The number of people counts each square once, by its centre.

## The changes

`Changes` turns names into a `Change`: lines closed, a stop passed, lines that run every so many minutes, or a new line. It refuses a change that can't be made, such as closing a line that doesn't exist. When a change sets how often a line runs, every trip follows the line's busiest route in each direction, at the speed of a trip near noon. A new line runs straight between its stops at the usual speed of its kind.

`ReachApp.Planner.cs` runs a language model that makes the changes with tools. It never works out a journey or a number itself. The map shows each change as the planner tries it, and the changes are kept when the planner is done. The person can take back each one. The planner can also move the pin to a stop, which is how somebody without a pointer moves it.

## The map

`frontend-node/src/lib/reach` draws the map. The server sends the seconds to every stop, and `Field` works out from them the seconds to every 70 m square, both in the real city and with the changes. While the pin or the time is dragged, the browser sends the new value several times a second, and the server skips the values that arrive while it is working.

## What is kept

`ReachApp.Store.cs` has the three tables, and `Keeping/Keeper.cs` the rules for them:

- `reach_kept`: a person's pin, times and changes, and when they last came.
- `reach_used`: how many questions a person asked the planner on a day.
- `reach_cleared`: when somebody deleted their data, as a hash of their user id, for a day.

The first two are declared as `[PersonalData]`, so deleting an account deletes them. **Delete my data** in the dialog behind the info button deletes the person's pin, times and changes, stops their planner and puts the map back to the railway station. Only today's count of questions stays, because a new count would give them a new day. Deleting an account leaves the same mark as the button. The planner works for up to two minutes, and what it began before a deletion is not kept after it, in whichever instance the deletion ran.

The daily `CleanUpAsync` deletes the pin, times and changes of whoever didn't come for 90 days, counts of earlier days and marks older than a day. Trips used to be a value that IKON keeps for each user. Such a trip moves to the table when its person comes, and the clean-up deletes the ones that nothing has written for 90 days. The clean-up reaches them when the platform keeps such values as rows of `ikon_reactive_storage`, which it finds by the app's scope key. When the platform keeps them as files, each is in its user's own part of the app's files and can be listed only with that user's id, which the app doesn't have for somebody who never came back. Those files stay until the account is deleted.

## Where words go

What a person types to the planner goes to OpenAI (`Gpt63Astra`) with the name of the stop nearest to their pin, their times and their changes, never the pin itself. A question is cut to 300 characters on the server (`Allowance.Cut`), whatever the page sends. OpenAI keeps it for up to 30 days and doesn't train on it. The browser loads the map from OpenFreeMap, which can see which area is looked at. The dialog behind the info button says both, with what is kept and for how long. The app saves nothing a person typed, and its logs hold the kind of a failure but not its text, which could repeat a question.

## Cost

Only the planner costs money. A person gets 20 questions a day (UTC), counted in `reach_used` in one step before the planner starts, so neither a restart, another window nor two quick presses give more (`Allowance`). After that the page says that the planner is back tomorrow, and the map, the pin, the times and taking back changes go on working. A simple question was measured at 0.02 credits and one that needs many steps is about 0.1 by estimate, so a whole day of ordinary questions costs about a credit. One that uses all 16 steps is about 0.25 by estimate, so the very worst day is about 5 credits.
