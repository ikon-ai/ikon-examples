# Good Form

> How the Good Form app works today. Read it before changing what counts as a rep, what a fault is, what the coach says, what a model may word, or what is kept.

Somebody props up a phone or a laptop, steps back and does squats, lunges, push-ups, a plank or overhead reaches. The page draws their body as joints over the camera's picture, with the angles that matter, counts the reps and says one thing to change at a time. After the set it replays the best and the worst rep as joints only, says what changed as they tired, and names one thing to practise. Good Form is not medical advice, and the page says so before the first set by camera.

## Pages

One instance serves up to 24 pages, and up to 50 instances run side by side. Each page has a session of its own (`Session.cs`), and pages share nothing but the database. A session is gone when its page closes: a reload starts on the first screen, and a set that was going on is not saved.

A page is in one of four stages:

- **home**: a sample set plays over and over, without a voice. The person picks a movement, starts the camera or watches a sample set to its end.
- **set**: a set runs, by camera or as a sample.
- **review**: a finished set. `?set=` opens a set somebody shared here.
- **history**: the person's saved sets.

Every session has a number that counts up whenever the page moves on. Every press from the page, every frame of joints and every answer of a model carries the number it was made for, and one made for an earlier number is dropped (`Press` in `Rules/Page.cs`). "Use my camera" carries the number of the screen it was pressed on, however long the camera takes to open: if the page has moved on by then, the camera is closed and no set starts (`camera-start.ts`). The number stays the same only when the first screen plays its sample again, so that a press made a moment before is still accepted.

## The camera and the joints

`body/eyes.ts` opens the camera and hands its pictures to a worker in the page, where MediaPipe's pose model finds the body. The picture is shown on the page as a mirror and goes nowhere else. The video element and the box around it carry `data-ikon-capture-exclude`, so the screenshot the platform takes for a feedback report leaves the picture out; that screenshot (`view-capture.ts` in the SDK) is the only platform code that reads a page's video elements. The platform's own camera functions open a stream of their own and run only when an app's server calls them, which this app never does. Of the model's 33 points the page keeps 17 (`body/joints.ts`, `Rules/Body.cs`): nose, shoulders, elbows, wrists, hips, knees, ankles, heels and toes.

About 15 times a second, and never more than 22, the page sends the joints to the server (`schema/JointFrame.tp`): three numbers in millimetres for each, measured from the middle of the hips, and how sure the model is that each is seen. The server judges each frame and answers with what the page draws (`schema/FormState.tp`): the count, how far into the rep the body is, the angles, and the faults happening right now. It takes at most 45 frames a second from a page. A picture in which the tracker finds nobody is sent too, with no joint seen, because the rules learn only from frames that somebody has left.

The camera is on only for a set, and for at most six seconds before one: if the server refuses the set (the notice could not be saved), drops the press or does not answer, the page turns the camera off and says so. A set also ends when the page goes out of view.

The model and its program are part of the app and load only when somebody presses "Use my camera". **`@mediapipe/tasks-vision` stays at 0.10.35.** Versions from 1.0 send usage reports to Google, which breaks what the app says about the camera.

## The rules

Everything that decides is in `Rules/`, reads no clock and no random source, and is run by the tests. The page's own code has no tests: `camera-start.ts` holds its one decision as a function without side effects.

`Rules/Engine.cs` takes one frame at a time. It smooths the joints over about 80 ms, learns which way is up from somebody standing tall between reps (so a camera tipped back changes nothing), and follows how far into the movement the body is, in degrees of travel:

- Reps count once the body has been in sight for half a second and is at rest.
- A rep begins when the travel passes `Begin` and ends when it is back under `Back`. It counts if its farthest point reached `Counts`. Below `Clean` it counts and has the fault "too shallow".
- A try that did not reach `Counts` is not a rep, and the person is told.
- A body out of sight for a second loses the rep that was going on, and the person is told then, not when they come back. A rep that is still going on when the set ends is lost too.
- A plank is timed while the body is in position, and judged in pieces of five seconds. A last piece under 2.5 seconds is not judged; its seconds still count. The coach says the whole seconds held so far after each piece, so a last piece of three seconds after five is "eight seconds".

`Rules/Movements.cs` holds each movement: how travel is measured, the four depths, the angles the page shows, and the checks. This is the place to tune.

| Movement | Travel | Faults |
| --- | --- | --- |
| Squat | knee bend | knees in, chest dropping, too shallow |
| Lunge | knee bend, both legs | front knee in, knee past toes, leaning forward, too shallow |
| Push-up | elbow bend | hips sagging, hips high, elbows flaring, too shallow |
| Plank | none, it is timed | hips sagging, hips high |
| Overhead reach | arm lift | back arching, elbows bent, arms uneven, short reach |

A check has a limit, from which it is a fault, and a higher value, at which the fault costs its full weight. A check is measured over the deepest part of a rep or over the whole of it.

A single camera knows least about depth. So what happens across the body (knees in, elbows flaring) is judged only when the person is at least 30 degrees away from side-on, and what happens forward and back (leaning, sagging, knee past toes, back arching) only when they are at least 30 degrees away from facing the camera. With one side of the body hidden they are taken to be side-on. What could not be judged in any rep is listed in the review as not judged, never as fine. Standing half turned has everything judged.

Two things come from recordings of the pose model and not from anatomy:

- The model bends a deep knee or elbow about 15 degrees less than the picture shows. The depths are set for what the model reports.
- Its foot points read flat feet as lifted, so heels are not judged at all.

A rep starts at 100 points. A fault costs half its weight for being there and the rest by how bad it is; knees in, sagging hips and an arching back weigh most. The first fault of a rep is the costliest one, and among equals the one the movement lists first.

## The review

`Rules/Review.cs` makes a finished set into numbers:

- the score, which is the mean of the reps;
- the best rep (highest score, the earliest of equals) and the worst (lowest, the latest of equals);
- the fault that cost the most over the whole set, which decides the one thing to practise (`Lines.Drill`);
- what changed between the first third of the reps and the last third: a fault that came in, at least 6 degrees less depth, at least a quarter and 0.4 seconds slower or faster, at least 8 points less. With fewer than four reps nothing is compared.

The page replays the best and the worst rep side by side, drawn from their joints with the angles the rules measured. There is no video to replay.

## The coach

`Rules/Coach.cs` chooses what is said after each rep: the costliest fault, or the count. Somebody who was just told gets one rep to work on it before hearing it again, unless the fault is bad. A clean rep after a correction is praised. The coach also tells the person about every try that did not count and every rep lost from sight.

`Rules/Lines.cs` has ready lines for all of it, so the coach works without any model.

For a set by camera a model also words lines (`GoodFormApp.Coach.cs`). It is given the list of faults the rules can find and what the rules found in the person's last three sets of the movement, and it writes a greeting and other ways to ask for each change. After the set the model is given the review as text and writes three short texts: how the set went, what changed and what to practise. The model finds no faults itself. With fewer than four reps there is nothing to compare, and the model is told to say only that. `Lines.Checked` refuses a line that is too long, holds markup or a link, uses a word of medicine, or holds a number that is not in the review, in digits or in words up to 999 ("twelve", "twenty-one"; a lone "one" is not read as a number, and ordinals are not checked). A safety model then reads the lines, and an answer without a verdict counts as not checked. Lines that are refused or that nobody could check are not used: the ready lines are. The model's lines for a set that has ended by the time they arrive are dropped.

The voice (`GoodFormApp.Voice.cs`) says a line unless it is turned off. A count is not spoken while a correction is still being said; it is on the page all the same. A sound is played only in the set its line belongs to, and only if nothing else was to be heard since (`Telling` in `Rules/Page.cs`). The first screen has no voice.

Only the app's own lines, which are the same for everybody, are kept as sound: in memory and as files under `ready-lines/`. Whether a line is the app's own is decided by where it came from (`Lines.Choose`), never by its text. A line a model wrote, such as a greeting built on the person's last sets, is made into sound each time, counted for the person's day and kept nowhere. Files under `voices/`, which builds before this rule wrote, are not read; delete that folder from the app's files.

A sample set and a set opened from somebody's link show only what the rules found, in the app's own words. The model's words are shown to the person whose set it is.

Where things go: the rules' findings, as text, to Google's language model, which does not train on them, keeps every request for up to a day in its prompt cache and keeps a request for up to 90 days when its abuse filter flags it; the lines to OpenAI's moderation model and to Azure's voice, which keep nothing. About says so.

## Sample sets

`Rules/Figure.cs` draws a body of sticks from joint angles: the limbs keep their lengths and the feet stay on the floor, it jitters as a tracker does, and nothing else about it is real. `Rules/Samples.cs` has a clean and a tiring set of each movement. A sample goes through the same path as the camera: the page plays its frames, sends them to the server and draws what comes back. The page labels it as a drawn figure. A sample set is never saved and uses no model.

## What is kept

`GoodFormApp.Store.cs` has four tables:

- `goodform_set`: a finished set by camera with at least one rep: its numbers, the joints of its best and its worst rep, and the coach's words once they were checked, also when the set is saved on a later try. The 30 newest of a person are kept, and the page says when an older one was removed. Only its owner can open it, until they share it. "Stop sharing" and deleting one set hold from the next time the set is opened, in every instance: a page that already shows the set goes on showing it until it is closed. Only "Delete my data" takes a set off the pages that are open.
- `goodform_person`: when the notice was read, whether the voice is off, and when the person last came.
- `goodform_used`: what the person used today of what costs money.
- `goodform_deleted`: when somebody last deleted their data, under a SHA-256 hash of their id (`Ids.Mark`) and never the id itself, kept for two days. The message to the other instances carries the same hash.

No picture is ever kept or sent. Nothing a person does is written to the log but user ids and the kinds of errors. A set's id opens its shared page, so the log has only a short hash of it (`Ids.Short`).

A set nobody has looked at for 90 days is deleted in the night. Opening the list of saved sets counts as looking at all of them. The settings of a person who has not come for 90 days are deleted too. The sound files of the ready lines hold no person's data and are not deleted.

Somebody who has not signed in is a user of their own in their browser. "Your sets" tells them so, and offers sign-in: if the browser's data is cleared, nobody can open or delete those sets, and they go after 90 days. A guest's sets are not moved to the account they sign in to.

A set that could not be saved says so in its review and has a button to try again.

## Deleting

"Delete my data" in About deletes the person's sets and settings, for guests too. It is the same code that runs when an account is erased (`EraseUserDataAsync`). A save and a deletion of one person never run at the same time, in whichever instance, and a set begun before the deletion is refused by the save itself, so nothing comes back. The other instances are told, and take the person's reviews and anybody's view of their shared sets off the open pages. An instance that missed the message looks the deletions up. The day's counts stay, because deleting them would give a new day, and About and the question before deleting say so.

## Limits

For each person and UTC day (`Rules/Allowance.cs`): 30 sets with the model's wording, counted when the set begins, and 240 spoken lines of the model. Beyond that the set runs the same with the ready lines, and the page says why. A set ends by itself (`Ending` in `Rules/Page.cs`) after 100 reps or ten minutes, whatever was counted. A set by camera also ends after eight seconds in sight and at rest once there is a rep, after 30 seconds with nobody in sight or in position, and after two minutes in which nothing was counted. With nothing to review the page goes back to the first screen and says why. These rules run when a frame arrives, so the page ends the set itself when it goes out of view and frames stop.

## The page

`frontend-node/src/lib/goodform` draws with a 2D canvas: `draw.ts` the body, the angles and the paper, `play.ts` a running set and the replays, `studio-view.tsx` everything around them. `window.goodform.stats()` gives the frames drawn in the last second, the camera pictures the tracker read in it and the milliseconds each took, and the time from sending a frame to the rules' answer.

## Not tried

The rules have been run on the drawn figure and on two recordings of the pose model watching generated films, both seen from the side: squats and push-ups. Nobody has stood in front of a camera with it. Lunges, planks and reaches, every view but side-on, and every fault on a real body are untried, and their limits are estimates.
