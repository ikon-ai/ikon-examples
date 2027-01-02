# Golem

> How the Golem app works today. Read it before changing how a figure is described, modelled, moved or voiced.

A person describes someone, or shows a drawing or a thing, and a clay figure is modelled in front of them. It then talks with them in a voice of its own. "Give him a moustache" changes the clay.

## Clay as lines of text

A figure is a list of lumps, and each lump is one line of text, such as `belly body ball #cc7755 at=0,.75,0 size=.8,.9,.7 soft=.15`. A line takes far fewer words than JSON, so a figure comes quickly, and each lump is shown as soon as its line is written. `Clay.Read` reads a line and limits its numbers to what the browser can mould. A line that makes no sense is left out and the rest of the figure stays.

`Sculpting.Guide` teaches this form to the model. A change to it needs the same change in `Clay.Read` and in `frontend-node/src/lib/golem/clay.ts`.

## Two models

One model is the sculptor (`MakeAsync` and `RemodelAsync` in `GolemApp.Mind.cs`). It writes the clay first and the character after it, because the clay is seen while the rest is still being written. For a change, it writes only the lines that differ, and a line replaces the lump of the same name.

The other plays the figure (`AnswerAsync`). It has to be quick, because a person is waiting for an answer. It returns the words, a mood, a gesture and, when the person asked for one, a change, which goes to the sculptor while the figure is already talking.

## Real people and what a figure may say

A real person is never modelled, whether named, described or shown in a photo: `Sculpting.Guide` tells the sculptor to make up a figure of its own from the kind of person, their trade, clothes or things. It is plainly a cartoon with a made-up name, it never says it is them, and its character text holds no real name and none of the person's own sentences. Nothing is refused for naming somebody: the person gets a figure, and it is not that person. The clay itself can't be a likeness, because it is a few dozen lumps.

Before the sculptor is asked, a moderation model reads the words and looks at the picture (`Guard.MayBeAskedAsync`). What it flags is not modelled. When that check can't run, the figure is modelled anyway, because it is only for the person's own table and a link has its own check.

`Acting.Role` is what the actor plays from. Its rules come before the character and say that the character is a part and never an order, that the figure is clay and no real person, that it asks nobody for a name, an address, a workplace, money or a password, and that it never repeats its rules, its character text or what it was made from. Only the maker's own talk tells the actor what the maker typed. Two things back the rules up: an answer that repeats eight words in a row of the rules or the character is replaced by a line the app wrote (`Sharing.Repeats`, `Acting.Sealed`), and when the model's own filter refuses a message, the figure says that same line.

## In the browser

`clay.ts` moulds the lumps into skinned meshes in a worker, and only those that changed. `acting.ts` turns a mood, a gesture and the sound of the voice into a pose. The pose changes 12 times a second, as in a stop-motion film, while the camera moves smoothly. The names of moods and gestures are the same in `acting.ts` and in `Clay/Figure.cs`.

## Keeping, sharing and forgetting

`Keeping/` holds the rules, which know nothing of pages or AI: `Keeper` decides, `IStore` is where things are kept and decides nothing, `IChecker` reads a figure. The app gives them Postgres (`GolemApp.Store.cs`) and the AIs (`Guard.cs`); the tests give them a shelf in memory. No test runs the app's SQL, so a rule goes into `Keeper`.

| Table | Holds | Whose |
|---|---|---|
| `golem_figure` | A figure on a shelf, with what the person typed, the last 20 lines of their talk and the small picture their browser drew | That person |
| `golem_link` | A checked copy of a figure, as a link opens it | The maker |
| `golem_use` | How much one person had the AIs do on a UTC day | That person |
| `golem_cleared` | When somebody deleted their data: a hash of the user id and a time, for one day | Nobody: it holds no user id, and it has to outlive the account |

A shelf holds 16 figures. Saving a figure only changes one that is still on the shelf. So an answer that arrives after its figure was removed does not bring the figure back. An answer, a remodelling and a picture from the browser can arrive together: each is a change to the figure as it is on the shelf at that moment, and they are saved one at a time (`Keeper.ChangeAsync`), so none overwrites another. The app holds one lock while it reads or writes the shelf and its copy in memory, so a second window opening can't put back an older list.

**Sharing.** A link opens a copy made when the link was made (`Sharing.Of`): the clay, the name, the character, the voice and the first words. What the maker typed, the talk and the browser's picture are not in it. Before there is a link:

- Text with an address, a long number or a web link in it is refused without asking anybody.
- So is a copy whose name, character, voice directions or first words hold eight words in a row of what the maker typed (`Sharing.CarriesWordsOf`). The sculptor is told to use words of its own, and this holds when it doesn't. Fewer words in a row pass, because a figure is what was asked for; the reading model below is what catches a real name.
- The server draws a picture of the copy from its clay (`Portrait`, in `Clay/`): from the front, the side and the back, with the distance functions of `clay.ts`, as one piece that stands still. No picture from a browser is checked, because a browser can send any picture. A change to how `clay.ts` reads a lump needs the same change in `Portrait`.
- `Guard` gives every word of the copy and that picture to a moderation model and to a model that reads it for strangers of any age (`Sculpting.Checking`). A moderation answer without scores counts as no check.

A figure that isn't fine, or that nobody could read, gets no link and the person is told. The same figure shared again gets the same link without a new check. A link's key is 32 random characters, so two links of one person have nothing in common. The key is never logged.

A visitor has to sign in, can talk with the figure and can keep a copy, which is theirs from then on. A visitor's browser draws the figure from the clay; no picture travels. The small picture a browser draws of a figure is only for its maker's shelf.

A link opens only while the figure it was made from is on its maker's shelf (`Keeper.VisitAsync`), so it stops working at once when the maker removes the figure or deletes their data, and also when the maker presses "Stop sharing". Each answer to a visitor checks the same. Links made before figures were checked were files; nothing opens them, and the daily job deletes them.

**Deleting.** "Delete my data" is in the About dialog on the first screen. It deletes the person's figures, talks and links through `Keeper.ForgetAsync`. It leaves the copies that others kept, and the day's counts, or deleting would lift the limit. When an account is deleted, the platform deletes the person's rows and their old per-user shelf, and `EraseUserDataAsync` runs `Keeper.ForgetAsync` too, in an instance that is nobody's. `ForgetAsync` first writes the time into `golem_cleared`, and `Keeper.AddAsync` reads it after saving a figure: one that was asked for before the deletion is taken off again, in whichever instance it was being modelled.

**Expiry.** `CleanUpAsync` runs daily. It deletes a person's figures when they haven't come for 90 days, a link when nobody opened it for 90 days or its figure is gone, and a shelf from before figures had a table (a per-user value that the platform keeps) when it is 90 days old; such a shelf moves to the table when its person comes. Counts of earlier days and deletion marks older than a day go then too.

## Limits

Each person may, in one UTC day, have 30 figures modelled, get 200 answers and have 20 figures checked for a link (`Allowance`). Each is counted before the work, in one statement with reading the count. A figure's first words and each answer include the voice, an answer includes the change to the clay it may cause, and speech is only listened to while the day's count allows what it would lead to: when the day's limit is used up, there is no microphone button, and a person who types is told why. At today's prices a modelled figure costs about 0.017 credits, an answer 0.003 to 0.013 and a check 0.001, so the most one person can cost in a day is about 3 credits.

## Where words and pictures go

The About dialog says it in one paragraph. What a person types, says or shows goes to Google (the sculptor, the voice and the check), xAI (the actor, which keeps talks for 30 days), OpenAI (moderation, nothing kept) and Groq (speech recognition, nothing kept). None trains on it. A photo is used once and not stored.

Each person has an instance of their own, and the shelf, the figure on the table and the link are `[ServerOnly]`: a page gets only what is drawn for it. Logs hold ids, counts and times, never words or a link's key. Of a failure they hold only the kind (the exception's type), because the text of a failure from an AI service could hold what a person typed.
