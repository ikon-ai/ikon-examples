# Airhands

> How the Airhands app works today. Read it before changing what hands may do to the glass, how a gesture is read, what the AI may choose, or what is kept.

People hold their bare hands up to the camera and shape a lump of soft glass that floats in front of them: a pinch pulls, a palm dents, two hands stretch, squash and twist, a chop cuts. Friends who open the link shape the same lump at the same time. Saying what it is gives it colour, a name and a few small parts. A finished piece goes on a shelf and can be shared by a link.

## Rooms

The page without a room is for shaping alone: every window has a workshop of its own (`Rules/Studio.cs`), and an instance serves twelve windows. When it is full, the next visitor gets another instance, up to fifty of them. "Invite" moves to an address with `?room=`, where everybody shares one instance, one workshop and one lump. `?piece=` opens a finished piece on its turntable. There is no list of rooms or of pieces anywhere, so nothing from a room can turn up in one.

Up to eight people shape in a workshop. Whoever comes after that watches: their hands are not read and the page says so. A room holds twelve pages, and a thirteenth would open a second workshop under the same address.

The limit of twelve is measured: one settling of a lump takes the server about 5 ms, thirty times a second while somebody shapes it, which is about 15% of the instance's one processor for each person who is shaping at that moment. When a beat takes too long the glass settles half as fast, so twelve people shaping at once still fit. People have no names: each is called by the colour of their gloves (`Words.cs`).

## One set of rules for the glass

`frontend-node/src/lib/airhands/rules/lump.js` is the glass. The browser shapes with it, and the server runs the same file (`Rules/Lump.cs`, through Jint) to decide where the glass is. The file reads no clock and no random source, and imports nothing.

A lump is 141 grains. Grains never overlap and close the gaps between them, which is what keeps the amount of glass: the grains are always as many, no two lie closer than four fifths of their rest, and each has another within reach. As it is drawn, a lump that is drawn out looks up to about a fifth larger, because it has more skin. A new lump is a ball at rest whose grains are written down at the end of `lump.js`. Six tools move grains:

- **grab, move, end**: the grains in the fingers are where the fingers are in the same tick, and the glass around them goes along less and less the farther away it is. Two holds stretch, squash and twist.
- **push**: a ball shoves aside what it meets. A palm is a ball larger than itself that lies behind it, so the glass dents ahead of it.
- **cut**: parts a piece along a plane into two. It is refused when a part would have fewer than ten grains, or when there are two pieces already.
- **turn**: spins everything about the upright axis.

After the tools the glass settles: a sharp tip sinks into a round one, two pieces that nearly touch run together, and a bit of fewer than ten grains flies back to the lump, so it can't be torn into dust. Nobody holds glass that is out of their reach, whatever their browser claims, and no tool travels farther than `REACH` in a tick.

A browser shapes its own copy at once and sends its tools thirty times a second, each message with a number (`HandsInput`). The server only puts them in a line when they arrive, so the connection never waits for the glass. Thirty times a second it shapes its lump with what is in the line and lets it settle. About fifteen times a second it tells everybody at the lump where the grains and the others' hands are, and each page the last of its numbers that has been dealt with, refused ones included (`LumpState`, `Rules/Inbox.cs`). A browser leaves alone what its own hands have just moved and follows the server for the rest. While the server has not reached the last number the page sent, the page follows only what others are shaping (`play.ts`, `follow`). The server takes at most 45 messages a second from one page and keeps at most 100 of them waiting. A workshop whose beat fails does not stop the others (`AirhandsApp.Shape.cs`).

## Hands

`hands/eyes.ts` opens the camera and passes its pictures to a worker in the page, where MediaPipe finds 21 points for each of two hands. `rules/gestures.js` reads a pinch, a fist, an open hand and a hand seen from its edge from the points, with one limit for when each begins and another for when it ends, so that the reading doesn't flicker. The file knows nothing about cameras. `handTools` in `lump.js` turns a hand into tools: a pinch or a fist grabs the glass under it, or turns the lump when it closes on air; an open hand pushes; a fast hand on edge cuts. A hand that is closing to pinch pushes nothing, so that it reaches the glass without denting it.

A hand is never shown as video. It is drawn as a glove in the person's colour (`scene/gloves.ts`), smaller than the hand in the picture, so that two fit beside the lump.

A mouse or a finger plays a hand (`play.ts`): Pull drags the glass or, beside it, turns it; Press pushes in where it is held; Cut cuts along a stroke; two fingers are two holds.

`rules/puppet.js` makes the points of made-up hands. The first screen's two hands are its film `demo`, the tests play its films to the rules, and `window.airhands.play('pull')` on the page plays one through everything up to the server. `window.airhands.stats()` gives the frame rate and the time from a camera picture to the glass drawn where the hand in it is.

The model and its program are part of the app and load only when somebody presses "Use my hands". **`@mediapipe/tasks-vision` stays at 0.10.35.** Versions from 1.0 send usage reports to Google, which breaks what the app says about the camera.

## Talking to the glass

What somebody says or types goes to a language model as a wish (`AirhandsApp.Talk.cs`, `Drafts.cs`), together with a few words about the form and the finish the lump has. The model fills in a `GlazeDraft`: two colours, a pattern, a surface, a name, up to six small parts and where each goes, a remark, and whether the person called it finished or asked for a new lump. `FinishRules.Check` brings all of it within what the browser can draw, and `FinishRules.Place` sets each part on the grain that sticks out farthest on its side, so a part stays where it is when the lump is shaped on. A finish holds no positions of glass: the form is only ever the work of hands.

To add a kind of part, add its name to `DetailKind` and to `finish.ts`, and its shape to `shapeOf` in `scene/glass.ts`.

A wish is about the lump that is on the bench when it is made. The bench counts its lumps (`Studio.BenchNo`), and a colouring, a "fire it" or a "start again" that comes back after somebody put another lump there is dropped, with a line to the person who asked.

Wick, the pilot flame, says the remark. Its ready lines are in `Wick.cs`. Its voice is a light one that speaks a little fast (`Voice.cs`), and can be turned off.

Where the words go: typed and spoken wishes to Google's language model, which doesn't train on them and keeps a request for up to 90 days only when its abuse filter flags it; speech to a recognizer that keeps nothing (`Ears` in `AirhandsApp.View.cs`); Wick's lines to Azure's voice, which keeps nothing. About says the first of these.

## The challenge

"Challenge" gives everybody who is there a lump of their own and a minute to make the same thing (`Rules/Round.cs`). Then the server draws each lump from the front as a small picture of characters (`Shape.Picture`), and a model says what each looks like and which guess is the funniest. It can only choose a lump that has a guess, and nobody wins alone. A lump from a challenge can be kept.

## What is kept

Pieces that somebody keeps: the grains, the finish and whose it is, under the id in its link (`AirhandsApp.Store.cs`). A shelf holds 16. What people say is not kept, and neither it nor a piece's name goes into the log. The camera picture never leaves the browser.

## Checks

A name from the model is checked by a safety model and by a second language model before it becomes part of a finish, and a remark or a guess by the safety model (`AirhandsApp.Checks.cs`). What is refused, and what nobody could check, is left out: the piece is "Untitled", Wick says nothing, the lump has no guess.

## Deleting and forgetting

"Delete my data" in About deletes the person's pieces, for guests too. It is the same code that runs when an account is erased (`EraseUserDataAsync`). `Rules/Keeping.cs` keeps a piece that was being saved from being written after the deletion, and all instances of the app hear of a deletion and do the same. Every night the pieces nobody has looked at for 90 days are deleted.

## Limits

For each person and UTC day (`Rules/Allowance.cs`, counted in `airhands_used`): 40 colourings, 12 challenges and 60 presses of the talk button. When the presses are used up the bar has no microphone, and wishes can still be typed. The count is the one thing a deletion leaves for the rest of the day, because deleting it would give a new day.

## The picture

`scene/stage.ts` draws everything with three.js. `scene/mesher.ts` draws a skin around the grains with marching cubes, from a field around the grains (`FIELD_REACH`, `FIELD_LEVEL` in `lump.js`), and only when the glass has moved. `scene/glass.ts` is the glass: it bends the picture of the room behind it, glows where a hand has been, and shows its colours fully once it is cold on the shelf. All shapes are made in code.
