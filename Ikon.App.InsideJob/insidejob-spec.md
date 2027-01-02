# Inside Job

> How the Inside Job app works today. Read it before changing the rules of the night, what the guards' AI decides, who sees what, or how buildings are made.

One friend tiptoes through a building at night to bring something back or to fetch something of their own. The others are the crew, on their phones. Guards can be talked round.

## Rooms and roles

Each crew is an instance of its own, chosen by `?room=`. A page without a room makes up a name for one before it connects (`frontend-node/src/room.ts`), so the address is always the invitation. The first person sneaks. `Crew.Share` gives the others the plan with the guards on it, the guards' radio, and the switches, locks and lift. Two friends share these, and one friend has all three. Alone, the sneaker sees every guard and can ring them; with a crew the sneaker sees only the guards in sight or close by.

## The rules

`app/Ikon.App.InsideJob/Game` holds the rules, which know nothing about screens, clocks or AI. A `Blueprint` is a building as data, and `Plan` turns it into squares of one metre with walls between them. `Job` is one night: walking, doors, light, noise, and what each guard sees, hears and does. `Feel` has all numbers that decide how it plays. Light matters: a guard sees two metres in the dark and eight in full light.

## Talking

When a guard has seen the sneaker, the night slows down and `InsideJobApp.Talk.cs` asks a fast model how believable the answer is, from the guard's own facts, what is in the sneaker's hands and what has been claimed before. The model also writes three lines: for a guard who is unsure, convinced or not. `Judge.Decide` picks the outcome, within limits, and with it the line. A story that breaks an earlier claim makes a guard more suspicious, and orders to the AI always do, however believable the model finds them. What a guard was told reaches the others by radio some seconds later. If a call fails or takes more than nine seconds, `PlainJudge` answers from written lines, and the night goes on.

Phone calls work the same way: the model says how believable the caller is and which room they mean, and `Judge.GoesAlong` decides whether the guard goes there.

What people say or write (answers, phone calls, whispers to the sneaker, wishes for a building) is checked for all ages before anybody else sees it, and what guards say before it is shown or read out. What cannot be checked is refused. While a wish is being checked the crew only sees that the architect is busy.

## Buildings

`Buildings` has two made by hand. For a new one, a model fills in a `Design`, `Architect.Build` furnishes it, and `Proof.Find` searches for a way to do the job without being seen. Guards are taken out until there is one. A design that cannot be built goes back to the model with the reason, twice at most.

A building that is finished while a job is being played never ends that job (`Crew.BeginsAtOnce`): it waits in the list of buildings for everybody in the room, the sneaker is told, and the end of the night offers it. It begins at once when no job is under way, or for somebody alone who still has the list open.

## What moves

The sneaker's page moves its own figure and sends its place twenty times a second. The server refuses a move that nobody could make, and sends everybody's places fifteen times a second (`schema/`). Everything else is UI state.

## What is kept

A person's name, their last talks with guards, the buildings they had drawn and the replays they shared are files in one folder of theirs. `Game/Keeper.cs` writes all of them. It reads the file again before each change, so two pages or rooms of one person don't overwrite each other.

Guards remember a person in any room, but they repeat the person's words only where those were said, or when the person is alone (`Keepsakes.MayQuote`). A new crew hears "You again!" and no more.

Sharing a night writes its replay to a file, and `?replay=` opens it. The file has the guards' lines and the name and words of whoever shares it, and nobody else's (`Replay.For`). The server knows who said each line, and that is neither in the file nor sent to a browser. "Stop sharing" under the link deletes the replay, and so does "Delete this replay" when the person who shared it opens the link.

Nothing that people say, write or wish for goes into the log, and neither does what the AI makes of it: only rooms, guard numbers, folders and reasons.

## Names

A name is checked before anybody else sees it (`InsideJobApp.People.cs`): by a safety model and by a language model, because the first hardly reacts to a bare name. Until it has passed the person has a ready name such as Moth. A name that was kept before both checks existed is checked at the next visit, and a replay shared before then shows "Somebody".

## Deleting and forgetting

"Delete my data" under Friends asks once and deletes the folder: name, talks, buildings and shared replays. It is the same code that runs when an account is erased (`EraseUserDataAsync`). `Keeper` makes it hold: what began before the deletion, such as a talk that was going on or a building that was being drawn, is not written after it, and what is being written is deleted with the rest. All rooms hear of a deletion and do the same, and the night that is being played goes on without the person's name and lines.

Every night `ForgetOldAsync` deletes the files that have not been written for 90 days. A visit writes the day into the keepsakes and opening a replay writes it into the replay, so only what nobody uses grows old. Files are written as temporary, so an overwritten or deleted version is gone at once.

## Limits

For each person and UTC day (`Game/Allowance.cs`, kept in a `PersistentGlobalUserReactive`, so it is the same in every room): 200 answers and phone calls, 12 buildings and 20 new names. After the 200th the guards answer from `PlainJudge`'s written lines and without voices until the next day, and the page says so once. The most one person can cost in a day is about 2 dollars: 1.20 for talks, which is mostly the voices, and 0.90 for buildings. A room also allows 14 talks a minute and 10 buildings an hour. Deleting one's data leaves the count of the day, because deleting it would give a new day. It goes when the account is erased.

## Where words go

Answers, calls and wishes go to Gemini 3.5 Flash-Lite and Gemini 3.8 Flash, and every text to OpenAI's moderation. None of them trains on it. The guards' lines, which can repeat a person's earlier words, go to ElevenLabs to be read out. Its listing says the text is kept and does not say whether it is trained on.

## The picture

`frontend-node/src/lib/job` draws the building. `light.ts` paints the light of a floor into a picture seen from above: each lamp's pool with the walls in its way, and the guards' torches. All materials read it, so lamps cost nothing per picture. `house.ts` builds walls and floors, `props.ts` has a model for each kind in `Catalog`, `people.ts` the figures, `night.ts` runs the picture, `map-view.tsx` draws the crew's plan. `look.ts` has the colours and the camera. All models are shapes made in code and all sounds are made in `sounds.ts`, so there is nothing to credit.
