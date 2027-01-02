# Signed

> How the Signed app works today. Read it before changing who may see a card, how ink reaches the others, or how a song is made and timed.

Somebody says whom a card is for and why. Everybody who gets the link signs the same card at the same time, by hand. The card then sings what they wrote, and each line lights up the handwriting it came from.

## A card and its three links

One instance serves one card (`?card=`), and `?key=` says who comes. The key for making, the key for signing and the key for opening are three different secrets (`Keys`), and none can be worked out from another.

- **Making**: everything, and only this link shows the other two.
- **Signing**: the card and one's own signature. The name comes before the card. Somebody who gives the name of the person the card is for doesn't get to see it, unless they say that they only have the same name.
- **Opening**: an envelope with a name on it, and nothing else, until the card is given.

The values that the pages are drawn from are `[ServerOnly]`, and the server sends the card itself only to the clients in `Readers`. So the card never reaches the browser of the person who must not see it yet.

A card is `Signing`, `Given` or `Opened` (`Card.PhaseAt`). A card with a time in the future can be signed until that time. Once it is given, nobody can add or change anything on it, but signers can still take off their own signature. The maker can take it back until it is opened.

`Cards/CardRules.cs` has every limit and every "why not". Every change to a card goes through `Change`, which asks the rule before it changes anything. After a call to a model, the rule is asked again when the answer arrives. So a song isn't used when somebody took off or replaced words that it sings while it was being made.

A guest can sign without an account. Several people can sign on one device, one after the other, and each can come back to their own signature (`OthersHere`).

## Ink

The browser draws one's own line at once and sends it when the pen is lifted (`SignedInk`, bytes as in `Ink.cs` and `ink-code.ts`). The server draws a picture of the ink when the pen rests, and a model looks at it (`Guard.ReadInkAsync`). `Drawing` counts how many of the lines were checked, and does each step under one lock, so an unchecked line can't slip through while somebody undoes and draws. Only then do the others get the lines, two to five seconds after they were drawn, and their browsers draw them at the speed of a hand, with a pen (`live-pens.ts`). The same model writes down what the ink says, so that handwriting can be sung too.

When somebody has the card open on two pages, only one of them can draw, because each message says after how many lines its own begin. The other page only shows the card. Lines that were drawn after a line that the server had refused are not taken, and the page gets the lines that the server has. The same happens when a signature is full.

A hundred people write at once, so `SaveSignatureAsync` saves in one go what all of them changed meanwhile, and nobody's lines wait for the database. When the database doesn't take something, it is tried again for about a minute and a half (`SaveUntilDoneAsync`). Only a new signature must be in the database before its signer can write on it.

## What is checked

| What | By what | When it is refused or can't be checked |
|---|---|---|
| Words, names, thanks, the wish for a front | `Guard.IsGoodTextAsync`: a moderation model, a language model, and `CardRules.IsPrivate` for addresses and long numbers | Nobody else sees it, and its writer is told |
| Ink | `Guard.ReadInkAsync`, the same for a picture that the server draws from the ink | The lines go from the writer's own paper too |
| Photos | `Guard.IsGoodPhotoAsync`, after the server has written the picture anew without its place and time | Not kept |
| The title, name and occasion that a model wrote for the front | `Guard.IsGoodTextAsync` | No front |
| The painted front | Moderation of the picture | Another painter, then the front before, or a plain pattern |
| The words of the song | The rules below, a judge model, and moderation of each pair and of the chorus (`Verdict`) | The pair or the chorus is written again. A pair that stays wrong is left out, and without a chorus there is no song |

Stickers come from a fixed set, so they need no check.

## Room for everybody

`Cards/Layout.cs` gives everybody a place. Up to six people write large. More people write in two columns on each page. People go to the columns of two facing pages by turns, so somebody who comes later doesn't move the others to another page. The card gets more pages when these are full. After the song is made, the order is that of the song, so the pages turn only forward.

A signature's paper is 460 units wide on every device, and as high as it needs to be. The browser of whoever writes measures the height.

## The song

`Songwriter.WriteAsync` asks a language model for pairs of lines. Each line names the signatures it comes from and quotes their words. `LyricRules` refuses a line without a source, a line whose quote isn't in the source, and lines that don't scan or rhyme. `Ear` counts syllables and hears rhymes: with a pronouncing dictionary in English, from the letters in Finnish, and roughly in other languages. Another company's model then judges whether the pair says only what they wrote. What is refused is written again, and in the end left out. Only the chorus has no source, and it says only the name and the occasion.

A song is deleted when somebody replaces or takes off words that it sings: its sound file, its lines and the time of each word (`CardRules.Settled`). `Signature.Rewritten` counts such changes, and the song remembers the count of each signature. Words that are only added leave the song as it is, and so does a signature that the song doesn't sing.

That holds after the card is given too, when a signer takes off their signature, uses "Delete my data" or deletes their account. The card stays with the other signatures and remembers that its song was taken (`Card.IsSongTaken`), and everybody who looks at it reads one line that says so. The maker can then make a new song from the words that are left, within the limits below. No other change is possible on a given card.

A song has room for nine pairs of lines, because the music model makes at most two minutes.

`SingAsync` has ElevenLabs Music sing the words, and a speech recogniser listen to the result. `Timing.Align` lays the heard words beside the written ones, which gives each word its time. When fewer than 80% of the words were heard, the song is made again.

ElevenLabs Music was chosen by listening to the same words from each music model of the platform. It sang the words most clearly and keeps the length that it is asked for. Its terms allow commercial use of a song, but not in film, television, radio or a studio's games on a small plan, and a remix that does this needs its own agreement. When it fails, Lyria sings.

The browser plays the MP3 through WebAudio and asks the player where it is on every frame (`show.ts`), so light and sound can't drift apart.

## Opening together

The server never says "open now". It sends a `SignedCue` with a moment on its clock, far enough ahead for every device. Each browser knows that clock (`clock.ts`). Somebody who comes in the middle joins the song where it is.

## What is stored, and when it is deleted

`signed_card` has the card with its front and song, `signed_signature` one row for each signature. The pictures and songs are in `app.Files.Private`, and a browser gets an address that ends after a while. No log line has what somebody wrote.

- A signer can take off their own signature at any time. The maker can take off any until the card is given. A song that sings those words is deleted too, also on a card that was already given.
- The person the card is for can delete what they wrote back.
- The maker can delete everything at once.
- "Delete my data" under "About Signed" deletes the cards that somebody made and takes their signatures and thanks off all other cards, also for guests (`ForgetMeAsync`), with every song that sings their words (`ForgetSongsAsync`). The instances of cards that are open at that moment are told through the `SomebodyForgotten` signal, and remove the same things.
- A card that is not given is deleted 60 days after its last change, a given card two years after it was given (`CleanUpAsync`, daily). The same job deletes old counts and files that no card needs. A given card stays this long because it is a keepsake behind a secret link, and nobody can find it without that link.
- When somebody deletes their account, their signatures, their thanks, the cards they made and every song that sings their words are deleted too (`ForgetPersonAsync`).

Words, voices, drawings and photos go only to models whose companies don't train on them (`dataPolicy` in `data/ai/ai_models.json`). The words of the song go to the music service and to the recogniser that listens to the result, and what these two do with them isn't known. The app says so under "About Signed".

## Cost and limits

A card with ten signers and one song costs about 0.45 credits: 0.29 for the singing, 0.08 for the painted front, and the rest for writing the words, checking and listening. Another song costs about 0.35.

Each person can begin 10 cards and 12 songs a day, and have 1,500 things checked, which is enough for a table where many people sign on one phone. The counts are saved for each user id (`signed_use`), so deleting a card or a signature doesn't give more. Checks are taken from the count in blocks of 25 (`Allowance`), so that a line of the pen doesn't wait for the database.

`CardRules` limits what one link can cost: 120 signatures, 8 songs, 60 wishes and thanks for a card, 500 checks for a signature, and 3 signatures with only a name for each person. These counts are kept with the card.

Measured with a test client on one computer: 100 people drew on one card at once, about 20,000 lines in 50 seconds, and each line reached all the others. With checks that answer at once, half of the lines were there within 1.8 seconds and 95% within 2.8. A real check adds one to two seconds. When two people watched a card open, their words lit up within 23 ms of each other.

## Measuring

- The words of a song: open a card, then `ikon browse --text-only --step-timeout 400 --path '<maker link>' --steps 'as boss+admin: call measure ["",2]'`. The first argument is a model to compare.
- `scripts/make-example.py` writes `public/example/card.json`, the card of the first page, from the words and places in the script itself. `scripts/make-rhymes.py` makes the dictionary of rhymes.

## To make it your own

- Another occasion, such as a farewell book or a team's yearbook: `Script.cs` has everything that a model is told, and `SignedApp.View*.cs` the words on the screen.
- The card of the first page: its words and places are in `scripts/make-example.py`, and its pictures and song in `public/example/`.
- Stickers: `paint/stickers.ts`, and `StickerKinds` in `CardRules`.
- Pens and handwriting: `card.ts`, `paint/ink.ts`, and `Hands` in `CardRules`.
- Papers and lettering of the front: `Papers` in `Designer.cs`, and `paint/fonts.ts`.
- Styles of the song: `Songs/Styles.cs`.
