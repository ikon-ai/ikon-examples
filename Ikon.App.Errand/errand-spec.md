# Errand

> How the Errand app works today. Read it before changing what counts as a fact, how the hares share the work, what is stored, or what the app refuses.

Somebody says what they need in one sentence. Up to four hares run through a paper town where each house is a web page that a hare really went to. They come back with up to three choices, and every fact about them can be pressed to see the sentence on the page that says so. The hares only find things out. The person buys, books and writes.

## Decisions

- **The town shows the real work.** Each search, visit, note and thrown note is a `Step`, and the town plays the steps. Nothing is acted out: a hare stands at a house while that page is being read, and a finished errand replays from the same steps.
- **The quote decides, not the model.** A model reads a page and copies out sentences. `Quote.Find` looks for each in the text that was fetched. Words that aren't there are dropped. A figure in the answer that the quote doesn't have makes the fact a guess.
- **Two models look.** One reads the page and another one is asked whether the quote really says it about this choice. When it can't tell, the fact is shown as a guess with a dashed line. Guesses count for nothing in the table.
- **C# fills the table.** `Judge` works out met, not met and couldn't tell from the facts: a price per night times two nights, the most of "1 to 8 guests", the drive from one town to another. "From 95 €" stays open, and so does another currency. Two pages that disagree leave it open.
- **The last words are checked too.** The summary is about the best choice only, because models count and compare badly. Summary, reasons and message may only have figures that the facts have, and a model checks each sentence of the first two against the facts. A summary that fails is written once more. What fails then is left out, so sometimes there is none.
- **A change judges again and starts nothing over.** "A sauna is a must" becomes a condition, pages already read are read again for it, and the hares go on from where they are.

## Where things live

`app/Ikon.App.Errand/Errands` has the rules. They know nothing about screens, models or the network, which they reach through `IMind`, `IWeb` and `IKeep`.

| File | What it does |
|---|---|
| `Dispatcher.cs` | Runs an errand: who does what next, pausing, changes, the end |
| `Planner.cs` | The next jobs, and when enough is known |
| `Intake.cs`, `Quote.cs` | From what a model read to facts that are really on the page |
| `Judge.cs` | The table and the best three |
| `PageText.cs` | The text of a page, what it hides, and orders to assistants |
| `Questions.cs` | What the models get to read, with strangers' words between marks |
| `Address.cs` | Which addresses may be opened, and how a site's name is shown |
| `Links.cs` | Which pages people are sent to, and which houses have a name |
| `Shelf.cs` | The files of an errand, whose it is, and deleting it |
| `Seat.cs` | One errand at a time into a room |
| `News.cs` | What changed since last time |

`Models.cs` asks the models and `Script.cs` has everything they are told. `Web.cs` searches and opens pages. `ErrandApp*.cs` is the page and the storage. The town is in `frontend-node/src/lib/town`: `town.ts` plays the steps, `houses.ts` and `hare.ts` have the 3D models, `look.ts` the colours. All shapes and sounds are made in code.

Each errand is an instance of its own, chosen by `?room=`. Everybody with the link sees it and can call out changes. `?replay=` opens a finished one that nobody can change. A room takes one errand at a time: when two people send into an empty room at the same moment, one errand stays and the other gets a new room, like an errand sent from a page without a room.

"Call the hares home", deleting and sending again end the run that is going on (`Dispatcher.Stop`): nothing more of it goes to a search, a page or a model, also while the errand is still being understood. A change that was on its way to an errand that is gone by then is not taken, and the person is told to say it again.

The page draws the sample at once, from a file inside the app. The errand of the room and a shared replay are looked for after that, for at most 6 seconds. If they can't be reached, the page says so and offers to try again, and nothing new can be sent that would write over them (`Arrival.cs`). A page that comes without a room shows the sample too. An errand sent from there is written into a new room first, and then the person is taken there.

## Pages are data

`PageText` leaves out what a page hides from people, hidden menus and hidden links in a menu too. A page that tells an assistant what to do, in its words, its title, the names of its links or what it hides, is thrown away with that reason. Text hidden by a separate style sheet is not noticed, but it is still only data, and the quote and the table don't take orders.

Everything that strangers wrote stands between marks when a model reads it, and the prompt says that it is only something to read: the page and its links, what a search found, the names and facts of choices, and the words around a quote at the second look (`Questions.cs`). The marks end in random letters that are new for every question, so a page can't end that part itself.

`SsrfGuard` checks each address when it connects, at every redirect, so private and local networks are never reached. Only http and https are opened or shown. The app has no way to buy, book, sign in or send.

A link inside a page is only what a stranger says about where something is. So "Open" under a choice leads only to a page from which a hare has read facts about that choice: its own page when that is one of them, else the page that says most about it (`Links.PageOf`). The button names the site it leads to. A page is shown by the address that its words came from, also when the hare was sent on from another address. A site's name is written in its coded form (`xn--…`) when it has letters of another alphabet that could pass for Latin ones.

A house has no name while its page is being read. The name of the site is checked together with the page's title and words. A page that was thrown away as not fit to show or for giving orders, and a page that couldn't be opened and whose name isn't fit, never gets a name or a link, in the town, in the replay or in its dialog. A page that couldn't be opened gets no link either.

## Refusing

A model refuses errands about private people and harmful ones, in one kind sentence. Before that, `Classifier` looks at the words. It also looks at whatever a model wrote, the words that the hares search with included, and at whatever is shown from a page, with the text around each quote and the name of its site, before friends or a replay can show it. What it can't check isn't shown. Names of private people are not written down.

## What is stored

The errands are in the app's private files (`Shelf.cs`). How much a person has used today is a few numbers that IKON stores for that person.

- `errands/<hash of the room>`: the errand and the texts of the pages it read
- `replays/<id>`: a shared replay, without who sent it
- `people/<hash of the person>/<hash of the room>`: a mark for each errand that is theirs, with the room, the sentence and when it was sent. The marks are the person's list of errands

An errand is saved a moment after each step, so it goes on after a restart. The errand, its replay and its mark are deleted 90 days after it was sent, and the text of a page 90 days after it was read (`Limits.DaysKept`). Its owner can delete it before that, or everything at once with "Delete my data" in the list of errands, also as a guest. Deleting an account removes all of the person's errands. Recordings are not kept.

Only what a person sent is deleted for them. A room is deleted through a mark only when the errand in it has the same owner, and when somebody else sends an errand into a room after a refused one, the mark of whoever had the room before is removed. A deletion first writes into the mark that the errand is leaving, then deletes the files, and deletes the mark last. So a room that is open elsewhere lets go of its errand instead of writing it again, and a deletion that failed half way is finished by the next try.

Words go to Anthropic, Google, OpenAI and Groq, on routes that don't train on them. Pages that need a browser are opened through a page reader, which gets only the address.

## Time and cost

An errand stops looking after 100 seconds, 18 pages or 9 searches. `Limits` has these numbers and the daily limits: 6 errands and 40 changes for each person, and 120 things said or typed, because each is checked and a spoken one is written down first. Somebody who has used up the day gets no bar to talk or type into until the next day. A typical errand costs about 0.2 credits, and most of that is searching.

## Checks

`test/Ikon.App.Errand.Test` runs the rules with a small made-up web and a made-up mind. `app/Ikon.App.Errand/sample.json` is the errand that new visitors see. `scripts/keep-sample.py <room>` replaces it with one of yours.

## To make it your own

- Other work: change what the hares are told in `Script.cs`, for example only to look for grants or spare parts.
- Other sources: write another `IWeb`, such as your company's documents.
- Other runners: change `hare.ts`, and the colours in `look.ts`.
- More or less running: change `Limits` in `Errand.cs`.
