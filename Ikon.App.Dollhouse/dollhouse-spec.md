# Dollhouse

> How the Dollhouse app works today. Read it before changing the rules of a room, the decorators, the photos, the picture, or what is kept about people.

Dollhouse is a house of four rooms, open at the front. A person says who lives there, and four AI decorators furnish the
rooms at the same time with real furniture sizes. The person can drag, turn, dye, add and remove pieces, ask for changes to
one room, make it evening, and turn a room into a photograph.

Each person has one house, saved under their user. A new person starts with the house in `private/first-house.json`.

## A room

`House` is all that is saved: colours, and for each piece its kind, place, direction and colour. `Catalog` lists the kinds
with their real sizes in centimetres and where each belongs: on the floor, on another piece, on a wall or from the ceiling.
Every room has the same size, window and door (`Shell`).

`Layout` works out the rest from the pieces alone. A small thing stands on the piece under it and moves with it, and a thing
that hangs goes flat to the nearest wall. `Problems` lists what doesn't work: two pieces in one place, a blocked door, a
covered window, or furniture that a person can't walk to from the door. `Tidied` moves pieces apart until most of that is solved.
A person may leave a room with problems. The app says so and offers to tidy it.

## The decorators

`DollhouseApp.Decorators.cs` runs the decorators. For a whole house, one model first decides what the four rooms are and writes a brief
for each. Then one model for each room chooses and places the furniture. It writes the room as lines of text, `Layout` tidies
the room and says what is still wrong, and the model tries again. `Briefing` holds what the models are told, and reads what they write.

Everyone who has the page open sees each try. Nothing is saved until all rooms are done, so Stop goes back to the house as it
was. When one decorator fails, the other rooms are kept, and the person is told which room is empty. The whole job is one
change, and Undo takes it back.

## The photos

The browser draws the room from inside its open front and sends that picture. An image model turns it into a photograph with
everything in the same place. Each photo has a small copy for the album. The files are private, in a folder of the person's own,
and the oldest photo is deleted when there are more than 24. The photo itself is stored as the model made it, because the file
carries the mark that says it is AI-made.

A browser can send anything as "the room", so the picture is checked before the image model gets it (`RoomPicture`,
`IsRoomAsync`). It must be a JPEG of at most 3 MB. A moderation model must find nothing in it, and a small language model that can read pictures must
say that it is the app's own drawing of a room, with no person in it and nothing photographed. What fails, or could not be
checked, becomes no photo, and the person is told which it was: the moderation model didn't let it through, it wasn't the
room, or it couldn't be checked. A moderation answer that names no category, or a category without a score, counts as not
checked.

## Data, models and limits

| What | Where it goes | What is kept |
| --- | --- | --- |
| What a person asks the decorators for, at most 300 letters (`Briefing.Words`) | `Gpt63Astra` | The app keeps none of it. The room names that the model made from it are in the house |
| The picture of a room, the room's name and its list of furniture | `OpenAIOmniModeration`, `Gpt54Mini`, `GptImage26Flare` | The photo and its small copy |
| The house and the list of photos | Nowhere | The person's own state, in the `ikon_reactive_storage` table of the app's database (`StateDatabase = "app"`) |
| The undo steps | Nowhere | In memory only |

All four models are OpenAI's. It trains none on what it gets and keeps it for up to 30 days (`dataPolicy` in
`data/ai/ai_models.json`). A model whose policy says "may be used for training" or "unknown" must not be put here. The first
screen says this under **About**.

`dollhouse_person` has one row for each person: when they were last here, what the AI did for them today, and how often they
deleted their data. It is declared as `[PersonalData]`.

**The daily limit** is `Allowance`: 20 photos and 16 rooms for the decorators for each person and UTC day. A whole house is 4
rooms, a change to one room is 1. `UseAsync` counts before the first paid call, and saves the count only if nothing else
changed it meanwhile, so two presses at once can't both get the last one. A photo costs about 0.05 credits with its checks,
and a room about 0.05 and at most about 0.25, when a decorator needs all of its tries. So a full day costs about 2 credits
and can't cost more than about 5. When the day is used up the app says so, and everything that needs no AI still works.

**Delete my data**, under About on the first screen, deletes the house, the undo steps and the photos with their files for good
(`DeleteMineAsync`), and stops the decorators. Today's count stays, because otherwise a person could start the daily limit again by deleting their data. Deleting an account does
the same through `EraseUserDataAsync`: IKON deletes the house, the list and the row, and the app deletes the files. A photo or a
house that was being made meanwhile is thrown away when it arrives (`Keeping.MaySave`, `MaySaveAsync`). Asking whether it
may be kept and keeping it are one step under a lock that "Delete my data" takes too, so a deletion can't come between
them. One deleted photo is
deleted for good too.

**After 90 days** in which a person has not opened the app, the daily `ForgetOldAsync` deletes their house, photos and row.
It deletes the row first, and only while the person is still away, so somebody who came back that minute keeps everything.
People who were last here before this table existed have no row. The same job deletes their photo folder when its newest file
is that old (`Keeping.OldFolders`), and their saved house and list when those were last written that long ago. Before
`StateDatabase` named the database, houses were files in asset storage (`reactive-storage/`). The platform copies them into
the database at the first deploy and leaves the files. The same job deletes such a file when it was last written 90 days ago
and its person has no row (`Keeping.IsLeft`).

A log line names a person by a short hash of their id and an error by its kind (`Faults`), never by its message, which could
repeat words that somebody typed or a model wrote.

## The picture

`frontend-node/src/lib/dollhouse` draws the house with three.js, and `DollhouseNodes.cs` sends it the house. The furniture is
Kenney's Furniture Kit (CC0), in `public/furniture`, stretched to the sizes in `Catalog` and dyed by the names of its
materials. The pieces of a room are also ordinary buttons that appear when they get the keyboard's focus, for people who
don't use a pointer and for agents.
