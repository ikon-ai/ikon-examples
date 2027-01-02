# Limelight

> How the Limelight app works today. Read it before changing the rules of the show, who writes and checks the questions, how the screens work together, or what is checked, counted and kept.

A live quiz show about any topic. The big screen is a wall of light bulbs, and the host, Watt, is a face made of them. People join with their phones, and Watt talks about what they answered.

## Rooms and screens

Each show is an instance of its own, chosen by `?room=`. The page without a room starts a show or joins one by its code. The first page that brings a topic and `stage` to an empty room makes its person the host (`Claim`). A big screen is a page opened with `stage` by the host: it has the wall, the voice and the controls. Every other page is a contestant's, even when somebody adds `stage` to its address. Only a big screen can start a show, end it or begin another one. A big screen can also play ("Play here"), so one computer is enough to try the app.

A contestant is known by user id, and a visitor who has not signed in keeps theirs in the browser. A phone that reloads therefore comes back to the same score. A show lives only in memory and ends with its instance.

The show, the host's words and the sign on the wall are `[ServerOnly]`: they hold the right answers, everybody's answers and user ids, so no browser can ask for them. Each page is drawn on the server and gets only what it shows.

## The rules

`Show/Rules.cs` holds the rules. Each takes a `Show` and gives the next one, and none knows about screens, voices or AI. Every change goes through `LimelightApp.Change`, because phones answer at the same moment. A `WhyNot` method says why something can't be done, and the page and the action use the same one.

## Writing the questions

`WriteAsync` in `LimelightApp.Director.cs` starts when the topic is known, so that the questions are ready about when people have joined. First it counts the show for its host and has the topic checked, which takes a second or two. Four writers work at the same time, one for each kind of question. Then another model checks every fact and names the questions to drop. The writers write more questions than a show needs. When a kind runs out, another takes its place (`Rules.Arrange`), and a show with too few questions is refused.

## Running the show

`RunAsync` goes from the welcome to the winner. The time to answer runs while Watt reads the question, and it ends early when everybody who is still there has answered. After each question a quick model writes what Watt says about it from `ReportOf`. When a line or a voice doesn't come in time, the show goes on without it.

What people type reaches the models only between « and », names included, and `Rules.Clean` takes those two marks out of everything typed, so nobody can close the quote. A choice is not typed: it is one of the show's own four, and it is kept exactly as written. The points a judge can give are limited by the rules.

## What is checked

Nothing that a person typed or an AI wrote is shown to the room or said aloud before a check passed. What nobody could check is left out, and the show goes on. `LimelightApp.Checks.cs` has two checks, and `Show/Fitness.cs` decides from their results whether a text is fit:

- A moderation model (`OpenAIOmniModeration`) for sentences. Each kind of finding has its own limit.
- A reader (`Script.Reader`, a quick language model) for short texts that people typed, because a bare name or two words say too little to a moderation model. A typed text needs both.

| What | When | If unfit | If the check can't run |
|---|---|---|---|
| A name | Before joining | Refused, with a message | The person plays as "Player 3" |
| The topic | Before it is on any screen and before a writer sees it | Refused | Refused, try again |
| Each question an AI wrote | With the check of the facts | Dropped | Dropped |
| Bluffs and answers in words | When the time is up, before anybody sees them | Left out, no points for it | Left out; words get the same 500 points as when the judge fails |
| The judge's comments | Before the answers are shown | All comments are left out | The same |
| Each line of the host | Before it is said | Not said | Not said |

An answer of the moderation model that names no kind of finding, or has a score that is no number, has checked nothing (`Fitness.IsFit` gives null): it is tried again and then counts as a check that could not run. A kept name was checked when it was kept, so it isn't checked again. Choices are the show's own, and of a guess only the number is shown and told to the host. A person whose answer was left out reads why on their own phone. The checks add about a second before the bluffs are shown and half a second before each of the host's lines.

## Limits

`Show/Allowance.cs` gives one person 12 shows, 20 name checks and 60 written answers a day (UTC). The table `limelight_used` counts them in one statement before the paid call, so two pages can't both get the last one (`Keeper.WhyNotAsync`). A show counts for whoever started it and covers everything in it: the writers, the checks, the host's lines and the voice. Five of the eight questions with one contestant were measured at 0.1 credits, and a whole show with a full room is estimated at 0.2, so one person costs at most about 2.5 credits a day. When the day's shows are used up, the first page says so and offers no topic field and no microphone (listening costs too). Joining a show by its code still works. Somebody out of name checks plays under a name of the show's own and reads that the day's name changes are used up (`Rules.SaidToUnnamed`), and somebody out of written answers still plays choices and numbers.

## What is kept

- `limelight_person`: the name somebody last played under, kept once it passed the check, to fill it in next time. Deleted after 90 days without use (`CleanUpAsync`, every night).
- `limelight_used`: the day's counts. Deleted the night after their day is over.
- `limelight_forgotten`: a hash of the user id and the time of a deletion, kept for a day.
- Nothing else. A show, its answers and the voice are never stored.

Before names were checked, each room kept them in a per-user value of the platform (`_name`, which the code no longer has). Those rows are deleted with the person's data, and the nightly clean-up deletes the ones older than 90 days.

`Keeping/Keeper.cs` has the rules for what is kept and counted, and `LimelightApp.Store.cs` the SQL.

"About and your data" is on the first page, under the name field and in the lobby, for guests too. It says where the words go and has "Delete my data". That and the deletion of an account (`EraseUserDataAsync`) share `ForgetEverywhereAsync`: it writes the mark, deletes the kept name and the old rows, and takes the person out of the show of that room with what they wrote (`Rules.Leave`). `SomebodyForgotten` tells every other room, because the first page and an account's deletion run in an instance without a show, and each room takes the person out of its own show. A room that was cut off and may have missed the message reads the marks of its contestants (`ForgetMissedAsync`). The day's counts stay, or deleting would lift the limit. A name that was being checked when its person deleted their data, in whichever room, is not kept and doesn't join: the statement that keeps a name looks for the mark, and the mark is read once more after it (`Keeper.KeepNameAsync`).

The models: GPT-6.3 Astra writes, Gemini 3.8 Flash checks facts, reads typed texts and judges, Grok 4.20 writes the host's lines, Gemini 3.8 Flash Lite TTS speaks them, and OpenAI's moderation model checks. None trains on what it gets (`ikon model list` shows each model's terms; read them before changing one). The log has counts and a random mark for the room (`RoomTag`), never a code, a name, a topic or an answer. Of an error it has only the type, because an error's message can quote what a model was sent.

The topic travels to the new room in the address, so it stays in the host's browser history.

## The wall

`frontend-node/src/lib/limelight` draws the wall. `picture.ts` draws the face, the words and the frame with one pixel for each bulb, and `wall.ts` turns each pixel into a bulb that heats up at once and cools slowly. The frame around the wall is the clock: its bulbs go out one by one.
