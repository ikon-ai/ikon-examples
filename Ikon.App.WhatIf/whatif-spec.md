# What If

> How the What If app works today. Read it before changing the simulation, what the AI may do, where numbers come from, or what is stored.

Describe a business in a sentence or two and it becomes a small place you can watch and run. Ask "what if", and a second version runs beside the first, with the same weather and the same people.

## The simulation

`app/Ikon.App.WhatIf/Model` holds everything that knows no screen, clock or AI. A `Business` is a set of numbers, each a `Dial` with an `Assumption`, plus dates, opening hours and a look. `Simulator` runs a season of it, customer by customer, and has four kinds: a counter with a line, classes at set times, stays by the night, and orders that wait for their turn. These four are all it can do. What they can't model, the app says in one sentence.

A business whose money doesn't come from customers who visit or order gets no place and no number. The AI says what brings its money, how customers reach it and how big it is; `Drafting.WhyUnfit` decides. Trading, licences, subscriptions, adverts, a few big contracts, more than 40 people at work, and more than 3,000 customers a day don't fit. For classes and places to stay the limit is 400 customers a day. The page then says why in one sentence and offers the nearest business it can run. Nothing in the room changes before somebody presses "Run that", and undo takes it back. A business that fits but has a part no block shows, such as live music, runs with a note.

- All money is whole cents, and every season's ledger adds up to the cent.
- Every random draw is a hash of the seed, the day, the hour and the person (`Chance`). So a change never moves anybody else's luck: two versions meet the same people in the same weather, and the difference between them is the change.
- `Crowd` gives each person a level, and they come when the hour is busier than that. Fewer visitors takes some away and leaves the rest as they were.
- Orders come at any hour of the day, and customers of a counter in its opening hours. A group arrives in the 25 minutes before its class begins, and guests who stay arrive between 14:00 and 20:00.
- What is paid once (`StartCost`) is spread over the years it lasts (`Life`, five unless the person or the AI gives another number), and each season pays for one of those years. Rent and other bills are paid only in the months of the season. For a place to stay, the opening hours are the hours when somebody is at work: a guess of more than twelve a day becomes nine to five (`Drafting.Make`), because nobody is paid while the guests sleep.
- Guesses lean low, because a flattering number harms somebody who plans. `Caution` holds how many customers each trade has at most for each person at work, and how much of a group or of the beds is taken. A higher guess is lowered to that; what a person said is not. A result that is mostly guessed says so, with the two guesses that matter most.
- A part-timer works every other day (`Simulator.StaffOn`) and is paid for those days.
- `Telling.Plain` names the biggest cost whenever money is lost, from the ledger.
- The picture draws the `Visit`s of the day shown. Nobody in it is decoration, except the people at work, who are as many as the staff that day.

A `Twist` holds for some days of the season: weather, a closed door, more or fewer people. The AI says which days in parts (`AskedDays`: months, the first or last so many, days of the week, every other), and `Asking` turns them into dates.

`Outlook` runs up to 300 seasons in the background. Each has other weather, other people, and another value for every guess. Half of the draws of a guess lie below the value on its card and half above, so the headline and the range agree about the middle. The season shown is the middle one of 31. The two assumptions that matter most are found by moving one at a time from its lowest to its highest likely value.

## The AI

Four prompts, all in `Script`. The Listener decides whether words are a new business or a change, a question or something harmful. The Architect drafts a business. The Librarian finds numbers on public pages. The Teller explains. None of them computes, and C# checks each:

- **You said it**: a number counts as said only when the quote the model gives is in the person's own words (`Quotes`). Otherwise it is a guess.
- **Public source**: a number counts as found only when the quote with it stands on the page (`Source`). The card links to the page. The titles of the pages pass moderation too.
- **Searches** go through IKON to SerpApi, which asks Google. It keeps each query for 31 days as a log and trains nothing on it. So `Searches` writes the queries itself, from fixed words, a trade from the list in `Trade`, a country name that .NET knows and the year. No text of the person or of an AI gets into one. Without a known country there is no search.
- **Weather**: it comes from NASA POWER's daily records for the place, 2016 to 2025; only coordinates are sent.
- **Explanations**: the Teller writes slots such as `{gain}`, never digits. `Telling.Fill` puts in the numbers C# computed and refuses the text when it has more than two numbers, more than one sentence, or a number that is neither a slot nor in the person's own words. After a change the app's own plain sentence shows at once and stays if the AI fails. When a plain question gets no answer, the page says so and the words stay in the field.

- **The business's own words**: for a group the AI picks the noun, such as cruise or class, and one for what the first money bought, such as "the boat". `Nouns` lets only plain words through, and "session" stands in. Every label takes the noun through `Words.Name` and `Words.ShortName`.

Text people wrote or an AI made passes moderation before anybody sees it. What couldn't be checked is not shown.

## Rooms, undo and copies

A room is an instance chosen by `?room=`, a name of 16 letters and digits that the page makes. Any other name is replaced, and the server keeps nothing for it (`Cabinet.IsRoom`); everybody in it sees the same place and each other's hands, and can change everything. Keeping a what-if turns the numbers it set into "You set it". A guess that the what-if raised or lowered, such as a quarter fewer customers, stays a guess with its range. An amount the AI had to choose, such as how many customers a rival takes, is marked as a guess in the what-if. A kept change that holds for some days keeps that mark, on the cards and in the PDF. Each change is one step in `History`, so undo and redo cover all of it. The slider and chips under the picture set a what-if; the cards correct the business itself. `?copy=` opens a playable copy that no longer follows the original.

The day being watched is sent once as a message (`schema/`), and pages play it by the room's clock. Hands go as unreliable messages. A slider keeps its scale and its place among the cards while somebody holds it (`Held`). No message is sent for each frame that a page draws.

## What is kept

Rooms, sent copies and a list of each person's rooms are JSON files in the app's private storage (`Cabinet`). What nobody has opened or changed for 90 days is deleted, and leaves the list. A failed write is tried again every ten seconds, and a room that could not be read is never written over. "Delete my data", and deleting the account, removes every room and copy the person made or changed first, and every copy that others made of their rooms. A PDF is deleted two hours after it was made. The log names rooms, never words. A question's words are never kept and never shown to others.

## Cost and limits

Making a business costs about 0.07 credits, most of it for the web searches, and ten what-ifs about 0.01. A page as PDF costs 0.03 and counts as a question. One person can make 10 businesses and ask 80 questions a day (`Allowance`, kept per user id and shared by all their rooms). A business that is refused counts as well. A use is checked and counted in one step; two rooms of one person at the very same moment can get one more. Sliders, chips, undo and cards use no AI.

## The picture

`frontend-node/src/lib/place` draws it. `plate.ts` is one cake stand with its place and its daylight, `stage.ts` the camera and the two halves, `crowd.ts` where each person is at a given minute, `premises/` the buildings. All models are shapes made in code, and all sounds are made in `sound.ts`. Colours are in `look.ts`. A group has a room with tables, a hall with benches, a boat at a jetty or a guide outdoors. Props that say what is sold, such as mats, cakes or a barber's pole, show only for the trade or goods they fit (`Look.Fit` and `isEdible`). On a day that stays at 1 °C or less (`Climate.Freezing`) snow falls in place of rain and covers the ground, and the words say snow.

## What is checked

Tests compare the lines with known results of queueing theory (M/M/1, M/M/c, M/G/1 and Erlang B). They check that money adds up, nobody goes missing, the same seed gives the same season, as many come as the card says, guesses are as often too low as too high, no business made from a real description loses more than it took in, words about days become the right dates, and no invented number passes in an explanation, a draft or a source.

## To make it your own

- Other ready businesses: `Model/Examples.cs`.
- Another kind of building or counter: `frontend-node/src/lib/place/premises/`, and its name in `Model/Look.cs`.
- Another number to turn: a `Dial` in `Model/Dial.cs`, and its use in `Simulator`.
- Other colours: `look.ts` and the theme in `WhatIfApp.cs`.
- Other suggestions under the picture: `Model/Ideas.cs`.
