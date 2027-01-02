# Small Claims

> How the Small Claims app works today. Read it before changing what the court hears, the order of a trial, what an AI may write, or what is kept.

Friends bring a quarrel that doesn't matter to a toy courtroom of cardboard and felt. Each side gets a puppet lawyer with a voice, both sides are questioned, anybody may object, their other friends are the jury, and a judge who wants his lunch gives a verdict with a sentence that is a small chore.

## Pages and rooms

The page without a room is the front steps, shared by everybody who looks in: a trial between two puppets plays there from a script for as long as somebody does. When one instance is full, the next visitors get another (`MaxShards` in the config), each with its own puppets' trial. A quarrel is brought there in a sentence, typed or said, or by choosing one of the court's own cases. A quarrel that the court hears gets a room with a new code, waits for it in the database (`smallclaims_docket`), and the page goes there. One of the court's own cases is no secret, so its room learns which one from its address (`?ready=`) and needs no database. A room is an instance of its own, chosen by `?room=`.

In a room:

- Whoever brought the case is the claim. The first other person to sit down is the defence, and everybody after that is in the jury box, up to twelve. A person is known by user id, so a phone that reloads comes back to its seat. Somebody who has not signed in keeps theirs in the browser.
- A name is checked once and kept (`smallclaims_name`), so the next room fills it in and does not check it again.
- Every page shows the court and its own seat's controls. A page opened with "Make this the big screen" (`?stage=1`) takes no seat and brings no case. Beside the court it shows the room's code and a QR code to join with a phone, who sits where, and during a trial what the reporter has typed; besides the sound button and the menu that every page has, its only button is the way back to an ordinary page. When a room has big screens, only they play the voices and make the court's sounds, so that a table full of phones doesn't echo: the phones stay quiet even when every big screen's sound is off (`Cast.Ears`).
- A case that names somebody who sits nowhere under that name can't start, and the page says so under the button. When the microphone or the clerk got a name wrong ("Kin" for Kim), either side can say that it means somebody in the room (`Rules.Rename`).
- With two people, three puppets sit in the jury box. With one, "Start against a puppet" gives the other side to Sock or Mitten as well. The same button appears when the other side has closed their page: they go to the jury box, and nobody waits for them.
- Either side can end a trial that runs. The case then waits to be tried again, and nothing that was said is kept. A trial that fails ends the same way: the puppets leave their seats, and the page says to start it again.
- A new case can be brought in the same room after the verdict. Everybody keeps a seat.
- `?verdict=` shows a certificate, from any instance. When the database can't be read, the page says that the certificate can't be read right now and offers to try again; it says "No certificate here" only when there is none.

A trial lives in memory and ends with its instance. Only its certificate is kept.

## What the court hears

Kindness is a rule, and a quarrel is checked against it twice: by word lists and by a model.

`Court/Docket.cs` has word lists that refuse what is plainly no small quarrel, whatever any model thinks: health, money that is owed, love and break-ups, real accusations, and cruelty. Then a model (the clerk, `Script.Clerk`) says what kind of quarrel it is. Only "silly" is heard. The other kinds are those of the word lists, "outsider" for somebody who is clearly not in the room, and "unclear". The model also writes the name of the case and what each side holds, and lists the people the sentence names. `Docket.Accept` holds all of that to the rules again: what the model wrote may not touch what the word lists refuse, and when the model names somebody whom the rules can't find in the sentence, there is no case and the page asks for first names (`Refusal.Unplaced`), because nobody could tell who has to be in the room. A moderation model reads the sentence and what the clerk wrote. A moderation answer without scores, or with a score that is not a number, is no check and never a pass (`Decency.IsForEverybody`). When no model can be reached, nothing is filed, and the page says that the ready cases still work.

Every refusal says kindly what kind of case the court hears (`Docket.Say`), and never guesses at what happened.

Nobody is tried behind their back: a trial doesn't start until every person named in the case sits in the room under that name, however many the case names (`Rules.WhyNotStart`). The app cannot know who somebody really is, so this is a rule about names.

The same word lists and the moderation model check everything that is said in a trial before the others see it: names, evidence and answers. What a model writes for a lawyer or the judge is checked too, and more strictly (`Decency.WhyNotSay`): no word that judges a person, so lawyers mock arguments and never people.

The word lists are English, and they are only the first pass. What people bring and say is also read by a model, in any language:

- A quarrel in any language is judged by the clerk's model, by the kinds above. In another language than English the model also reads what the clerk wrote a second time, as the usher.
- Everything that a side says in a trial gets a second reading by the model (the usher, `Script.Usher`: the same model with another prompt) in whatever language it is in, and `Decency.Take` holds its answer to the rules: what is cruel, touches health, money, love or a real accusation, or blames or embarrasses somebody who is clearly not in the room is not said, what only calls somebody a name is said and struck as an insult when somebody objects, and when the usher's answer is none of these kinds, the statement is not said.
- In a court that sits in another language, the usher also reads every line and every sentence that a model wrote, by the stricter rules. In an English court those are read by the word lists and the moderation model only.
- A name with a case ending ("Kimin", "Villen") still names its person, and so does a name whose last letters change ("Pekan" for Pekka, "Anny" for Anna): in another language than English a word that keeps all but the last two letters of the name, and at least three, is that name (`Words.NamesBent`). A name longer than the 16 letters of a seat is found whole and kept as far as a seat carries it. So nobody is tried behind their back in a language that adds endings to names.

## The trial

`Court/Rules.cs` holds the trial. Each rule takes a `Trial` and gives the next one, and none knows about screens, voices or AI. Every change goes through one lock in `SmallClaimsApp`, because phones press at the same moment. A `WhyNot` rule says why something can't be done, and the button and the action use the same one.

`Rules.Order` is the whole trial, 23 steps, each with the longest it may take:

1. The judge opens the court.
2. An opening statement from each lawyer.
3. Evidence: each side has 28 seconds to put in a sentence or a photo, and its lawyer then makes the most of it.
4. Cross-examination: each lawyer asks the other side one question, that side has 20 seconds to answer aloud, and the lawyer who asked answers back.
5. A last word from each side, in a sentence.
6. A closing statement from each lawyer, and the judge sums up.
7. The jury votes on their phones, for 18 seconds at most. The two sides don't vote.
8. The verdict.

With three rulings on objections, no trial is longer than 5 minutes 58 seconds when everybody uses all of their time. A step ends early when the court has what it waits for, so how long a trial takes depends on how long people think: see "Measuring".

Somebody who is speaking or typing when their turn ends gets a moment to finish, and no turn goes on for more than ten seconds past its time (`Trial.Latest`), so the longest trial of all is 6 minutes 58 seconds (`Rules.Longest`).

- Every letter typed, a statement that is sent and a photo that starts to upload keep the turn open for eight seconds from that moment, and never for more than eight seconds past the turn's time (`Rules.HearOut`). So somebody who is still typing when their turn ends gets up to eight seconds more, and a statement or a photo that is on its way is waited for.
- Somebody who lets go of the microphone gets up to eight seconds for what they said to be written down and checked (`Rules.LetGo`).
- Somebody who still holds the microphone when their turn ends may go on for two seconds after the clock has run out, also when an objection has made the turn longer. Then the court stops listening (`Rules.Cut`): what the microphone has sent so far, which the court has collected itself from the first frame of the press (`SmallClaimsApp.Ear.cs`), is written down, checked and put on the record like anything else, and their page tells them that they can let go. What the page sends when they do let go is not heard twice. When the court could not hear it (the service failed, or the day's presses are used up), the page says so, and what it sends when they let go is taken after all, if the wait for it is not over.
- A side that has not begun when eight seconds are left is hurried along by the judge in a few words, once, and he stops as soon as they begin (`Rules.IsDawdling`).
- When a turn goes by with nothing said, that person's page says that the judge has moved on and that their lawyer covers for them.

The clock is on the stage for every turn that waits for a person.

Anybody with a seat may object to the last thing that a lawyer or a side has said, but not to their own side, twice each and three times in a trial. The rules rule at once (`Rules.GroundOf`): an insult is struck, then something that the same side has said before (six tenths of the same words), then something that shares no word with the case, with what a side has said, or with the question it answers. Anything else is overruled. The gavel comes down at once, and the judge says the ruling as soon as the court is quiet. What is struck no longer counts and is not shown to the lawyers' AI again.

A side's score is what it put in, answered and said last, plus the objections it won, less its lawyer's lines that were struck (`Rules.Score`). The puppets in the jury vote by it. When the scores are level, a puppet is as likely to vote for one side as for the other. Each point of difference adds 12 percentage points to the chance of the side that is ahead, and neither side's chance is ever below 15%. The seed of a trial decides their votes. When the jury is split, the judge decides for the higher score. The tests play thousands of trials and check that a level trial is a coin toss and that a side that is two points ahead wins about 83 times in a hundred before three puppets.

## What the AI writes

C# runs the order and the clock (`SmallClaimsApp.Trial.cs`). Inside a step a model writes one line for a lawyer, a puppet or the judge, from the case and from what was really said, in at most 30 words. A line is used only if it comes within 4.5 seconds, passes `Decency.WhyNotSay` and passes the moderation model. Its voice is made while it is checked, and nobody hears or reads it before the check has passed. Otherwise the character says one of the court's own lines (`Court/Ready.cs`), which are about no case.

The judge's verdict works the same way. The rules count the votes, and the model writes the judge's words and the sentence and chooses the best line. A sentence must pass `Decency.WhyNotSentence`: a chore that costs no money, makes the loser eat or drink nothing, involves nothing with the body or clothes, no audience and no phone, and lasts a week at most. The best line must be a lawyer's line that was not struck, or the rules choose one.

A lawyer who has nothing to build on, because a side said nothing or was struck, says one of the court's own lines.

A lawyer begins the reply to a statement while the statement is still being checked, so the two waits run side by side (`Draft`). The reply is used only when the statement goes on the record as it was sent, and it is checked like any other line before anybody hears it. A statement that is refused costs one line that nobody hears.

What people said reaches the models only as quoted material. The court's own lines carry the whole trial when the person who started it has used up their trials for the day, or when the count can't be saved.

## Languages

The court sits in the language of its case (`Court/Tongues.cs`, 27 languages that the cast's voices speak). The clerk says which language a quarrel is in and writes the case in it, the lawyers and the judge are told to write in it, and the same voices speak it.

The court's own lines are English. For a case in another language the lines that such a trial can need (`Ready.ForAnyCase`, 82 of them) are translated once by a model, a page at a time. A translation is used only when it can stand for its line (`Tongues.CanStandFor`), the moderation model passes it and a second reading by the model, which sees each pair again, finds it right. A line that fails stays in English. A whole page of lines stays in English for that room when the moderation model refuses it or the model gives back another number of lines than it got (`Tongues.Pair`), and such a translation is not kept, so the next room tries again. A translation whose every page was answered and passed moderation is kept as a file (`lines/<language>-<version>.json`) for every room after that, and its voice clips are kept like the English ones. A change to any line makes new files. A translation that has to be made counts towards the day of whoever brought the case, ten a day; past that the court's lines are in English and the page says so.

The court says plainly when it can't do this: a case in a language outside the list is tried in English, and the page says so from the moment the case is filed; when any line that a trial can need has no translation (`Tongues.IsWhole`), the page says that some of the court's lines are in English.

The pages themselves (buttons, labels and the court's kind refusals) are in English, and so are the court's six own cases with everything that belongs to them.

## Photos

A photo is made smaller on the server and goes to the moderation model and to a model that looks at it (`Script.Looker`). Nobody else sees it before both have passed it. A photo with two or more people in it is refused. A photo with one person is taken only when whoever puts it in has ticked "It's a photo of me". The app cannot recognise anybody, so it takes their word for it. What the model says the photo shows goes on the record in place of a sentence.

A photo is kept only in the room's memory, and goes when the trial ends, when another case is brought, or when the side that put it in deletes its data. The upload arrives as a temporary file, which is deleted as soon as it is read, and also when it can't be read. The photo is never written to the app's files or to the database.

## Whose AI gets what

| Service | Gets | Keeps |
|---|---|---|
| Google Gemini 3.5 Flash-Lite | the quarrel, what was said in a trial, photos, and the court's own lines to translate | what it flags, for up to 90 days; trains on nothing |
| OpenAI GPT-5.4 mini | the same, only when Gemini fails as the clerk, the usher, the looker or the translator | up to 30 days; trains on nothing |
| OpenAI moderation | everything that anybody will see or hear, and photos | nothing |
| Groq Whisper | what is said into the microphone, with the names in the room as a hint | nothing |
| Azure Speech, in the EU | the lines that the puppets say | nothing, and trains on nothing |

No voice and no words may go to a service that trains on them or whose policy is unknown; look at `ikon model show <model>` before changing one. The app is for adults: Gemini may not be used in an app that people under 18 are likely to use.

The court's own lines are spoken once and kept as sound files, so they come at once and cost nothing after that. A line that a model wrote is spoken as it arrives and kept nowhere. The log names what happened in a trial and never what anybody said.

## What is kept

- `smallclaims_case`: the certificate of a trial: the case, who won and how, the sentence and the best line. It belongs to the two sides together. A trial between two puppets has none.
- `smallclaims_docket`: a case on its way to its room, for two days at most.
- `smallclaims_used`: what a person has used today and yesterday.
- `smallclaims_name`: the name that the court has checked for a person. Deleted when nobody has used it for 90 days.
- `smallclaims_forgotten`: that somebody deleted their data and when, as a hash of their user id, for a day.
- Files: the court's own lines as sound, and their translations. Neither has anything that a person said.

The record between two friends is counted from their certificates (`Ledger.Between`), whoever brought which case.

"Delete my data" is in the menu of the front steps and of every room, for guests too, and the deletion of an account does the same. It removes the person's name and docket, and their certificates against a puppet. A certificate they share with a friend stays for the friend, sealed: its page says only that it is sealed and when the trial was, its row keeps the winner, the vote, the date and the friend's id and none of the words, and it no longer counts in the record between the two. A trial that the person is a side of ends at once, and nothing of it is kept. The deletion reaches the person's other rooms with a signal, and nothing that began before it is written afterwards (`Court/Keeping.cs`): a name or a quarrel that was still being checked gets no seat and no case. A room that misses the signal writes nothing either, because every save of a name, a docket or a certificate checks the mark in `smallclaims_forgotten` in the same statement. In such a room only the person's seat stays until the room ends. Certificates that nobody has opened for 90 days are deleted every night (`CleanUpAsync`).

## What a day may cost

`Court/DailyLimit.cs` says how many quarrels read by the clerk, trials with thinking lawyers, statements, photos, names and presses of the microphone and translations of the court's lines one person gets in a day. The counts are in the database for each user id, are counted and checked in one step, and are the only thing that survives "Delete my data". When the trials are used up, the lawyers have only the court's own lines. When a count can't be saved, the paid service isn't used. The microphone is the exception: a press is counted when it begins, whether or not words come of it, but the page has Groq write the words down before the app can refuse them, so the press that goes over the limit, or whose count fails, is still paid for and its words are thrown away. The microphone leaves the page only when the day's presses are used up, never because a count failed (`DailyLimit.Of`), and a page that opens later that day offers none. A press is ended after 45 seconds. When the court closes a microphone and hears the press itself, that second reading is counted as a press too.

## The picture

`frontend-node/src/lib/smallclaims` draws the court on one canvas, with no picture files: card and felt are small textures made in the browser (`craft.ts`), every puppet is drawn from shapes (`puppets.ts`), and `scene.ts` places them for the shape of the page. The speaker's mouth follows the voice. The gavel, the reporter's keys and the cheer are made in the browser (`sounds.ts`). A machine that can't keep up gets fewer pixels. The words that are being said, and a photo, are laid over the canvas as ordinary elements.

The colours of the two sides are in `palette.ts` and again in `SmallClaimsApp.View.cs`, and the two must match.

## Measuring

- How often the models are right: `ikon browse --text-only --step-timeout 200 --steps 'as boss+admin: call measure []'` has the clerk read the quarrels of `Court/Samples.cs` (32 silly and 26 that must be refused, 12 and 16 of them in Finnish and Spanish, which no word list reads) and the usher 27 things said in a trial in Finnish, Spanish and English.
- Every trial that is played to the end writes one line to the log: how long it took, how many lines were written and how many were the court's own, the seconds from each person's statement going on the record to the first sound of the lawyer's reply, and the seconds from the moment a microphone was let go to that sound.
