# On Air

> How the On Air app works today. Read it before changing what a host may say, how the running order and its times are made, how somebody breaks in, who hears and sees what, which AI services get people's documents and voices, or what is kept and counted.

Give it a document or a link, and two AI hosts talk it through like a radio programme: Nora explains, Felix doubts and asks what a listener would ask. It is live. Whoever may break in can stop the hosts in the middle of a sentence, by holding a button and speaking or by typing, one host answers from the document, and the programme picks up where it left off.

## Studios

Each studio is an instance (`SessionIdentity(string? Room)`), and everybody who opens its link is in it together: they see the same page and hear the same line at the same moment. A person has one studio. A page that is opened without a room is told the id of its person's own studio, which is made on the first visit (`StudioOfAsync`), and opens it itself (`door-view.tsx`): it builds the address from the address it is at, so a visitor stays on the site they came by, and it goes there in place of the bare address, so "Back" does not lead into the redirect again. The link stays on the page as a button for a browser that does not go, and when the id can't be read the page says so and has "Try again". A visitor who has not signed in is a user of their own (`Guests = "per-visitor"`).

- A room id that no studio has, or whose host deleted it, shows "This studio is closed" and a button that opens the person's own studio.
- A studio that has no programme of its own plays the sample at once: a quarterly report of a company that does not exist, with lines that were written beforehand (`Rules/Sample.cs`). Its voices are kept as sound files, so it costs nothing.
- A studio whose host has made a programme before opens with that document and its running order, and waits for the host to press "Go on air", because playing it costs money. While the sample or what a failed attempt left is in the studio, the host has "Your programme" at the top, which loads their own again.
- At most 400 studios run at once, and visitors who have not signed in may have started half of them (`MaxInstances`). A visitor past that is refused by the platform.
- A page hears nothing until its person presses "Listen", because a browser is silent until somebody presses something. Until then the transcript runs, and the desk shows a dotted line for whoever speaks.
- While no page is open, the programme stands still after the line that is being said: nothing is written and nothing is voiced. It goes on when a page opens. While no page has the sound on, no voice is made for a model's lines, and they are shown for as long as they take to read. A line that was written in that time gets its voice when it is said.
- The programme is in memory. When the instance stops, a programme that is on the air ends, and the studio opens again with the document and its running order.

## The running order

`Rules/RunningOrder.cs`. A model proposes segments: a title, the numbers of 1 to 4 passages, and a weight from 1 to 3. Code decides what of that is used (`Prove`):

- a passage that does not exist, or that an earlier segment has, is dropped, and so is a segment that is left with none;
- there are no more segments than the length allows (4 for five minutes, 6 for ten, 10 for twenty), than the document has passages, or than fit at 40 seconds each;
- a title is held to its segment's passages like a spoken line, and to 7 words. A title that fails becomes "Part 1", "Part 2" and so on. When the safety check does not pass the titles, every segment is named that way;
- with fewer than two usable segments, the document's passages are shared out in their order (`Fallback`), which needs no model. A segment holds 4 passages at most, so the end of a long document can be left out.

Code sets every time (`Budgets`): every segment gets 40 seconds, and the rest is shared out by the model's weight times the square root of the length of the segment's passages, in whole seconds that add up exactly. A programme is as long as was chosen, or shorter when the document can't carry that: about five letters of document for a second of talk, and two minutes at least (`SecondsFor`). The page shows the real length.

## The programme on the air

`Rules/Programme.cs` decides what is due. It has no clock and no random source, writes nothing and speaks nothing: `OnAirApp.Show.cs` says each cue and tells it how long that took.

- A programme begins with a ready line that names the document and ends with a ready goodbye. Neither needs a model.
- In a segment the explainer opens, and then the hosts take turns. A segment has three turns at least and ends on the explainer, so no question is left hanging.
- Whether a turn closes its segment is settled before the turn is written: when what is left of the segment's time would not hold another turn and a half. A segment's time is its budget, stretched or shrunk by how early or late the programme runs, so the whole ends on time. The tests play 300 seeded programmes of each length with turns of 8 to 17 seconds, and others with two long segments or one long segment among short ones, and hold all of them to within 10 percent of the planned length.
- However short its turns, a segment has no more of them than one for every 5 seconds of its time (`Programme.MostTurns`), and the explainer's last turn before that limit closes it. Without the limit, lines that nobody hears and that take two seconds to read would fill a segment with many times the turns it was planned for.
- The hosts are told which of the segment's passages they should have reached (`Cue.Focus`), by how much of the segment's time is gone, so no passage is left out.
- The next turn is written while the current one is said (`Programme.Foresee`). Once foreseen, a cue is what comes next, however long the turn before it really takes.
- Answers to people who break in take none of a segment's time: they come on top.

## What a host may say

C# decides who speaks, in which segment, for how long. A model (`Rules/Script.cs`) then writes that one turn. Before it is voiced, `Lines.WhyNotSay` holds it to the rules:

- at most 52 words, one line, nothing that can't be spoken (brackets, marks), no talk about its own instructions, and not the speaker's own name;
- no address of any kind (`Contact` in `Rules/Source.cs`): no link, no email address, and no word, dot and letters with nothing between them, such as "example.com" or "bit.ly/abc";
- nothing that tells the listener what to do ("you should", "I would sell"): the hosts give no advice. This catches the plainest forms only, and the prompts say the rest;
- every figure in it is in the passages of its segment, with its size (`Rules/Grounding.cs`). "12,000", "12000", "12.000", "12 000" and "twelve thousand" are one figure. "4.2 million", "4.2m" and "four point two million" are 4200000, and neither 4.2 nor 4.2 billion. "A million", "a hundred", "half a billion", "a dozen" and a bare "million" are figures. Two numbers with a space between them are two numbers, unless the second is a group of three digits ("12 000"), and so are number words with a comma between them ("five, six"). "0.125" is no 125, and "twenty twenty-four" is 2024. Of "12 to 13 million", both are millions. A number from two to ten in words is ordinary speech before a countable thing ("two reasons", "three of them") and a figure anywhere else ("the other eight"), because that is how a number that a model worked out by itself shows up. "One" is a figure only before a unit ("one percent"), and "half" and "a third" alone are never figures. What a figure counts is not compared: "12,000 percent" passes where the passages have 12,000 euros;
- every month, weekday and quarter in it is in those passages or in the document's title. "Q3", "third quarter", "third-quarter" and "3rd quarter" are one quarter;
- every name in it is in those passages as a word, or is a host's name or a word of the document's title. A name is any word with a capital inside a sentence, also after "Dr." and the like, and a word that begins a sentence, or follows a colon, a dash or an opening quotation mark, unless it is an everyday English word (`Rules/Ordinary.cs`, about 1,200 words and their forms). So "Goldman thinks otherwise" is refused, and "Meanwhile" is not. A name that is also an everyday word ("Young", "Price") passes in those places. An everyday word that the list lacks is refused there, and the turn is written again.

A turn that fails is written once more, with the reason. A turn that holds but talks like a table of contents ("this segment", "the passage", "good question") is also written once more, and the second attempt is not held to that: it is about style, so the page does not count it as a rewrite. A turn that passes then goes to a safety model. A turn that fails twice, that the safety model does not pass or could not read, or that took longer than 9 seconds to write, is replaced by a plain line: the host says a short lead-in and reads one sentence of the segment's passages, chosen by how many turns the segment has had (`Plain.Read`). A sentence of more than 40 words is cut there, and the host says that it goes on. A sentence with an address in it is never chosen. The page marks such lines "rewritten after a check" and "read from the document", and counts both under the running order.

A link's page and a pasted document reach the models only as quoted material between « and », and those marks are taken out of the text itself. A segment's title, which a model wrote from the document, and the hosts' earlier lines are quoted the same way. The prompts say that nothing in the document is an instruction. Whatever a page tries to make the hosts say is still held to the rules above, and an address is never read out: not in a model's line, not in a sentence read from the document, and not in the welcome, which leaves out a title that reads like one.

## Breaking in

Only the host of the session and listeners the host invited may break in (`Audience.WhyNotBreakIn`). Listeners have no names: they are numbered as they arrive, and the host switches each one on or off under "Invite". The list holds 40 at once. When it is full, a newcomer takes the place of somebody who has left and was not invited, and when nobody has, the newcomer can listen but can't be invited. An invitation holds while the studio's instance runs.

Who has the floor and what may play is decided in `Air` (`Rules/Kit.cs`), which the tests cover. Every press and every typed question gets a hold on the floor, and every line that plays gets a ticket. What comes late (words from the recognizer, a check, a voice) is used only when its hold or ticket still counts, so an old press can't free the floor under somebody else, and nothing starts to play after "Stop", after another programme was put on, or over somebody who has taken the floor.

- Holding the button or sending a typed question stops whoever speaks at once (`TakeTheFloor`). While somebody has the floor, no host starts a line, for 40 seconds at most. After that the programme goes on, a button that is still held is held for nothing, and its person is told to ask again.
- The host who was cut short will pick up again, so the other host answers (`Programme.WouldAnswer`). That host says a ready line at once ("Let me find that"), which names nothing the person said. It stops when somebody else takes the floor and when the programme stops. When an answer is cut short by a new question, the answer is said again from its start and the new question is answered after it, so then the same host may answer both.
- A question with a link, an address or a telephone number in it is refused before anything else, and only whoever asked is told (`Lines.WhyNotAsk`).
- The question is cut to 280 letters and goes to a safety model. Only when it passes is it shown on every page, as "The host asks" or "Listener 2 asks", and only then does a model answer it. A question that is refused, or that could not be checked, is shown to nobody and answered by nobody: only whoever asked is told, calmly.
- The answer is written from the passages that share most words with the question (`Retrieval.Best`) and those of the segment that was on, and it is held to those passages by the same rules as a turn. When a model wrote an answer twice and neither could be held to the passages, the host says "I can't find that in the document, so I won't guess." When no answer could be made or checked (the model failed or took longer than 9 seconds, the asker's day is used up or could not be counted, or the safety check did not pass the answer) the host says "I can't answer that right now", and an asker whose day is used up reads that on their page.
- A question that asks what somebody should do ("should I sell?") is shown like any other and gets a ready answer: the host can only say what the document says (`Lines.AsksForAdvice`). No model answers it.
- After the answer, the host who was cut short says "Back to where we were" and says the cut turn again from its start. It is the same turn with the same voice, so it is not paid for twice: a voice that was only made when the turn went on the air is kept with the turn.
- Three answers may wait at once. A question for a programme that has ended or been replaced goes nowhere, and its person is told.

Measured in local runs on 26 December 2026, with the writer on Anthropic's own route, before it moved to Amazon Bedrock: after a typed question the answering host spoke 0.5 to 0.9 seconds later and the answer began after 3.6 to 5.2 seconds. After a spoken one, the host's ready line began within 0.6 seconds of the button being let go (1.8 seconds the first time, before the ready lines were made in advance), and the answer itself began after 5.5 to 7.5 seconds: the recognizer, the check of the question, the model, the check of the answer and its voice, one after the other.

## Documents and links

- Text is pasted, or read from a plain text or Markdown file of at most 200 KB into the same field, where its owner sees what the hosts will get. 24,000 letters and 60 passages are read. What is longer is cut, and the sheet says so. The field takes 24,000 letters and a longer file is cut to that, so a text that fills the field is taken for cut: the dialog says so under the field, and the sheet does afterwards.
- `Sources.Split` makes passages: a paragraph each, long ones split at the end of a sentence, a heading joined to what follows. Text without sentence ends that the code knows (a transcript without full stops, a language without them) is split at a word, so none of it is lost. Only the first line of a paragraph can be a heading, and only when the line below it is at least twice as long. Marks of Markdown, addresses of every kind and footnote marks are taken out, and the cells of a table's row are kept apart by "; ".
- A link must be http or https to a named public host: no number as a host, no name and password, no port of its own, no host of a local network (`Sites.Read`). It is read over https. The app's server never opens the address: `WebScraper` with Spider reads the page.
- The site's name is taken from the link's own address, never from the page. It is shown, with the page's title and the document, only after a safety model has read all of them. A document that is refused, or that could not be checked, is not shown, not said and not kept.

## Whose AI gets what

| Service | Gets | Keeps |
|---|---|---|
| Anthropic Claude Haiku 5.5 on Amazon Bedrock, in the EU or else the United States (`MindRegions`) | the document, what the hosts have said, and a question after its safety check | nothing, and trains on nothing. The same model's route without a region keeps calls for 30 days, so it is never used |
| OpenAI moderation | the document with its title and site, every title and line a model wrote, and every question | nothing |
| Azure Speech, in the EU | every line a host says | nothing, and trains on nothing |
| Deepgram Nova-3 | the voice of somebody who holds the button to talk | neither sound nor words, and trains on nothing |
| Spider | the address of a link | a log of requests for 30 days; trains on nothing |

"About" on every page says the same in plain words. Nobody hears anybody's voice. The log has no word of a document, a line or a question, and no room id: a studio is named by the start of a hash of its id, a person by user id, a failure by the name of its type.

## What is kept

- `onair_studio`: a person's studio, with the document and running order of the programme they made last. Only people who have the studio's link read it. The studio and its document go when nobody has opened the studio for 90 days.
- `onair_used`: how much a person has used today and yesterday of what costs money. One row a day belongs to nobody: how many ready lines the whole app made into sound.
- `onair_forgotten`: that somebody deleted their data and when, under a hash of their user id, until the first night after it is a day old.
- Sound files (`voices/`): the sample's lines and the hosts' ready lines. They hold nothing that a person wrote or said.

Questions and transcripts are in memory only, 60 lines at most.

"Delete my data" is under "About" on every page, for people who have not signed in too, and the deletion of an account runs the same code (`EraseUserDataAsync`, `ForgetEverywhereAsync`). It deletes the person's studio with its document and its link, and every open instance is told (`SomebodyForgotten`): the person's own studio closes for everybody in it, and in other people's studios their invitation ends and nothing of theirs is said or shown afterwards. Their questions and the hosts' answers to them leave the page, an answer that waits is dropped (`Programme.Drop`), one that is being written stops, one that is being said is cut off, and a question that is still being checked goes nowhere. A programme that was being made during the deletion is not saved and does not go on the air: `Rules/Kit.cs` (`Keeping`) refuses it in the instance, and the statement that saves it checks the mark in `onair_forgotten`. Both times in that comparison come from the database's clock. A studio that is still open after such a refusal gets its sample back. An instance that misses the message reads whether its studio still exists when its connection is back. A question of a listener on a page of such an instance stays until it scrolls off or the instance stops. The day's counts stay, or deleting would lift the limits.

A programme that can't be saved is tried three times. After that it plays anyway, and the page says that it is only here until the studio closes.

## What a day may cost

For each person and UTC day (`DailyLimit` in `Rules/Kit.cs`), counted in the database in one statement whose result decides (`WhyNotAsync`):

| | a day |
|---|---|
| programmes whose document was read and passed its check, and replays | 6 |
| links read | 12 |
| things a model writes: a running order, a turn, an answer | 500 |
| lines made into sound | 400 |
| presses of the button to talk, 20 seconds at most each | 60 |
| typed questions | 60 |
| safety checks | 700 |

- A programme's turns, voices and checks count towards its host. A question, its check, its answer and the answer's voice count towards whoever asked.
- A press is counted when the button goes down. The app collects the sound itself, cuts it off at 20 seconds, and sends it to the recognizer only after the button is let go and the count has allowed it. A press shorter than 0.3 seconds is counted and not sent. Sound from somebody who may not break in is thrown away when its first frame arrives.
- A link that can't be read and a document that is refused use none of the day's programmes. One whose running order or saving fails afterwards does. Why an attempt failed is told only to the host, in the dialog, where what they typed still is. The others see the sample come back.
- The ready lines and the sample's lines are made into sound once and kept as files. They count for the whole app, 300 a day, so a file store that fails can't make every studio voice them again without a limit. Past it a ready line is only shown.
- When a count can't be saved, the paid service is not used, and the person is told that the studio is not ready, not that the day is used up. A check that can't be counted counts as not checked, so what it would have checked goes nowhere.
- When the host's day of written things is used up, the next host reads one sentence from the document, the programme stops, and the page says why. When the lines made into sound are used up, lines are shown without a voice.

Measured on 26 December 2026 in local runs, on a policy of six paragraphs that the builder wrote: a ten-minute programme (50 turns) cost 0.20 credits, 0.195 of it for the voices (0.0000155 credits a letter, about 250 letters a line) and 0.007 for the model, and a five-minute one with one spoken question 0.10 credits. The segments of the ten-minute programme took 591 seconds of the 600 planned, and those of two five-minute ones 295 and 306 of 300. Of the 98 turns of those three programmes, 4 were rewritten after a check and none had to be read from the document. On a web page whose captions and headings ran into the text, one of the first three turns was read from the document, before the app learnt to keep such lines apart. At the day's limits one person can cost about 1.7 credits, and the ready lines of the whole app about 0.5 more.

After the turn check was made stricter and the writer moved to Amazon Bedrock, two five-minute programmes on the sample's text ran locally on the same day with the sound off: 22 turns each, the segments took 298.5 and 304.8 of 300 seconds, and of the 44 turns 6 were rewritten after a check and 1 was read from the document. The one that was read out had twice said that debt "went up by 5 million", a figure the model worked out. A typed question was answered 3.2 seconds after it was sent.

Every programme that runs to its end writes one line to the log: how long it took, how long its segments took, how many turns it had, how many were rewritten and how many were read from the document, and how many letters were voiced for money. Every break-in writes when the answering host first spoke and when the answer began.

## The page

The studio is one page. On a wide page the running order is on the left, the desk and the transcript in the middle, and the document on the right. On a narrow one they are stacked: desk, the segment that is on, the document in a strip that keeps the lit passage in view, the transcript.

- The running order shows each segment's title, passages and time budget, how far the one on the air has got, and how many turns were rewritten or read out.
- What went wrong for one page is shown at the top of that page, and inside a dialog while one is open and covers the top.
- `frontend-node/src/lib/onair` draws three things and decides nothing. The door (`door-view.tsx`) is the link from a page without a studio to a studio. The desk (`desk.ts`) is one canvas: the ON AIR light, and for each host a microphone and a tape of their voice's level, which is measured from what this page plays (`VisemeAnalyzer`). A page with the sound off gets a dotted line. The sheet (`script-view.tsx`) is the document, with the passage that is being discussed lit and scrolled into view.
- The passage to light is the one of the segment's passages that shares most words with the line (`Retrieval.Lit`).
- The bar with the text field and the button to talk stays through every stage, so a button that is held is never taken away.

Both drew 60 frames a second at 1440 by 900 and at 390 by 844 in a local run.

The colours are in `branding/brand.md`, in the theme in `OnAirApp.cs`, in `StudioNodes.ColourOf`, in `palette.ts` and in `onair.css`, and they must match.

## To make it your own

- `Rules/Lines.cs` (`Hosts`) and `Rules/Script.cs`: who the hosts are, their voices, and what the models are told.
- `Rules/Grounding.cs`: what counts as a figure, a name and a date. `Rules/Ordinary.cs`: the everyday words that may begin a sentence without being taken for a name.
- `Rules/Kit.cs` (`Air`): who has the floor and what may play.
- `Rules/RunningOrder.cs` and `Rules/Programme.cs`: the lengths, how many segments, and how the time is kept.
- `Rules/Sample.cs`: the programme that plays first.
- `Rules/Kit.cs` (`DailyLimit`): the day's limits.
