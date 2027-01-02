# Round Table

> How the Round Table app works today. Read it before changing who speaks when, what counts as a change of mind, what a model may write, what the table refuses, or what is kept.

Somebody puts a hard decision from their working life to five AI advisers who really disagree: the sceptic, the builder, the accountant, the customer's advocate and the long view. The five argue it aloud in short turns, answer each other by name, and change their minds when a point lands. The person can cut in at any moment by voice or by typing. At the end the table gives a decision memo.

## Pages

Every person has an instance of their own (`SessionIdentity` is the user id), so nobody else is ever at their table, and all of one person's pages show the same table. A visitor who has not signed in is a user of their own as well.

- The page opens on the table with nothing on it. The advisers sit and look about, and the sheet of paper in the middle turns over the six ready decisions (`Samples`). A decision is put by typing it, by holding the button and saying it, or by choosing a ready one.
- While the table argues, the page shows the table from above, the proposal, the tally as a rail of five counters from against to for, who has the floor and what they say, and the record below it, newest first.
- "Wrap up" ends the arguing once everybody has opened, and the table writes its memo. Until then, and once the table is wrapping up or writing, the button says why it can't be pressed (`Debate.WhyNotWrapUp`). "Stop" clears the table and keeps nothing of that decision.
- When the last page has been closed for 25 seconds, a table that is still arguing stops, and nothing of that decision is kept. A page that reloads within that time finds the table as it was, and the time counts from the last page that left.
- `?memo=` shows one memo: the owner's own, or one that its owner gave a link. Only the owner is "you" in it: another reader sees "the person who asked" (`MemoRules.ForReader`, `MemoRules.Source`). Anybody else's is "private or gone". When the database can't be read, the page says that the memo can't be read right now.
- "Memos" lists the person's saved memos, newest first.

The text field keeps what the table refuses, so nobody types it twice.

Every person's table is an instance, and so is every reader of a shared memo. The app sets no limit on how many run at once (`MaxInstances = 0` and `MaxInstancesPerUser = 0` in `ikon-config.development.toml`, as the other apps with one instance for each person do), so a memo link that many people open is not refused. `MaxShards` stays 1: all pages of one person belong at one table.

The table and what it keeps are in memory. A restart of the instance ends a debate that is going on, and only saved memos survive.

## The rules of the table

`Rules/Debate.cs` holds a debate. It knows nothing of screens, voices or AI, and every change to it goes through one lock in `RoundTableApp`.

- **Where they start.** Every adviser has a stance from -2 (against) to 2 (for). A ready decision brings its five stances. For a typed one a model proposes them, and `Tally.Split` makes sure that at least one adviser is for and one against: when all would be on one side, the temperament that leans the other way takes it.
- **The opening.** Everybody says where they stand once (`Tally.OpeningOrder`): the strongest voice of one side, then the strongest of the other, by turns, and the undecided last. Each opener after the first answers the one before by name.
- **Who speaks next** (`Debate.Next`). An adviser whom the person has named answers at once, also when it is the one who was cut short and also while the table still opens. Otherwise, after the opening: an adviser who was asked a question answers it, unless the person has spoken since or the same two have had the last three turns; else whoever has spoken least, then somebody on the other side from the last speaker, then whoever has waited longest. The tests play hundreds of debates and check that no adviser's number of turns is more than two from another's.
- **Whom they answer** (`Debate.Answering`). The last adviser who spoke, by name, or the person.
- **A change of mind** (`Tally.Step`, `Debate.Stand`). It counts one step at a time, and only when the adviser names somebody else who has spoken since their own last turn: another adviser, or the person. While the table opens, only the person's own words move anybody. An adviser who says one of the table's own lines does not change their mind in that turn. Every move is on the record with who caused it.
- **The person.** They may cut in eight times in a debate (`Debate.MostWords`), 300 characters each. Whoever is speaking stops, and that turn is marked as cut short. The person can name an adviser by name or by role (`Table.Find`): only a whole word that is the name, a way a microphone hears the name, or the role counts, and never an ordinary word such as "able".
- **The end** (`Debate.ShouldEnd`). Never while the table opens or while the person is unanswered. Otherwise after 8 turns of arguing, plus 2 for every time the person cut in, 16 at most; or when six minutes have passed; or, after at least 5 turns of arguing, when 4 turns in a row have moved nobody.

## What an AI writes

C# decides whose turn it is and whom it answers. A model (`Rules/Script.cs`) then fills in a form for that one turn: what the adviser says, the stance they claim, who moved them, and whom they ask. `Lines.WhyNotSay` holds the words to the rules:

- at most 42 words, one spoken line, in character;
- no figure that the person did not give, in the decision or when cutting in (`Numbers`): "12,000", "12000", "12.000" and "twelve thousand" are the same figure. A number in English words is a figure when it carries a magnitude (a hundred, a thousand, half a million) or when a percentage or a unit of money or time follows it ("thirty percent", "five years", "ten euros"). A plain small count of things ("two reasons", "three options") is ordinary speech and passes, and so do "half", "a third" and "double"; "one" is a figure only before such a unit ("one year"), and never in "one day". Number words of other languages are not read;
- the name of the adviser it has to answer, and of the one it asks;
- not the speaker's own name.

A turn whose words would claim a change of mind that the rules refuse is not said either (`Debate.Stand`), so what an adviser says and what the tally shows never disagree. A turn that fails is written once more with the reason. Then a moderation model has to pass it. A turn that fails twice, comes after 11 seconds, or can't be checked is replaced by one of the table's own lines for that adviser (`Rules/Ready.cs`), which are about no decision. After three such turns in a row the table stops and writes its memo from the record.

The next turn is written while the current one is said, so the table does not fall silent between turns. When the person cuts in, whoever speaks stops at once, and the adviser who will answer them (`Debate.WouldAnswer`) says a short line of the table's own while what they added is read and checked and the answer is written. Once the words are taken, what was being written before is dropped, because it answers a table that has moved on.

What the person wrote reaches the models only as quoted material between « and », and those marks are taken out of what they wrote.

## What the table refuses

The table gives no legal, medical or investment advice. A decision that is about one of those is answered by saying so, on the page and aloud, in a line that names nothing the person said.

- `Rules/Topics.cs` has word lists that refuse what is plainly one of the three, whatever any model thinks. They are English and only the first pass.
- A model then reads every typed decision and says what kind it is: business, personal, legal, medical, investment, harmful or unclear. Only the first two are argued. It also writes the proposal, which `Topics.WhyNot` holds to the rules: 2 to 16 words, no figure that the person did not give, and nothing that the word lists refuse.
- A moderation model reads the decision and the proposal. A decision it refuses is not argued. When it can't be reached or gives no scores, nothing is argued, and the page says to try again in a moment.
- What the person adds when cutting in is read as a decision is, before any adviser gets it (`RoundTableApp.WeighAsync`): the word lists, then a model that says what kind it is in whatever language (`Script.Added`, `Topics.WhyNotAdd`), and the moderation model. A legal, medical or investment matter, anything harmful, and anything that could not be read or checked is not put to the advisers and does not go on the record. The page says why, a legal, medical or investment matter is answered aloud as well, and what was typed goes back into its field.
- Words that were begun for a debate, by holding the button, are not taken as a new decision when that debate is over by the time the button is let go (`Moment.IsStill`): the memo stays, and the page says that the table had finished.
- Every adviser is told to say that such a matter needs a qualified professional if the argument turns to one.

## The memo

`Rules/Memo.cs`. The count ("The table leans for, 3 to 2"), where each adviser started and ended, who is on which side, and who moved after whom come from the record. A model writes the sentences: up to three points on which they agree, the strongest reason of each side, what would change each adviser's mind, and the one thing to find out first. Each sentence is held to a length and to the rule about figures, a side's reason may name nobody from another side, a sentence about an adviser may not call them "he" or "she" (`MemoRules.Genders`; the prompts ask for the name or "they"), and a moderation model has to pass all of them together. A sentence that fails is left out or replaced by the table's own, and the memo then says that not all of the advisers' own sentences could be used (`Memo.IsWritten`). A table that ended with nobody for it, or nobody against it, has no split, whatever was written.

A memo is private. "Share by link" has the moderation model read the whole memo again, and gives it a link only when that check passes. "Stop sharing" takes the link away. A page that already shows somebody else's memo goes on showing it until it is reloaded.

## Whose AI gets what

| Service | Gets | Keeps |
|---|---|---|
| Anthropic Claude Haiku | the decision, what the person adds, and what the advisers have said | up to 30 days, and what looks like abuse up to 2 years; trains on nothing |
| OpenAI moderation | the decision, the proposal, what the person adds, every turn that a model wrote, and the memo | nothing |
| Deepgram Nova-3 | the voice of somebody who holds the button to talk | neither sound nor words, and trains on nothing |
| Azure Speech, in the EU | every line that an adviser says | nothing, and trains on nothing |

"About" on every page says the same in plain words. The log has no word that anybody said or that a model wrote. It names a person by user id, a memo by the beginning of a hash of its id, and a failure by the name of its type.

## What is kept

Everything about a person is in database tables. The app keeps no per-person state in files.

- `roundtable_memo`: a memo with the decision as its owner put it, for that person, 40 at most. Nobody else reads it unless it has a link.
- `roundtable_used`: how much a person has used today and yesterday of what costs money.
- `roundtable_forgotten`: that somebody deleted their data and when, under a hash of their user id. The mark goes the first night after it is a day old.
- Files: the table's own lines as sound (`voices/`). They hold nothing that a person said.

"Delete my data" is under "About" on every page, for people who have not signed in too, and the deletion of an account runs the same code (`EraseUserDataAsync`). It deletes the person's memos with their links and clears their table. A debate that began before the deletion writes nothing afterwards: `Rules/Keeping.cs` refuses it in the person's own instance, and the statement that saves a memo checks the mark in `roundtable_forgotten`, so no other instance writes it either. Every night the app deletes the memos that nobody has opened for 90 days, the counts from before yesterday and the old marks (`CleanUpAsync`).

A memo that can't be saved is tried three times, and an attempt that finds the memo already saved by an earlier one counts as saved. After that the page says that it is only on this page.

## What a day may cost

For each person and UTC day (`Rules/DailyLimit.cs`): 20 decisions, 600 things that a model writes or reads (each turn, the reading of a decision and the memo, each with its checks), 500 lines that a model wrote made into sound, 120 presses of the button to talk, and 20 links. Each is counted in the database in one statement, whose result decides whether the person gets it. When a count can't be saved, the paid service is not used, and the person is told that it is not ready, not that the day is used up. "Delete my data" keeps this count, or deleting would lift the limit. Reading what the person adds is one of the 600. When the day's 600 are used up, the page says that, also for a new decision and for a debate that stops because no turn can be written.

A press of the button is counted when it begins. The app collects its sound itself (`RoundTableApp.Listen.cs`, `Rules/Press.cs`), cuts it off at 20 seconds, and sends it to the recognizer only after the button is let go and the count has allowed it. A press shorter than 0.3 seconds is counted and not sent. After a press that was cut off at 20 seconds, the page says that the end was not heard. While a button is held or what was said is being written down, the floor is the person's (`Floor` in `Rules/Press.cs`): the table waits, for 28 seconds at most, and no adviser starts a line, not even one that was already written. That line is said afterwards when the person added nothing.

The table's own lines are kept as sound files, so each is paid for once. A line that a model wrote is made into sound while it is checked, said once, and kept nowhere. One decision argued to its memo cost about 0.04 credits in a local run, most of it for the voices.

## The picture

`frontend-node/src/lib/roundtable` draws the table on one canvas from the properties that the server sends, with no picture files, and decides nothing. Heads turn to whoever speaks, the speaker leans in and moves with the voice (`VisemeAnalyzer`), the lamp's light goes to them, and a dotted line crosses the table to whoever they answer. An adviser's stance is stones on a brass tray: light for, dark against, none while undecided. A stone slides in from the middle when a mind changes. When the person holds the button, every head turns to their notebook at the bottom of the table. On a small page the sheet in the middle shows lines in place of words, which would be too small to read, and the proposal is in the panel below. A machine that can't keep up gets fewer pixels.

The panel beside or below the table is ordinary C# UI. The bar with the text field and the button stays through every stage, so a button that is held is never taken away.

The colours are in `branding/brand.md`, in the theme in `RoundTableApp.cs`, in `TableNodes.Cloth` and in `palette.ts`, and they must match.

## Measuring

Every decision that is argued to its memo writes one line to the log: how long it took, how many turns, how many of them were the table's own lines, how often the person cut in, how many changes of mind, the seconds from the decision to the first turn, and how long the table was quiet between turns on average and at most. The time between turns includes the short line that an adviser says while an answer to the person is written.

In local runs on 26 December 2026, the first adviser's turn began 4.2 to 5.0 seconds after the decision, with the table's welcome said before it; the table was quiet for 0.6 to 0.8 seconds between turns on average; a debate with one cut-in took about two minutes and 10 to 13 turns; and the page drew 60 frames a second at 1440 by 900.
