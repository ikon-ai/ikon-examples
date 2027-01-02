# Blackout

> How the Blackout app works today. Read it before changing what a lock may be, what a clue may say, what the voice may say, where a photo goes, or what is kept.

An escape room made of the room you are sitting in. The lights "go out", an AI has looked at a few photos of the real room and said which things are in it, and the rules hide a chain of four locks on those things. People walk about, point the phone's camera at things and solve their way out against a clock, while a voice on the intercom teases and gives hints. Friends in the same room join on their phones, and each phone holds different clues.

## Pages and tables

The page without a room is for one person: each person has a table of their own, and one instance serves up to 24 pages. In an address with `?room=` everybody shares one table, up to 24 pages. The next page lands in another instance, with a table of its own, and is not told so: the dialog with the room's link says how many phones a room holds. A room's name is 6 to 40 lower-case letters and digits (`Stored.MayBeRoom`); any other value gets the page for one. "Play with friends" opens a room with a new name and shows its link and a code to scan.

- A table (`Table.cs`) is in the lobby, has a room being looked at, has a room whose things are found, or has a game that is on or over.
- Two pages of one person are at the same table, and a page that reloads finds its game as it left it.
- When the last page leaves a table, its clock goes on. After 40 seconds without anybody the table is cleared, so whoever comes next finds nothing of the last room or game.
- Nobody has a name. A page shows only how many are "in the dark".

## The room

**The sample room** (`Sample` in `Rules/Things.cs`) has nine things, which the page draws: a lamp, a bookshelf, a mug, a plant, a clock, an armchair, a window, a guitar and a radio. It needs no camera and no AI. A person picks a thing by tapping it in the picture or in the list, and then presses Scan.

**A person's own room** starts with up to three photos, taken with the camera on the page or chosen from the device. A language model looks at them and fills in a form (`Script.SeenRoom`): up to nine things, each a kind from a fixed list of 70 (`Kind`), with at most two words about it ("green", "tall wooden") and what can be seen of it: its main colour and what it is mostly made of, each from a short fixed list, its size in four steps, whether it stands on the floor, whether it is on a wall, whether it is made to give light, to store things, and whether it is soft, and where it is in which photo. The model is told to answer "unsure" whenever somebody standing in the room might see it differently. A look takes 13 to 18 seconds. `Rooms.From` makes the list of things: one of each kind, nine at most, and the words only when they are one or two short words of plain lower-case letters and not the kind's own name. A safety model then has to pass all the names, or every thing goes by its kind alone. A game needs at least five things. With fewer, or when the look fails, the person is told why and is back at the photo screen with the same photos, which the page keeps until a room has come of them. When the things are found, "Lights out" starts the game, and "Other photos" drops them and opens the photo screen again on that page.

During a game in a person's own room, Scan sends one picture from the camera. The model answers with a kind and whether it is sure (`Script.Spotted`). When the model is sure and the kind is in the room, that thing counts as scanned. Any other answer costs no time, and the person is told to try again. A page whose camera can't be opened, or whose looks for the day are used up, taps the thing in the list instead. When a look can't be counted, the person is told to scan again and the camera stays.

## The locks

`Chains.Build` makes the chain from the things and a seed, with no model involved:

1. **The fuse.** One thing, told from the others by clues. Scan it.
2. **The keypad.** Everybody is told which thing it is on. Scanning that thing opens a keypad for three digits from 1 to 9, and the clues are about sums, differences, the largest and the smallest digit, and odd or even digits.
3. **The wiring.** Four things, named to everybody, to be scanned in the one order the clues allow. A wrong one undoes those before it.
4. **The breaker.** One more thing to find, never the one the fuse was on. Scanning it turns the lights on.

A clue about a thing is about what can be seen or known of it:

- one of fifteen traits (`Kinds.Sayings`: it is made to light a room, it is soft, it runs on electricity, it stands on the floor, and so on). Each kind has traits that are true of every such thing and traits it is unsure of, because people could argue (is a rug made to sit on, does a clock run on electricity). In a person's own room the model's look settles some of what the kind leaves open, and never overrules what the kind is sure of;
- its main colour and what it is mostly made of ("It is mostly green", "It is not made of wood");
- that it is bigger or smaller than another named thing, by a whole step of size;
- that it is to the left or right of another named thing, seen from where the photo was taken, when both are in one photo with room between them.

No clue can be argued with: it is only about what is known of the answer, and it only rules out a thing of which the opposite is known. A thing that nobody is sure of (a lamp of two materials, a rug that overlaps the sofa in the photo) stays in, whatever the clue says, until another clue rules it out for certain. A clue that is true of one thing only comes after those that leave something to put together. Only when nothing to see tells the things apart is a clue about the letters of a thing's name on the list, and as the very last resort a clue says which thing it is not. When a lock can do without a clue, a letter clue goes before a clue about sight. In the sample room every trait of every thing is known, and no lock needs letters. Its things have no colour, material, size or place, so its clues are only about traits.

Measured on six photos of furnished rooms (three rooms, two renderings of each), with 400 locks to find for each: of 7,151 clues, 7,042 were about sight (98.5%), 109 about letters and none named a thing. 109 of the 2,400 locks had a letter clue, all of them in one bedroom. Two photos of a nearly bare kitchen and bathroom gave three and four things and were refused.

`Proof.Fault` checks every chain before it is played: each lock is about things that are in the room, has two to seven different clues, and has exactly one answer among everything its clues could mean (all things, all 729 codes, all orders), which is the answer the game takes. A chain that fails is not played.

The clues of a lock are dealt to the people at the table (`Game.Deal`). With several people each clue is held by exactly one person, and somebody may hold none when there are more people than clues. Each page says how many clues the others hold. Who holds the most changes from lock to lock. The clues are dealt again when somebody comes or goes. What a hint gave away is on every page.

## The game

`Rules/Game.cs` holds the clock and decides what counts. It has no clock of its own: the app tells it four times a second how much time has passed. The numbers to tune are in `Game.Feel`.

- A game has 8 minutes. A wrong thing or a wrong code costs 20 seconds. Running out of time loses the game, and so can a mistake.
- A hint costs 30 seconds, and each lock has two. It comes from the rules: for a thing to find, which thing it is not; for the keypad, the first and then the last digit; for the wiring, which thing comes next. No hint is given when it would cost more time than is left.
- The things whose lock is open stay marked on every page.
- When the game is over, anybody at the table may start it again in the same room, with new locks, or go back to the first screen, which drops the room's things. While a game is on, only the person who put the lights out can give up for everybody. Somebody who is alone at the table can always give up.

Measured with 300 games each and fixed seeds (`FairnessTests`, with the computer players in `Stands.cs`): somebody careful, who reads every clue and needs 14 seconds for a scan and 25 to think, always gets out, with 257 seconds left on average. A careless beginner, who takes in 60% of the clues, guesses among what still fits and reads everything only after two mistakes at a lock, gets out of the sample room 291 times of 300, with 3.9 mistakes on average. Somebody who reads nothing and tries everything in turn gets out once in 300.

Every scan, tap, code and hint carries the place in the game that its page showed (`Rules/Moment.cs`: the game, the lock, the wires done, whether the keypad is open). A scan or a tap only counts if the table is still exactly there, and a code or a hint if the same lock is still open. So when two people press for the same lock, the second press is not judged against the next one. A camera scan that is too late says so before a model is asked, and again when the model's answer comes after the game has moved on. A game ends once, whatever ends it, and the pages get the states of a table in the order in which they came about. The list of a room's things is dropped if the table was cleared while the model looked.

## The voice

The voice on the intercom says a ready line (`Rules/Intercom.cs`) at each moment of the game: lights out, right, wrong, the keypad found, a lock open, a hint, a minute left, out, time up, somebody new.

Holding the button to talk, or typing, sends what was said to a language model with the facts of the game (`Intercom.Facts`): the things in the room, the lock, its clues, the time. The model is never given an answer, and of the clues only those that the person who talks holds, because it answers aloud to everybody. It fills in a form (`Script.Reply`): a line to say, and whether the person asked for help. If they did, the rules give a hint, which costs the time a hint costs. A line that a model wrote is said only if `Intercom.MayBeSaid` allows it and a safety model passes it. The line must be short, one line, without a digit and without anything about how it is made. It must not have, as a whole word, the name of the kind of a thing that is the answer to the open lock, or a number from one to nine while the keypad lock is open. The clock is the exception: the voice talks about the running clock all the time, so "clock" is allowed even when the clock is the answer. A line that fails, is not written and checked within six seconds, or cannot be checked is replaced by a ready one. A line whose sound is ready only after the voice has said something else is not played. An answer of the safety model without any score counts as not checked. The voice answers one person at a time.

## Photos and privacy

A photo of a room can show people, so:

- A photo or the picture of a scan goes from the page to this app's server and from there to the model, and nowhere else. No page, not even the one it came from, gets it back. The page keeps the photos until the look has given a room. Until "Look at this photo" (or "Look at these 2 photos") is pressed, photos are only in the browser.
- The server reads a picture's size from the start of its file and refuses one that is under 120 or over 2,560 pixels on a side (`Rules/Picture.cs`), so nothing huge is ever decoded. It then decodes the picture, makes it smaller and encodes it again, which also drops whatever the camera wrote into the file. It holds a picture in memory for as long as the model takes, and photos that wait for a look longer than two minutes are dropped. Nothing is ever written to a file, a database or the log.
- The model is told to list no person, animal, face, screen content or writing, and answers with a form: a kind from the list, properties from short fixed lists, where the thing is in the photo, and at most two plain words about it.

| Service | Gets | Keeps |
|---|---|---|
| Anthropic Claude Haiku on Amazon Bedrock, in the EU or the United States (`pass.Regions`) | the photos of a room, the picture of each scan, and what people say or type to the voice, as text | nothing, and trains on nothing |
| OpenAI moderation | the names of a room's things, and each line a model wrote for the voice | nothing |
| Deepgram Nova-3 | the voice of somebody who holds the button to talk | neither sound nor words, and trains on nothing |
| Azure Speech, in the EU | every line the voice says | nothing, and trains on nothing |

The photo screen says where photos go, and the settings say all of it in plain words. The app's log has neither what people said nor the name of a room, and of a failure only the name of its type.

## What others see

In a room, the others see the names of the things (kinds from the list and checked words), the voice's lines (ready, or checked), and what a scan did. Nothing a person says or types is shown to anybody or kept.

## What is kept

- One row for each time a person got out (`blackout_escape`): when, the seconds left, whether it was their own room, how many played and how many mistakes. Nothing about the room. A row is saved for everybody who was at the table when the game began or came while it was on, and who still has a page at the table when it is won (`Rules/Crew.cs`). The first screen shows a person how often they got out and their best time.
- How much each person has used in a day of what costs money (`blackout_used`). A day's rows are deleted two nights later.

"Delete my data" in the settings, for guests too, deletes the person's escapes. It is the same code that runs when an account is erased (`EraseUserDataAsync`). `Rules/Keeping.cs` refuses to write anything about a person that began before they deleted, such as the escape of a game that was still on, and a deletion leaves a mark in the database for a day (`blackout_forgotten`: a hash of the user id and the time) that the statement saving an escape checks, so an instance that never heard of the deletion writes nothing either. Every night the app deletes the escapes of people who have not opened the app for 90 days. When an escape cannot be saved for one of the people after three attempts, the result screen of everybody at the table says that it could not be saved for everybody.

The game runs without the database: then there is no record, and nothing with a daily limit is used. Only a ready line that has no sound file yet is still spoken, once.

## What a day may cost

For each person and UTC day (`Rules/DailyLimit.cs`): 10 rooms looked at, 300 scans, 100 presses of the button to talk of at most 15 seconds each, 200 answers that a model writes (each with its safety check), and 300 lines spoken for one game only. Each is counted in the database in one statement, whose result decides whether the person gets it. When the count cannot be saved, the paid service is not used, and the person is told that it is not ready, not that the day is used up. Each kind has its own two messages. When answers or spoken lines are used up or can't be counted, the voice uses a ready line or the line is only shown, and the person who asked is told why. A press to talk is counted when the button goes down; the app collects its sound itself (`BlackoutApp.Talk.cs`, `Rules/Press.cs`), cuts it off at 15 seconds, and sends it to the recognizer only after the button is let go and the count has allowed it. A press shorter than 0.3 seconds is counted and not sent. "Delete my data" keeps this count, or deleting would start the day's limits again. With a limit used up, the sample room, tapping things in the list, the hints and the ready lines still work.

The voice's ready lines are kept as sound files (`voices/` in the app's private files), so each is paid for once. A hint and a line that a model wrote are made for one game and not kept.

## The picture

`frontend-node/src/lib/blackout` draws the whole stage as one custom component (`room-view.tsx`): the room (the camera's picture, or the sample room as flat shapes in `sample-room.tsx`), the dark over it with a hole for the torch, the glowing marks, the clock, the lock with this page's clues, the keypad and the result. The torch follows the finger or the thing that is picked; over the camera it stays in the middle. The page only draws and asks: every scan, code and hint is decided on the server. All sounds except the voice are made in the browser (`sounds.ts`). C# draws the buttons in the corner, the button to talk and the dialogs (`BlackoutApp.View.cs`).

Measured in a local run: 60 frames a second at 1440x900 and at 390x844, in the lobby and in a game.

The colours are in `branding/brand.md`, in `blackout.css`, in `sample-room.tsx`, in the theme in `BlackoutApp.cs` and in `BlackoutApp.View.cs`, and they must match.
