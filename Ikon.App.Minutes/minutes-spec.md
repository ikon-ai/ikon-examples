# Minutes

> How the Minutes app works today. Read it before changing what comes to the table, what is kept, or how a call and its page work together.

A video call for up to six people with an AI that does the paperwork while they talk. Letters, tables, decisions, tasks and open questions come to a table in the middle of the call, and people agree on them before they hang up.

## What was decided, and why

- **The AI proposes and C# decides.** The AI answers with moves, and `Table.Make` makes a move only when its quote is in what was said. A model alone now and then adds a price or a day that nobody mentioned, and that is the one mistake a page of decisions can't have.
- **What is missing is a question.** An unknown number, name or day stands in the text as `[Which day?]` in amber. Anybody answers it aloud or by hand.
- **A doubtful number says so.** The recognizer makes "$1.90" of "the big one ninety". A wrong amount is the worst mistake this app can make, so a number that can be read in two ways is marked, and a person says which it is.
- **Silence is the usual answer.** Small talk makes nothing, and the AI speaks only when somebody spoke to it.
- **One link.** The call, the page it leaves behind and the invitation are the same address, so nobody has to send anything afterwards.
- **Each speaker names their language.** The recognizer hears far better when it is told which language to expect, and each person has their own. Everything on the table is in the language that the call chose.
- **Nothing leaves by itself.** Copying, downloading and sharing the link are presses of a person.

## Where things live

Each call is an instance of its own, chosen by `?call=`. A page without a call gives itself one before it connects (`frontend-node/src/lib/minutes/address.ts`). The link shows the example while nobody has held the call, the door while others are in it, and the page of the call afterwards. Somebody who comes without their link gets a new call and the example, so the example has the menu too when the person has kept calls or a name: it lists their calls and has "Delete my data".

`Calls/` holds the call and everything that may happen to it. Each rule takes a `Call` and gives the next one, and none knows about pages or AI. Every change goes through `MinutesApp.Change`, because people and the AI change the call at the same moment. `Rules.Write` is the one place where a piece is written. It keeps the piece as it was before and after, and undo puts the earlier one back. A change ends the agreements to the old words. Saving an edit writes the whole piece as its editor has it, so while a piece is in somebody's editor nobody answers its gaps or settles a number in it (`Rules.WhyNotAnswer`, `Rules.WhyNotSettle`). The gaps of a piece are numbered through its title, text and table, and the page counts on from `Gaps.Before`.

From a sentence to a piece:

1. `MinutesApp.Listen.cs` follows each microphone on its own, so that people can talk over each other. The recognizer hears a microphone only while somebody talks into it, and for 6 seconds after. What two microphones hear at once, and the voice of the AI coming back, is dropped (`Echo.cs`). After a dropped connection the app opens the microphone and the camera again. A microphone opens when sound comes from somebody in the call, because a browser that stops and starts one goes on with the same stream (`Open`).
2. `MinutesApp.Scribe.cs` gives the new lines, the lines before and the whole table to a fast model, with the instructions in `private/scribe.md`. Each move is made as soon as it has been written.
3. `Table.Make` in `Moves.cs` decides. A move needs a new line, or one from just before that nothing has come from yet, and words that are not on the table already. A name or a day that nobody said is left out. A piece that somebody is editing is left alone.
4. `MinutesApp.Writer.cs` writes the texts and tables with the instructions in `private/writer.md`. Each piece has one writer at a time, who takes what was asked meanwhile (`Calls/Requests.cs`). When somebody changed the piece meanwhile, their words stay and the writer starts again from them.
5. `Grounding.Check` puts a question in place of each number and each name that nobody said. A number counts by its value: "1,200" is "1200" and "12.00" is "12", but "1.50" is never "150" (`Grounding.Value`). Numbers spelled out in English count as digits (`SpokenNumbers.cs`). A translated weekday passes when the model names the words that say it. The first word of a sentence, and one after a dash or a colon, is not checked as a name, because any word has a capital letter there.

A model that fails, or hasn't begun to answer after 3 seconds, is replaced by a second one for that answer. When both fail, the lines are tried again, more and more seldom, for as long as somebody is in the call. From the second time on the header says "AI is behind". A text that could not be written shows "Try again". When a change to a text that is there fails, the text stays in sight with "The AI couldn't make the last change." What was asked is kept, with what was asked meanwhile, and goes to the writer again with "Try again" or with the next request for the piece.

`private/example/call.json` is a call between three made-up colleagues. It goes through the same rules as a real call, without any AI, and plays for each visitor on their own. `scripts/example-voices.py` makes its voices.

## What is checked, and what isn't

- A piece shows only what `Table.Make` and `Grounding.Check` let through. An answer with a number or a name that nobody said is not spoken. What the AI says aloud is its own line, and nothing on the table can come from it. An answer that is more than 12 seconds late is only shown.
- German writes every noun with a capital letter, so only numbers are checked there, not names.
- Everything the AI writes or says also passes a safety model before anybody sees or hears it (`MinutesApp.Check.cs`, limits in `Calls/Moderation.cs`): one check for each piece or change, begun while the model writes its last fields. Until then the others see that a text arrives, as bars of its shape, and the server sends none of its words. What is refused is left out, and the table says "The safety check left something out." While the check can't run, the piece waits and is checked again, and the header says "AI is behind". So the page that is kept has checked pieces only.
- Pieces are changed only by people who were in the call (`Rules.WhyNotChange`). Whoever has the link can read the page and join the call. The id can't be guessed.
- A name is checked by an AI before anybody else sees it. When the check fails to run, the person is "Guest" in that call.
- What people say and write is shown as it is, because the others in the call heard it.

## Amounts, dates and times

`Calls/Amounts.cs` turns the recognizer's sums back into what was said. In English a number that begins with 1 after "the middle", "the big" and the like is read as "one 500", with 1,500 as the other reading. Fifteen and fifty are two readings when the recognizer changed its mind between them. A dollar sign counts only when somebody named the currency in words, or confirmed it. Other signs count at once, because the recognizer doesn't invent them. The AI's texts get no sign that nobody named.

Every amount, date and time in a piece is underlined, and pressing it shows the words it came from (`Amounts.In`, `Calls/Times.cs`, in every language of the app). One with two readings has a wavy line and "check", and pressing it offers both. The choice goes into every piece that took the number from there, and into the line, so that the next text is right too (`Rules.Settle`). A number that another person said without a doubt needs no check. The downloaded page lists what is still doubtful. Deleting the words takes the marks away too.

## Where voices and words go

The sound goes to Deepgram Nova-3, which keeps nothing and doesn't train on it. The words go to OpenAI or Microsoft (GPT-6 Luna) and, when that fails, to Google (Gemini 3.5 Flash-Lite). Both may keep requests for a while, and neither trains on them. The AI's own voice is made by Microsoft and its texts are checked by OpenAI's moderation, and neither keeps anything. The door says this in one line. A model that takes the place of one of these needs a data policy as good: `ikon model show` tells. What people said is never written to the log. The id of a call is the key to its page, so a log line has a short hash of it instead (`CallTag`).

## What is stored, and how it is erased

- The words, the table and the names of a call are one private file for 30 days (`MinutesApp.Keep.cs`), after which IKON deletes it. The days count from the last time the call began with nobody in it (`Rules.Begin`), so a link that is used again is kept for 30 days more. It is a temporary file, so no earlier version stays behind. A save that fails is repeated, and joining waits for none.
- Each person has one empty file for each call they were in, for the same 30 days. It gives them their list of calls. It is named by the time the call began, and is written anew when the call begins again.
- The name and the language that a person used last, for 90 days.
- How many seconds the AI listened to a person on their last day, and how many new names they tried. It has none of their words. The count is changed in one step (`UpdateFor`), because one person can be in two calls at once. It goes with the account, but not with "Delete my data", which would otherwise be a way past the limit.
- Sound and pictures are never stored.
- People of the call can delete the words, or the whole page once the call is over, for everybody.
- When a person deletes their account, or presses "Delete my data" in the menu (guests can too), their lines and the earlier versions of the pieces leave every call that is still kept, and their name becomes "Someone". A call that is open at that moment does the same. An inflected form of the name in a text stays.

## Cost and limits

The recognizer is paid by the second of sound, and the models by the words. A call holds 6 people, 2000 lines and 40 pieces. The AI listens to one person for 4 hours a day (`Allowance.cs`), counted in all their calls. When the lines or the hours run out, the AI stops listening and says so, and the call goes on. When the table is full, the AI's next piece is refused and everybody in the call is told once to remove one.

## To make it your own

- `private/scribe.md`: what comes to the table and what doesn't.
- `private/writer.md`: how the texts and tables are written.
- `private/example/call.json`: the example call.
- `Calls/Amounts.cs`: which numbers are doubtful.
- `Calls/Rules.cs`: how many people, how long things are kept, and the other limits.
- `Calls/Languages.cs`: the languages.
- `frontend-node/src/lib/minutes/colleague.tsx`: the drawn colleagues.
