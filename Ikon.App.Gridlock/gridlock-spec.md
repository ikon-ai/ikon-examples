# Gridlock

> How the Gridlock app works today. Read it before changing the simulation, the AI or the city canvas.

Gridlock is a small city whose traffic lights run on fixed timers or by an AI. The screen compares the two:
the average speed of the cars under each, on the same city with the same traffic. Everyone who opens the
app shares one city and its controls.

## The city

`City` is the whole simulation: cars, lights and the measured speeds. The server steps it 50 times a
second. Other threads change it only through `City.Post`, which queues the change for the next step. A car
stops at a red light, and enters a junction only when the block after it has room, so none is left standing
in a junction.
A light turns amber, then red in every direction until the junction is empty, and only then green for the
other street. A new green stays for at least `City.MinGreenSeconds`, unless a person taps the light.

A new city is run ahead before it is shown, so it opens with traffic and with the timers' speed measured.
Changing the city's size or the traffic starts the comparison again.

Running a city ahead takes the loop that moves the cars, for everybody. So `Rebuilds` lets that loop build a
city at most every four seconds, and only the size that was asked for last.

## The AI

`RunAiAsync` sends the state of the city and one question per junction to a decision model, at most three
times a second. The model answers every question in one call, and the city applies the answers as phase
changes. It gets only what the app wrote about the city, and nothing from or about a person. It stops after
five failed calls in a row. A call that takes longer than three seconds counts as failed. The timers run the
lights whenever no fresh answer has arrived.

## What the AI may cost

AI calls cost money, so the AI runs only after someone switches it on, while a browser is open and the city
isn't paused. `AiAllowance` in `Limits.cs` counts the seconds it runs:

| What | Most | After that |
|---|---|---|
| One switching-on | 3 minutes | The timers take over, and anybody can switch it on again |
| The person who switched it on | 15 minutes a day | The timers take over, also when that person switches it on again |
| Everybody together | 2 hours a day | The timers run until the next day (UTC) |

`AiRun` holds one switching-on and the person it counts against. The loop asks the database before the first
call of a run, then every 15 seconds, and once more when the run ends. Each time one statement adds the seconds
to the person's row and the city's row and returns both sums. When the count can't be made, the AI stops. A
run can go one such step over a limit. When a run ends, the time of its last call is added first, and a run that
called the model counts a begun second as a whole one and at least one second. So switching the AI on and off
quickly uses the day up and doesn't get around it.

Guests can switch the AI on, and each browser without a sign-in is a person of its own. So the limit for a
person stops an ordinary visitor, but a script that opens many guests is stopped only by the limit for everybody.

## What is kept

`gridlock_used` in the app's database is all that Gridlock keeps: a user id, a day and the seconds of AI that
person switched on, and one row a day for the whole city. It is declared as `[PersonalData]`, and the daily
`CleanUpAsync` deletes the rows of days before yesterday. There is no "Delete my data", because deleting the
count would lift the limit and nothing else is kept. "About Gridlock" on the page says this, and that the
state of the city goes to the decision model. People can type nothing, and the app logs nothing about them
but the user id beside a count that failed.

Clients don't learn who else is in the city (`Presence = false`), and the page loads nothing from other sites
(`ContentPolicy`, `enforce`).

## The canvas

`schema/CitySnapshot.tp` carries the whole city to every browser about 25 times a second, without delivery
guarantees. Each snapshot is complete, so a lost one does not matter. The canvas in
`frontend-node/src/gridlock` draws a moment behind the newest snapshot and moves the cars smoothly between
two of them. While the timers run, tapping a junction changes its light.

## Rules for changes

- The street, car and lane sizes are in `City` and in `gridlock-stream.ts`, and must be the same in both.
- The two speeds are compared only on the same city and traffic. A change to either clears both.
- `CityTest` checks that cars from crossing streets are never in a junction together.
