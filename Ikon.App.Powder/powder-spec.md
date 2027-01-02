# Powder

> How the Powder app works today. Read it before changing how a ride is steered, how a race is decided, or what a mountain may be.

People snowboard down a mountain by leaning in front of their camera, alone or with friends on the same slope. An AI makes a new mountain from a sentence.

## Rooms

The page without a room is for riding alone: every window has a mountain of its own (`Hill.cs`), and one instance serves them all. "Ride with friends" moves to an address with `?room=`, where everybody shares one instance and one hill. `?run=` opens a certain mountain, with its best times.

## One set of rules for the snow

`frontend-node/src/lib/powder/rules/slope.js` holds the shape of the slope and how a board rides it. The browser rides with it, and the server runs the same file (`Rules/Snow.cs`, through Jint). A browser never says where its rider is. It sends what the rider did, five bytes for each 60th of a second, and the server rides along with that. The file therefore reads no clock and no random source, and imports nothing.

The server also decides when a race starts, and it refuses more steps than can have been ridden in the time that has passed. A ride whose steps came too slowly counts by the clock, less two seconds for the connection (`Rules/Race.cs`). The browser shows its own time until the server's arrives.

Others see a rider through `SlopeMarks`, about 15 times a second, drawn a quarter of a second late so that they move evenly. A kept ride is the same marks, one for every eight steps, and it comes back as a ghost. A ride keeps the ghosts it began with, also when a faster one arrives on the list meanwhile.

## Steering with the body

`body/eyes.ts` opens the camera and passes its pictures to a worker in the page, where MediaPipe finds 33 points of the body. `rules/steering.js` turns the points into leaning, crouching, jumping and spinning. It knows nothing about cameras, so the tests play made-up bodies to it. The first 1.7 seconds of standing straight and still set what upright means, and after that upright follows the person slowly while they stand. All numbers to tune are in `FEEL`.

The model and its program are part of the app and load only when somebody presses Stand up. **`@mediapipe/tasks-vision` stays at 0.10.35.** Versions from 1.0 send usage reports to Google, which breaks what the app says about the camera.

## Mountains

A mountain is a small record (`Rules/Mountain.cs`). The four ready ones are in `Rules/ReadyMountains.cs` and need no AI. For a new one a language model fills in `MountainDesign.cs`, and what a person wrote reaches it only as a wish. `MountainRules.Check` brings every number and colour within the limits. Then the pilot in `slope.js` rides the mountain on the server, and a mountain it can't ride cleanly is made tamer until it can (`Rules/Proof.cs`). When no mountain comes, the old one stays and the page says so. A mountain that is finished while somebody rides waits, and is offered in the list when they are down (`Rules/MountainChoice.cs`). The mountain's name is checked like a person's, at the same time as the pilot rides. A name that is refused or could not be checked becomes "Mystery Mountain".

## What is kept

Mountains made from a wish, and a person's best ride on each mountain when they ride alone, which is on the public list and others race as a ghost. A ride with friends in a room is never kept. Rides hold only the person's id, and the name is looked up, so a new name or a deletion counts everywhere at once. The camera picture never leaves the browser. What people write or are called never goes into the log.

## Names

Strangers see the names on the list and on the ghosts, so a name is checked before anybody else sees it (`PowderApp.Checks.cs`): by a safety model and by a language model, because the first hardly reacts to a bare name. Until it has passed, the person is "Rider 3". A name in the database that was never checked is checked when it is read for others, and is a number until then.

## Deleting and forgetting

"Delete my data" in About deletes the person's name, rides and mountains. It is the same code that runs when an account is erased (`EraseUserDataAsync`). `Rules/Keeping.cs` is what makes it hold: everything written about a person goes through it, and it refuses whatever began before the deletion, such as a ride that is still going on. All instances of the app hear of a deletion and do the same.

Every night what nobody has used for 90 days is deleted: names, mountains and rides, but the five best on a ready mountain stay, without a name.

## Limits

For each person and UTC day (`Rules/Allowance.cs`, counted in `powder_used`): 30 mountains from a wish and 40 new names. The count is the one thing a deletion leaves for the rest of the day, because deleting it would give a new day.

## The picture

`scene/stage.ts` draws everything with three.js. Boards leave their grooves in a picture seen from above (`tracks.ts`), which the snow reads (`snow.ts`). `picture.ts` adds the rays of the sun, the glow and the colours at the end. A machine that can't keep up gets fewer pixels, and a phone starts with fewer.

To add a kind of tree, add its name to `TreeKind` and to `mountain.ts`, and its shape to `SHAPES` in `trees.ts`.
