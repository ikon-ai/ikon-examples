# Chalk

> How the Chalk app works today. Read it before changing how speech and drawing keep together, what the AI may put on the board, or how a goal is checked.

Somebody asks a question, and a teacher explains it by talking while drawing on a board. The drawing is a model that can be moved. The teacher asks for something that is answered by moving it, and the app checks the answer.

## The board

Each board is an instance of its own, chosen by `?room=`. A page without a room goes to a new board. Everyone on a board sees the same lesson, each other's hands and each other's chalk. `?wall=1` is the big-screen view: a large drawing, a QR code to join with and no controls. `?lesson=` opens a kept lesson, which waits for a press, because a browser plays no sound before that.

## A lesson

A `Lesson` is a few steps. Each step has the words the teacher says, sometimes a new drawing, and sometimes a task for the learner, with a goal, a hint and words of praise. The words carry marks: `[beam]` draws the part called beam, `[sun=20]` moves a number, and `{air}` is a number the code works out, so the AI never does arithmetic aloud.

A `Scene` is one kind of drawing, its numbers and the formulas that follow from them. `Lessons/Blocks.cs` lists the kinds that are ready: balance, forces, orbit, circuit, wave, particles, light, graph, number line, fraction, triangle, circle and timeline. The `sketch` kind is for everything else: the AI writes lines, shapes and small pictures whose places are formulas.

The AI writes no program code. A formula is read by `Lessons/Formula.cs` on the server and `formula.ts` in the browser, which know numbers and a fixed list of functions and nothing else. `Scene.Read` works a drawing out at the ends of every number before anyone sees it, and refuses one that is broken, off the board, or given a number it has no room for. The AI then gets the reason and one chance to mend it.

## Speech and hand together

`ChalkApp.Voice.cs` makes the voice of a step and then has a speech recognizer say when each word was spoken. `Lessons/Timing.cs` matches those times to the words of the script and gives each mark its moment. One `ChalkPlay` message takes the words, the times and the marks to every browser before the voice starts.

The browser times the drawing by the sound it is playing, not by when the message arrived. `VoiceClock.cs` sends the place in the sound along with the sound itself. When there is no sound to follow, the browser uses its own clock, so a lesson goes on in silence with its words written out.

## Asking

`Ask` in `ChalkApp.Teacher.cs` starts two AI calls. A quick one gives a sentence and two or three pictures, which the teacher says and draws within a few seconds. The other writes the lesson, and each step is used as soon as it is written.

Nothing is taught before it has been checked. While the voices of a step are being made, a quick third call reads its sentences and names those that say something false about the world. A moderation model reads the same words at the same time. `Lessons/Facts.cs` decides what is left:

- A false sentence is put right. When the correction has other marks, the marks of the old sentence come before the new words. When nobody could put it right, the sentence is left out, but the hand still draws what belongs to it.
- When the first checker is late or fails, another company's model is asked too. When nobody could check a step, the teacher says nothing but the goal, which the app has worked out itself. A step without a goal is then left out.
- What isn't fit for everybody is left out, and so is what nobody could check for that.

The opening, the answers, the sentence about what is simplified and the one for some days later go through the same check. The question is shown on the board after it has been checked too. A check takes 2 to 3 seconds and the voices of the same step about 2, so it adds half a second or less to the first words of a lesson, 0.7 to an answer, and nothing that is heard to the steps after that. A step that is corrected gets a new voice.

A question during a lesson stops the teacher, who answers on the same drawing and goes on from the same step. A ring drawn with chalk names the parts inside it, and "What's this?" asks about those. A question about something else begins a new lesson.

## Goals

A goal is a comparison of numbers in the drawing, such as `tilt == 0`. `Lessons/Goal.cs` checks it on the server when somebody lets go. A goal that is true from the start, or that no position reaches, is left out before the lesson is taught. The start is where the goal before it left the drawing (`Steps.After`). The same search finds the smallest move that reaches the goal, which "Show me" plays.

## What is kept

A lesson is kept for the person who asked for it, in the table `chalk_lesson`. Its link opens it for anybody, and "Keep" puts it on their shelf too. Its voices are kept as files, after the words have been checked, so opening it again needs no AI. The teacher asks for one thing from it again 2 days after the lesson, then 7 days after that, and then 30 days later. The shelf, the list of lessons on the first page, shows the lessons that are due first.

The three lessons in `private/ready` come with the app, with their voices. After changing the words of one, delete its `.mp3` and `.json` files and play the lesson once. The app then keeps new ones as cloud files, which `ikon file download` fetches. Turn the `.wav` files into `.mp3` and put them there.

`Lessons/Library.cs` keeps and forgets the lessons:

- Whoever asked for a lesson can delete it. It then goes from every shelf, and its link stops working. Anybody else only takes it off their own shelf.
- "Delete my data", on the first page, is there for guests too. It does the same to all lessons a person has asked for and clears their shelf, with the same code as `EraseUserDataAsync`. Only today's count of questions stays, or deleting would lift the limit.
- A lesson can still be on its way, or open on a board, while its author deletes it on another page. So a deletion leaves a mark for a week, in the table `chalk_gone`, and whoever keeps a lesson or a voice looks for marks afterwards.
- Every Monday lessons that nobody has opened for 90 days are deleted, and so are voices without a lesson.
- The log has ids and counts, never a question or a sentence of a lesson.

## Limits

`Lessons/Allowance.cs` lets one person have 20 new lessons and 60 questions during lessons a day, on all boards together. Opening a kept lesson costs nothing and isn't counted. A lesson costs about 0.17 dollars and an answer about 0.06, so a person can cost about 7 dollars a day.

What people ask goes only to models whose companies don't train on it. The voice gets the teacher's words, never the learner's, and its company doesn't say whether it trains on them. `ikon model list` shows each model's terms, so read them before you change one.

## Remixing

- `private/teacher.md` is how the teacher teaches, `private/opening.md` how a lesson opens.
- A new kind of drawing is one entry in `Lessons/Blocks.cs` and one file in `frontend-node/src/lib/chalk/blocks/`.
- A new small picture is one entry in `pictures.ts` and its name in `Scene.Pictures`.
- `ChalkApp.cs` has the colours, `ChalkApp.Voice.cs` the voice.
