# Detour

> How the Detour app works today. Read it before changing the rules of the hunt, what the AI writes, how riders reach each other's screens, or how the city is built.

A bicycle ride through the centre of Helsinki, with a chain of riddles to solve by riding to the places they are about.

## Rooms and riders

Each ride is an instance of its own, chosen by `?room=`. A page without a room makes up a name for one before it connects (`frontend-node/src/room.ts`), so the address is always the invitation. Everyone in a room shares one hunt, and up to twelve ride together. A friend who joins starts a little behind somebody who is already on the way.

The room remembers its last hunts and their best times. Anybody in the room can take a hunt off that list, and one that nobody has ridden for 90 days leaves it. Sharing a hunt saves it as a file, and `?ride=` opens it in a new room with the time to beat.

## The rules

`app/Ikon.App.Detour/Game` holds the rules, which know nothing about screens, voices or AI. `Rules.Arrange` puts written clues in an order that is good to ride. It drops the ones that name their place, state a year, or lead too near or too far. The clock starts when somebody first steers or pedals. Each hint costs fifteen seconds and makes the area on the map smaller, and the third one shows the place itself.

`FirstHunt` is ready when the page opens, so nobody waits for an AI.

## The guide

`DetourApp.Guide.cs` has two calls to a fast model. One answers a rider in a sentence, and says whether they asked for a hint, a new hunt or something else. The other writes a hunt from places near the rider. It gets only what `scripts/places.json` says about each place. It may use that and what anybody can see in such a place, and it is told never to state a year, a name, a number, an event or a legend as if it were true. The guide's words are checked in code too: an answer that names the place is not read out. If a call fails, the current hunt continues.

Everything the AI writes is checked for all ages by a safety model before anybody reads or hears it (`DetourApp.People.cs`). An answer is checked once, whole, and one that is refused or could not be checked gives way to a ready line. A hunt's title, riddles and hints are checked together before the hunt begins, and so before it is kept or shared. A hunt that was kept or shared before this check existed gets it when it is next begun, and is dropped if it fails.

Nothing that riders say or wish for goes into the log, and neither does what the AI makes of it: only rooms, attempts and the kind of failure.

## Names

A name is checked before anybody else sees it: by the safety model and by a language model, because the first hardly reacts to a bare name. Until it has passed, the rider is called by their colour (`Rules.NameFor`). A person has one name in every room. A name that was kept for one room, before names were checked, is moved over and checked at the next visit.

## What is kept, and deleting it

A person's name, what they have used today, the hunts they shared (files in one folder of theirs) and the room's list of hunts, which holds no names.

"Delete my data" under Friends asks once and deletes the name and the shared hunts. It is the same code that runs when an account is erased (`EraseUserDataAsync`). `Game/Keeping.cs` makes it hold: a share or a new name that began before the deletion is not written after it, and what is being written is deleted with the rest. All rooms hear of a deletion and do the same. "Stop sharing" under a link deletes that one hunt. A name that a room kept before names were checked can't be reached while that room sleeps: after a deletion it is never shown or used again, and it is cleared when the person next opens that room.

Every night `ForgetOldAsync` deletes the shared hunts that nobody has opened for 90 days. Opening one writes the day into it.

## Limits

For each person and UTC day (`Game/Allowance.cs`, kept in a `PersistentGlobalUserReactive`, so it is the same in every room): 15 new hunts, 120 questions to the guide and 20 new names. The most one person can cost in a day is about 2 dollars, half for hunts and half for answers, and most of it is the voice. A room also allows 12 questions a minute. Deleting one's data leaves the count of the day, because deleting it would give a new day.

## Where words go

What a rider says or writes goes to Gemini 3.8 Flash, which does not train on it. What the AI wrote goes to OpenAI's moderation, and then to ElevenLabs to be read out. A rider's own words are never read out.

## Riding together

The page moves its own bicycle and sends its pose fifteen times a second. The server checks that nobody moves faster than a bicycle can, decides who has arrived, and sends all poses out in one message (`schema/`). Pages show the others a sixth of a second late, so that they glide between two poses. The server sends nothing while one person rides alone.

## The city

`scripts/build_city.py` makes `public/city` and `private/places.json` from OpenStreetMap and the City of Helsinki's open data. It also checks that a bicycle gets to every place. The sources are named in the list of hunts.

`frontend-node/src/lib/detour` draws it. `city.ts` paints the streets, grass, water and houses into two pictures. The ground's shader draws from them, and the bicycle asks them what is under its wheels, so what is seen and what is ridden on are the same. `houses.ts` builds all houses, and their shader draws the windows. `landmarks.ts` has the models of well-known places. `physics.ts` is the bicycle. `look.ts` has the light, the colours and the numbers that decide how the ride feels. All sounds are made in `sounds.ts`.

Trams follow the clock, so everybody sees them in the same place. Each page moves its own people, gulls and boats, so two riders may see them in different places.
