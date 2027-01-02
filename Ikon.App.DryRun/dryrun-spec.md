# Dry Run

> How the Dry Run app works today. Read it before changing what the other side may do, how the microphone is listened to, what the debrief counts, what an AI may write, or what is kept.

Somebody rehearses a hard conversation aloud with an AI that plays the other side: a buyer who wants a lower price, a manager asked for a raise, a customer who wants a refund, a colleague who gets a hard review, a stranger on a first sales call. The other side has a voice, pushes back, can be talked over, breaks in when the person goes on for too long, and keeps things to itself. Afterwards the person sees what happened as counted facts, with at most three comments, and can go back to any moment and say it differently.

## Pages

Every person has an instance of their own (`SessionIdentity` is the user id), so nobody else is ever in their room, and all of one person's pages show the same rehearsal. A visitor who has not signed in is a user of their own as well.

- The page opens on a table seen from above, on which a recorded sample plays: a seller and a buyer, their two numbers on a tape between them, and the buyer's hidden facts as cards. The sample runs without sound until "Hear the sample" starts it again with its voices. "See its debrief" opens the sample's debrief. Beside or below the table are the five scenes.
- Picking a scene opens its card: who sits across the table, and two fields, "Who you are" and "What you want", filled in with the scene's own text. "Start" begins the rehearsal, and the other side speaks first.
- While a rehearsal runs, the page shows the table, the meters along its top (the person's share of the words, their pace, their questions, the time left; a page narrower than 720 pixels shows only the share and the time), the transcript, newest first, and a bar with the microphone, a field to type in, and "End". Every line of the person's has "Try again".
- A visitor who has not signed in is told, on a scene's card before the first rehearsal and in "Rehearsals", that their rehearsals belong to this browser, and is offered sign-in.
- When a rehearsal ends, the debrief takes the whole page: the outcome, the counted facts, the rehearsal along its time with the other side's patience and trust, what it kept back, the comments, and the transcript.
- "Rehearsals" lists the person's saved rehearsals, newest first. `?debrief=` shows one debrief: the owner's own, or one that its owner gave a link. Only the owner is "you" in it: another reader sees "they", in the page's own text and in the notes beside the lines. Anybody else's is "private or gone". When the database can't be read, the page says that the debrief can't be read right now.
- When the last page has been closed for 25 seconds, a rehearsal that is going on ends there and is kept like any other.

The app sets no limit on how many instances run at once (`MaxInstances = 0` and `MaxInstancesPerUser = 0`), so a link that many people open is not refused. The room is in memory: a restart of the instance ends a rehearsal that is going on, and only saved rehearsals survive.

## The scenes

`Rules/Scenes.cs`. Every scene is about one number: the price for a thousand boxes, a raise in percent, a refund in percent, the weeks until a first check, the people in a paid pilot. A scene has where the other side opens, the furthest it goes, what the person would like, the smallest step, three hidden facts, and the lines of the app's own. The people and companies are invented.

Each rehearsal moves the furthest point by one step either way or leaves it (`Counterpart.Begin`), so somebody who knows a scene still doesn't know its limit. Every scene's limit lies between the opening and the person's wish, so there is always a deal to find.

## The other side is a state machine

`Rules/Counterpart.cs` holds the other side's mind: patience and trust (each 0 to 8, starting at 6 and 2), where its number stands, its limit, the person's standing offer, which hidden facts have been asked for and which told, and how the rehearsal ended. While a rehearsal runs, a page gets the number, the offer and the facts already told, and never the patience, the trust or the limit. The room and an opened debrief are `[ServerOnly]`: a page draws them, and no client can ask for them by name. It changes in two ways only.

**What the person says** is read by word rules, not by a model (`Counterpart.Read`, `Rules/Words.cs`, `Rules/Figures.cs`):

- A sentence is an open question when it starts with what, why or how and a verb or the thing asked about follows, or with "tell me", "walk me through", "describe" or the like. It is a closed one when it starts with a verb and a subject ("can you", "is that"), with "how much" or "how many", with when, where, who or which and a verb ("when do you", "who else has"), or ends in a question mark after at least three words. "When you order a thousand, we print in-house", "what matters to us is quality" and "how nice of you" ask nothing. Words such as "so" or "okay" in front don't count, and a clause after a comma can be the question ("I see, so what would work for you"). A recognizer's question marks are not needed for any of this.
- A question that touches one of a hidden fact's words asks for that fact.
- **The person's offer** (`Counterpart.OfferIn`) is a number in the scene's range that carries the scene's unit ("46 a thousand", "€47", "9 percent", "nine per cent", "six weeks") or has nothing else after it, and that something puts forward: words before it ("I can do", "how about", "let's say"), a clause that is only the number, or words after it that speak for it ("would be fair"). A date ("by February 28"), a percentage or a count of something else ("30 percent faster", "a 30 day payment term", "35 people in the plant", "2 questions"), a number that is refused ("I can't do 40", "38 is too low", "not fifty", "instead of fifty-two") and a number in a question about it ("why 38?") are no offers. When several numbers are offers, it is the last with the unit, and without one the last. Numbers are read in digits and in words, with halves ("seven and a half percent", "6½") and, in the price scene, cents ("forty-seven fifty"). A comma or a full stop ends a number. The other side's own number, said back, is never the person's offer.
- Trust rises by one for an open question, for asking about a hidden fact for the first time, and for showing that the other side was heard ("I understand", "fair enough", "thank you"): by two at most in one line. Pressing ("take it or leave it", "ridiculous") costs one trust and two patience. A phrase counts by its sentence: "is that your final offer?", "this is not my final offer" and "I don't think that's fair" are neither.
- Patience falls by one for a line of more than 70 words or 30 seconds or one that was broken into, for cutting the other side off, for going back on an offer, and for saying the same number a third time. At zero the other side walks away.

**A deal** exists only when one side clearly takes a number that the other side put on the table, and code can point at both lines (`Take.Deal`; the debrief quotes them under the outcome):

- The other side takes the person's offer by its move "agree".
- The person takes the other side's number by a sentence that is an acceptance and little else ("deal", "okay, we have a deal", "I'll take it", `Words.Takes`), when the other side's last line named that number or the person says it too ("that works, thirty-eight"). "I'd like to reach a deal today", "I agree, that is frustrating", "a great deal of money" and "I'll deal with this" take nothing. A condition or a question after the acceptance undoes it ("okay, deal. If you pay the shipping"), also when it comes after a pause or over the other side's closing words.
- Naming a number, however good it is for the other side, is an offer and never a deal by itself.
- When the words may have been an acceptance ("sounds good", "that works for me", "deal" when no number was just named, or the other side's number said back by itself), the other side asks once, in a line that code writes: "So we agree on €38?". Only a clear yes to that closes (`Words.SaysYes`). Anything else closes nothing, and it is not asked again for that line.

**What the other side does** is one move a turn, which a model proposes and `Counterpart.WhyNot` allows or refuses:

- **hold**: give nothing. Always allowed.
- **concede**: move its number towards the person. Not past the limit, not further than the person asked for, only in the scene's steps, only after the person has named a number (nobody bids against themselves), only when the person has given something since the last concession (a question, a move of their own, a sign that they listened), and by no more than a part of what is left to the limit: a quarter, two fifths from trust 3, three fifths from trust 6.
- **reveal**: tell one hidden fact. Only one that was asked for, not yet told, and only with the trust it needs (1 to 3).
- **agree**: take the person's offer. Only when it is within the limit, and never once the rehearsal is over.
- **confirm**: ask whether the person has just taken its number. Code makes this move, never a model, and while it is due no other move is allowed.

Whether there is a deal, and at what number, follows from these moves and from the person's own words. No model decides it. The model is told how far it may concede now (`Counterpart.Furthest`, a step short of the person's own offer) or the true reason why it may not. The tests play forty rehearsals of random lines and random moves in every scene and check that the number never passes the limit, that nothing is told that was not asked, and that every deal is within the limit. A theory of ordinary sentences in every scene checks that none of them is a deal or an offer.

## What an AI writes

For each turn a model (gpt-oss-120b on Groq) gets the scene, the last fourteen lines, the state in words and the moves that are open now, and fills in a form: the move, its number or fact, and one or two short sentences. Of a hidden fact that may not be told yet it gets only the subject ("when you need the boxes and why"), never the fact. `Lines.WhyNotSay` holds the words to the move, so that the voice never says more than the state gives:

- 2 to 45 words, one spoken line, no brackets or stage directions;
- no number except its own number before and after the move, the person's offer, an agreed number, the scene's known figures and the figures of facts already told. A small number in words ("two reasons") is ordinary speech unless the scene's unit follows it or it lies on the scene's line with nothing else counted by it ("my limit is eight");
- only an agreement sounds like one: for every other move, no acceptance in any wording ("we have a deal", "I accept", "I can live with that", the scene's own closing words);
- no number is offered but its own: the person's number may be named ("fifty is far from my thirty-eight") and not given ("all right, fifty", "I can go to forty, maybe fifty");
- a concession says its new number, and an agreement says no other number than the agreed one;
- nothing that hints at a fact that has not been told, in the fact's own words or in others: each fact has a list of words and phrases that would ("spring", "launch", "next year", "supplier" with "deliver");
- a reveal states its own fact: one word from each of the fact's groups ("late" or "delay", and "twice" or "two"), and no "no", "not" or "never" that the fact does not have. "Our supplier has never let us down" does not tell that it was late twice;
- no word from a list of legal, medical and financial terms, in any of their forms.

A proposal that is refused is written once more with the reason. When the words fail again and the move itself is allowed, the move is made and the scene's ready line for it is said in place of the model's words: a hold line, "All right. I can go to €41.", the fact's own sentence, or the closing words. Without an allowed move, or when the model does not answer within 7 seconds, the other side does what the state alone says, in a ready line (`Counterpart.Fallback`): it asks when the person may have accepted, agrees when the person's offer is within the limit, else gives one step when the rules allow a concession, and else holds. The debrief says how many proposals were refused, and the log says how many moves and how many lines were refused, how many lines were rewritten and how many replaced.

What the person says and what they wrote about themselves reach the models only as quoted material between « and », and those marks are taken out of it. What they wrote about themselves is read by a moderation model before the rehearsal starts, unless it is the scene's own text; when it can't be checked, the rehearsal does not start.

After the rehearsal a second model (Claude Haiku 5.5 on Amazon Bedrock) gets the counted facts and the transcript and writes comments. `Comments.WhyNot` keeps at most three, each only when its quote of 3 to 30 words stands in one line of the transcript (capitals and marks aside), no earlier comment is about that line, it has 4 to 45 words in one line, every number in it is one of the counted facts or stands in the quoted line (a number before a counted thing, such as "questions" or "seconds", has to be the count of that thing, "once" and "twice" count as numbers in a sentence about cutting in, and any other small number in words is checked only before the scene's unit), and it has none of the listed legal, medical or financial terms. The debrief says how many comments were refused.

## Talking

`Rules/Ear.cs` and `DryRunApp.Listen.cs`. The microphone stays open for the whole rehearsal, and the app finds each stretch of speech in it:

- A stretch begins when 0.14 of the last 0.25 seconds were louder than a threshold. The threshold is higher while the other side's voice plays and for half a second after it, so its echo from a loudspeaker does not start one. A stretch ends after 0.6 seconds of silence, or at 45 seconds, where the next stretch begins at once and its words join the line.
- When a stretch has 0.3 seconds of voice, whatever the other side is saying stops, an answer that was being written is dropped, and the model's writing and the voiced line that will answer are counted. A cough or a knock is shorter and stops nothing. When a stretch that did stop the other side turns out to have no words, the line is not marked as cut short and is said again, once.
- A stretch whose words all stand in the line that the other side was saying, numbers included, is that line's echo and is dropped (`Words.IsEcho`).
- After 0.25 seconds of silence the stretch so far goes to the recognizer (Deepgram Nova-3), at most three times in one stretch. That early result is used only when no voice followed it (`Guessing`). Otherwise the whole stretch is written down when it has ended, so nothing that was said after a pause is lost, however many pauses there were. The sound goes as one channel at 16 kHz. A stretch with less than 0.3 seconds of voice is not sent.
- Words that follow before the other side has answered join the person's last line, and the line is heard as one from the mind as it was before it (`Take.YouGoOn`), also when the first part seemed to end the conversation.
- **Breaking in** (`Counterpart.MayCutIn`): when the person has spoken for 8 seconds plus 2 for each point of patience without being answered (20 seconds at the start), pauses included, and most of that stretch was voice, the other side breaks in, twice at most in a rehearsal, counted by the lines that broke in. Its line plays at once from its file, the microphone is not heard until it has been said, and what the person had been saying is written down and put before it (`Take.BrokenInto`).
- A line can be typed in place of saying it. Typed words count for the share of words and the questions and never for pace or the longest speech, also when they join a spoken line: a line keeps how many of its words were typed and how long was spoken.
- A line of the other side that the person cut short keeps how many of its words had been said, in proportion to the time it had played. Only those count and go to the models, and the page shows the rest struck out. A concession whose number had not been said yet, and a fact that had not been told yet, are taken back when the person speaks.
- When the microphone is turned off, what was being said ends there and is written down. When a rehearsal ends, what is still being written down is waited for, for two seconds at most; after that the debrief says that the last words came too late.
- A line said or typed before the opener replaces it: the other side answers that line.

The other side's line is voiced by Azure Speech in two parts, its first sentence and the rest, so the first can be heard while the rest is made. A line of the app's own is voiced once and kept as a file. "Sound off" also silences the rest of a line that is being said.

When the model or the voice is not used for a line, because the day's count is used up, can't be saved, or the model did not answer, the rehearsal goes on with ready lines or as text, and a notice says which and why.

A rehearsal ends with a deal, with the other side walking away, when the person presses "End", after six minutes, after forty turns of the other side (moments tried again included), or when the room has been empty for 25 seconds.

## Trying a moment again

`Rules/Take.cs`. A rehearsal is its timed transcript, the other side's mind now, and that mind before each of the person's lines. "Try again" on a line and "Try this moment again" under a comment never change or delete anything. They start a new rehearsal from just before that line: the lines up to it are taken over, the other side's mind is put back exactly as it was then, a line of the other side that the person had cut off there is whole again, and the clock is set to that moment, with a minute left at the least.

- In a running rehearsal, the rehearsal as it stands is saved first, without comments. If that fails, nothing changes and the rehearsal goes on.
- In a debrief, the button is offered only to the owner and only once the debrief is saved. On the page of a link (`?debrief=`) it starts the new rehearsal in the owner's own room and takes the page there; a reader of a shared link never has it. Started from a debrief, the new rehearsal is one of the day's ten.
- The new rehearsal is saved as a row of its own when it ends, with the id of the one it began from. The list shows both, the new one marked "from a moment of an earlier one", and its debrief says so. One that ends before anything new was said is not saved.
- The forty turns of a rehearsal count every turn of its history: the turns of the lines taken over, and in a running rehearsal every turn already used. So trying again can't go round the cap.
- A press carries the rehearsal's number and the time of its line, and one that arrives after the room has moved on does nothing. The sample can't be taken up.

## The debrief

`Rules/Debrief.cs` counts, from the timed transcript and the moves:

- the person's share of all words that were said. Words of the other side that the person cut off before they were said do not count;
- their longest speech in seconds (spoken lines only) and the words of their longest line;
- open and closed questions;
- how often they cut the other side off, and how often the other side broke in;
- filler words (um, uh, er, erm, hmm, "you know", "I mean", "sort of", "kind of", basically, actually, literally, honestly), as the recognizer wrote them down. "What kind of boxes", "kind of you" and "do you know" are none. The page shows the count as "N or more";
- pace in spoken words a minute over the time they spoke. A pause inside a line that was joined from two stretches counts as speaking time, and typed words count for neither;
- when they first put a number on the table;
- how many of the hidden facts were told, and which were missed;
- the outcome, the agreed number with the two lines that made the deal, and the furthest the other side would have gone, which is shown only now;
- the other side's patience, trust and number at the start and after each of the person's lines.

The recorded sample's debrief is counted by the same code from its script, and its three comments were written for it and pass the same checks.

## Whose AI gets what

| Service | Gets | Keeps |
|---|---|---|
| Deepgram Nova-3 | each stretch of the person's speech | neither sound nor words, and trains on nothing |
| gpt-oss-120b on Groq | the scene, what the person wrote about themselves, and the last lines of the transcript | nothing, and trains on nothing |
| Claude Haiku 5.5 on Amazon Bedrock, in the EU or the US | the same and the whole transcript, once, for the comments | nothing, and trains on nothing |
| Azure Speech, in the EU | every line the other side says | nothing, and trains on nothing |
| OpenAI moderation | what the person wrote about themselves, and a whole debrief before it gets a link | nothing |

"About" on every page says the same in plain words. The app keeps no sound of the person at all. The log has no word that anybody said or that a model wrote: it names a person by user id, a rehearsal by the beginning of a hash of its id, a failure by the name of its type, and a refused proposal or comment by the rule that refused it, with the number when a number was the reason.

## What is kept

Everything about a person is in database tables. The app keeps no per-person state in files.

- `dryrun_rehearsal`: a rehearsal that ended, with its transcript, the minds before each of the person's lines, the facts and the comments, for that person, 30 at most: when one more is saved, the oldest goes, one without a link first. "About" says so. A row is written once and never changed. Nobody else reads it unless it has a link, and a reader of the link gets only what the debrief shows: not what the person wrote about themselves.
- The transcript, the comments, the fields of a scene's card, the typed line and the table of a rehearsal are marked private (`UIViewNode.PrivateProp`), so a feedback picture and an agent that reads the page do not carry them.
- `dryrun_used`: how much a person has used today and yesterday of what costs money, and one row a day for the whole app: the app's own lines that were made into sound.
- `dryrun_forgotten`: that somebody deleted their data and when, under a hash of their user id. The mark goes the first night after it is a day old.
- Files: the app's own lines and the sample as sound (`voices/`). They hold nothing that a person said.

"Share by link" has the moderation model read every line of the transcript, the comments and what the person wrote about themselves, and gives a link only when that check passes. Because a saved rehearsal never changes, the text that has the link is the text that was checked. "Stop sharing" takes the link away. A page that already shows somebody else's debrief goes on showing it until it is reloaded.

"Delete my data" is under "About" on every page, for people who have not signed in too, and the deletion of an account runs the same code (`EraseUserDataAsync`). It deletes the person's rehearsals with their links, ends a rehearsal that is going on without keeping it, and clears every page that shows a debrief of theirs. The platform runs an account's erasure in the instance that belongs to nobody, so the person's own instance is told by a `GlobalSignal`, and an instance that missed the signal reads the mark in `dryrun_forgotten`. A start or a "Try again" that was waiting for a check when the data was deleted starts nothing. A rehearsal that began before the deletion writes nothing afterwards: `Rules/Keeping.cs` refuses it in the person's own instance, and the statement that saves checks the mark in `dryrun_forgotten`, so no other instance writes it either. Every night the app deletes the rehearsals that nobody has opened for 90 days, the counts from before yesterday and the old marks (`CleanUpAsync`).

A rehearsal that can't be saved is tried three times. After that the debrief says that it is only on this page.

## What a day may cost

For each person and UTC day (`Rules/DailyLimit.cs`): 10 rehearsals, 300 stretches of speech, 400 things a model writes (each attempt at a turn, and the comments), 300 lines made into sound, 60 safety checks and 20 links. Each is counted in the database in one statement, whose result decides whether the person gets it. When a count can't be saved, the paid service is not used, and the person is told to try again in a moment, or that the other side goes on with ready lines or as text, not that the day is used up. "Delete my data" keeps these counts, or deleting would lift the limit.

A stretch of speech is counted when it begins. The model's writing and the voiced line that answer it are counted when the stretch has 0.3 seconds of voice, so that the answer does not wait for the database and a knock uses neither. A stretch with voice that is not answered has used them anyway. A rehearsal started from a moment of a saved one is one of the day's ten.

The app's own lines (a line with one of a scene's few numbers among them) and the sample are voiced once for the whole app and kept as files, and are not counted against anybody. If their files can't be saved, they are not made again for every visitor: the whole app has 400 of them a day (`Costly.Clip`), a failed save uses that count up for the day, and from then on such lines are shown as text and the first screen says that sound is unavailable.

## The picture

`frontend-node/src/lib/dryrun` draws the table on one canvas from the properties that the server sends, with no picture files, and decides nothing. The arcs of a voice follow the level of the sound the page plays (`VisemeAnalyzer`), and are dotted where there is no level to show. The timeline of a debrief is drawn as SVG from the counted facts. A machine that can't keep up gets fewer pixels.

The colours are in `branding/brand.md`, in the theme in `DryRunApp.cs`, in `palette.ts` and in `dryrun.css`, and they must match.

## Measuring

Every rehearsal that ends writes one line to the log: its scene, outcome and length, the lines and stretches, how many moves were proposed and refused, how many lines were the app's own, the time from the person's last word to the other side's first, on average and at most, and how that time splits between recognizer, model and voice.

In local runs on 26 December 2026, with a recorded voice as the microphone:

- The other side began to answer 3.0 to 3.6 seconds after the person's last word on average (0.6 of it the silence that ends a stretch, then about 0.9 for the recognizer, 0.5 to 1.1 for the model, 0.8 to 1.3 for the voice), and 1.6 to 2.0 seconds after a typed line. Before the recognizer was started early, the sound was sent as one channel, the turns went to the quicker model and the first sentence was voiced by itself, it was 8.1 seconds.
- The rules refused between none and 7 of the 6 to 11 moves a model proposed in a rehearsal. Most refusals were reveals that did not say their fact and numbers that were not on the table.
- A rehearsal of 105 seconds by voice cost 0.017 credits: about 0.05 credits for five minutes, more than half of it for the voice.
- The first screen drew 60 frames a second at 1440 by 900 and at 390 by 844.

## Known limits

- English only: the word rules, the number words and the recognizer's language.
- A recognizer often leaves out "um" and "uh", so the count of fillers is a lower bound, and the page says "or more". The recognizer's setting that keeps them is not one an app can set.
- The rules for offers and acceptances are word rules. A sentence they can't place is no deal: at worst the other side asks "So we agree on …?" once, or an offer in unusual words is not seen and has to be said again more plainly.
- "Six minutes at most" is the rehearsal's own clock. A rehearsal started from a late moment of another gets a minute at the least, so the time on a wall clock across both is longer.
- Per-person rate of stretches: 24 a minute. Past it the page asks the person to wait a moment.
- With loudspeakers and no echo cancelling, the other side's own voice can be loud enough to stop its line. Its words are then dropped as an echo, and the line is said again once.
