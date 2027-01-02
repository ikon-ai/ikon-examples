# Cheatcode

> How the Cheatcode app works today. Read it before changing the rules of the game, what a cheat may do, how a cheat is tried and run, or what is kept and shared about people.

A small 3D game with six stars, of which only one can be reached fairly. A player types or says any cheat, and an AI writes it as a short program that changes the game while they play. Each cheat gets a button that switches it off and on.

## One file of rules

`Game/sim.js` holds the whole game: the islands, the player, the giant, and `apiFor`, which is everything a cheat can reach. It is plain JavaScript and draws nothing. The browser plays it, and the server runs the same file to try a cheat. The level is meant to be impossible without cheating, and the tests play it to check that.

## Writing a cheat

`Cheats.Guide` tells a language model the level and what a cheat may call. `CheatcodeApp.Writer.cs` sends it the wish and the cheats already there, so that "bigger" can change the last one. `Trial.Run` then plays a few seconds of the game with the new cheat in a JavaScript engine that can't reach anything on the server and has limits on time and memory. A cheat that fails, or is longer than 6,000 characters, goes back to the model with the reason, at most twice. A cheat's button says the name the model gave it, never the person's words.

A change to `apiFor` needs the same change in `Cheats.Guide`.

## Running a cheat

A cheat is code that an AI wrote from anybody's words, and a shared world brings cheats that somebody else asked for. So the browser runs it apart from the page (`frontend-node/src/lib/cheatcode/sandbox.ts`): in a worker inside a sandboxed frame that has no access to the page, its cookies or the network. Only positions, colours, words and sounds come out, and `stage.ts` draws them.

A cheat that throws is switched off alone and the game goes on. When the worker stops answering, it is replaced and the newest cheat is switched off.

`CheatsTests` checks that a cheat on the server finds no files, types, network, storage, page or timers, and nothing that an earlier trial left. The same was tried by hand in the browser with a cheat that reaches for all of it, in the maker's and in a visitor's browser: no request, socket, script from outside or database got through, and there is no page and no origin. No test repeats that yet.

The page doesn't trust the worker either: `game-view.tsx` and `stage.ts` cut what is said, the buttons and the number of things to the limits of the rules, because a cheat can replace the rules inside its worker.

## Worlds

`Game/Keeper.cs` decides what is kept, shared and forgotten, and `CheatcodeApp.Store.cs` has the tables. The first three are declared as `[PersonalData]`:

- `cheatcode_world`: a person's cheats, with the words they asked for each. All of their windows show it, and every change reads the saved world first.
- `cheatcode_link`: a shared world.
- `cheatcode_use`: how much a person has used today of what costs.
- `cheatcode_cleared`: when somebody deleted their data or stopped sharing, as a hash of the user id and a time, for one day. It holds no user id and is not declared, because it has to outlive the account.

Worlds were kept in the app's state before (a per-user value that the platform keeps). One that is still there moves to the table when its person comes, which empties the old value. The nightly clean-up deletes one that nothing has written for 90 days, wherever the platform keeps it: as a file (`reactive-storage/`, where the deployed Cheatcode has them, because it first started without a database) or as a row of `ikon_reactive_storage`.

## Sharing

"Share" makes a link to the cheats that are on. `Sharing.Of` takes the person's words off them, so a link holds only names and code. When a visitor asks for a new cheat, the AI gets the names in place of the words. Before a link exists, `Guard` reads the world: OpenAI's moderation gets every name and every text written out in the code (`Sharing.Literals`, with escapes read as the game shows them, and regular expressions too) and the wishes, and a language model reads the code with the wishes and says whether everybody may play it, also where the code builds a text from pieces. The wishes are read and not shared. What either refuses gets no link, and neither does a world that could not be read: the person is told calmly and keeps their world. A moderation answer that names no kind, or a kind without a score, counts as not read.

The same world of the same person is read once and keeps its link. A link opens a copy that a visitor can change without changing either person's saved cheats. "Stop sharing", in the share dialog and in "About Cheatcode", deletes every link the person made, and a link that is being checked at that moment is not made.

## What is kept, and for how long

- "Delete my data" in "About Cheatcode" deletes the person's world and links, and the deletion of an account runs the same `Keeper.ForgetAsync`. A cheat or a link asked for before the deletion is not written after it, in whichever instance it was being written: the deletion writes its time into `cheatcode_cleared`, every save of a world or a link checks that time in its own statement, and a person's saves and deletions take turns in the database. Only the day's counts stay, because deleting them would give a new day; the clean-up deletes them the next day.
- Every night `CleanUpAsync` deletes worlds whose person has not come for 90 days, worlds from before the table that are 90 days old, links that nobody has opened for 90 days, and deletion times older than a day. It also deletes the files that links were before they were checked, so none of those opens any more.
- The log names cheats and people by id. It never holds a wish, a cheat's text or what a cheat threw, and a link's key is not logged.

"About Cheatcode" says where words go: a wish to Google's Gemini (`Gemini38Flash`: not trained on, a flagged call kept up to 90 days), a spoken one first to the platform's push to talk (Groq Whisper: nothing kept, not trained on), and a world with its wishes to OpenAI's moderation (nothing kept) and `Gemini35FlashLite` before it gets a link. When `Gemini35FlashLite` fails, OpenAI's `Gpt54Mini` reads the world instead; OpenAI keeps its prompts for up to 30 days and doesn't train on them.

## Cost

The limits in `Game/Allowance.cs` hold for each person and UTC day, are counted in the database in one step with the check, and survive a restart and "Delete my data":

| What | Limit | After that |
|---|---|---|
| Tries of the cheat writer (a wish takes one, up to three when a cheat fails its trial) | 100 | The person is told that it is enough for today. The game and their cheats go on working |
| Presses of the microphone | 100 | The microphone is not offered, and typing still works |
| Worlds read for a link | 20 | No new links until tomorrow. Links that exist still open |

A try costs about 0.02 credits with a few cheats in the world, and about 0.06 with fourteen long ones, because every cheat is sent along. So a day used up costs about 2 credits, and 6 at the very worst. Speech and the reading of a world add less than 0.1.
