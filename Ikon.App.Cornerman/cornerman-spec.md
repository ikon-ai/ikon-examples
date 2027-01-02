# Cornerman

> How the Cornerman app works today. Read it before changing how a fighter listens, how a bout is decided, or what an AI may decide.

Two soft creatures wrestle, and the person at the page is the coach of one of them. Nobody controls a fighter. A coach shouts, and the fighter hears it, believes it or not, and does it.

## Pages and rooms

The page without a room is a hall for one person against a computer coach. Each window has a hall of its own, and one instance serves up to 24. The bout stands still while its only coach has a dialog open. In an address with `?room=` everybody shares one hall:

- The first two people get a corner each. The rest are the crowd, whose cheers give a fighter a little heart.
- Somebody who takes over a corner from another person begins a new bout. Nobody inherits what the last coach said.
- A room holds 24 people, one instance. Whoever comes after that gets another instance with a ring of its own, and the invitation says that the room is full.
- `?stage=1` is a big screen that nobody coaches from. It shows a QR code, and the phones that open it (`?corner=1`) are all buttons.
- `?vs=` holds a fighter that somebody has shared. It stands in the other corner and does what its coach has taught it. Its coach sees how many of these bouts it has won.

"Two at this computer" gives both corners to one page: letters are for the blue corner, numbers for the red one, and each has a button to shout with.

## The bout

`Rules/Bout.cs` decides everything, 30 steps a second, with no clock and no random source of its own. `Rules/Moves.cs` is the place to tune it. Every attack but the tickle can usually be seen coming for more than a second, and each has one right answer: duck a pie, jump over a roll, dodge the belly and the hands. A fighter alone sees too little of it, and that is what a coach is for.

`Rules/Mind.cs` is the fighter's head: what it does on its own, whether it obeys, and what praise, noise and mean words do to it. Each creature (`Rules/Cast.cs`) has its own wits, stubbornness and strength. The tests play whole bouts with good, bad, random and no advice and compare who wins.

The server sends the state of the ring 30 times a second (`BoutState.tp`) and everything that happens as a cue (`BoutCue.tp`). The page only draws.

## From a shout to a move

Speed comes first, so no AI stands between a short word and the fighter:

1. The recognizer (`CornermanApp.Listen.cs`) sends words while they are being spoken and decides on a word after 10 ms of silence. It stays open between two shouts, because opening it takes longer than a shout. In a fight `Rules/Pause.cs` sends silence ahead of time as soon as a word is over, first 0.4 s and a moment later 1 s more. A word is over after a tenth of a second of quiet. It must not be less, because "duck" is silent for up to 0.1 s before its k, and half a word is not recognized at all. The first part decides most words after a third of a second. The second part is for the words that would otherwise take 1.4 s.
2. `Rules/Lexicon.cs` finds commands in them with the word lists in `private/languages`. A word is taken as soon as it is there, once per sentence (`Listener`). "Not" turns a command off, and a warning such as "watch out, a pie" becomes its answer. The short silence chops longer sentences into pieces, so `Listener` puts a warning and the attack after it together again, and takes a lone "no" for "now" only after "wait".
3. `Rules/Loudness.cs` compares the voice with the coach's own usual one. A shout is obeyed sooner and more often, but it frays the nerves.

What is left of the delay is hidden by the game. The ears prick up at the first sound, before any word is understood. The bout runs in slow motion for up to 0.75 seconds while a coach is in the middle of a word and a blow is about to land. The code calls this "the world holds its breath". A defence that was told early holds until the blow is over.

Longer advice goes to a language model as well (`CornermanApp.Advice.cs`). What is said while the fighter thinks waits, and only the newest is kept. It may only choose from `Rules/Tactics.cs`, and its answer changes what the fighter does on its own for a while. In the break the two talk, and what they agree on holds for the next round. The tactics that the lexicon finds in the coach's words are agreed at once, so the bell can't cut them off, and an answer of the AI that comes after the bell still counts. The bell for the next round waits while a coach is talking, for a break of 70 seconds at most, unless somebody rings it. When the model fails or takes over five seconds, the rules go on with the words that the lexicon has found.

A microphone belongs to one corner. When two coaches sit in one room, both phones hear both, and what is said counts only where it is clearly louder, both for commands and for advice.

## Whose AI hears what

| Service | Gets | Keeps |
|---|---|---|
| Deepgram Nova-3 | the coach's voice | no sound and no words, and trains on nothing; only data about each call, such as its time and length, for 90 days |
| Anthropic Claude Haiku | longer advice and the talk in the break, as text | up to 30 days, and what looks like abuse up to 2 years; trains on nothing |
| Azure Speech, in the EU | the lines that the fighters and the announcer say | nothing, and trains on nothing |
| OpenAI moderation | names, and answers that others will see | nothing |
| Google Gemini | our own word list, when a language is written for the first time | nothing of a player's |

No player's voice may go to a service that trains on it, and no line with a chosen name or an AI's answer to a player may go to a voice whose policy is unknown. All lines use one service, or a fighter would change its voice in the middle of a bout. `Rules/Cast.cs` gives each creature a voice with a pitch and a pace of its own. Many live recognizers do, some of them quicker, so look at `ikon model show <model>` before changing the recognizer. The recognizer takes no list of expected words, so words that it often hears wrong stand under `alone` in the language files. The app's log names the command that was understood, never the words.

The game is for adults: Gemini may not be used in an app that people under 18 are likely to use, and Claude only with extra safeguards. Texts about the app speak of friends.

## Languages

`Rules/Languages.cs` lists them. A language with a file in `private/languages` is ready. For another one a language model writes the file from the English one the first time somebody needs it, and the database keeps it. Its lines go through the moderation model first: a group of lines that is refused is said in English, and when they can't be checked, the file isn't used. Until then English words work. The recognizer takes every language on the list; for one it hears badly, the buttons and typing do the same. To add a ready one, add its file; the tests check that nothing is missing.

## What others see

A coach's own words, the plan of the two and the fighter's memories are shown to nobody else, not even to a page that asks the server for them (`CornerView.For`, and `[ServerOnly]` on what the pages are drawn from). Others see only the ready phrase of the command that was understood. Names go through a moderation model first, with stricter limits than what a fighter says, and one that can't be checked is refused. A mean word makes the fighter sulk and is never shown or repeated.

## What is kept

A fighter keeps its name, wins and losses, plasters, trust, habits, learnt answers, what was agreed and a few short notes about its coach (`Rules/Career.cs`). They belong to the person and are in the database, because each room is another instance. A bout is added to the career as it is stored at that moment, so two pages of one person both count. The game's own lines are kept as sound files, so they are paid for once. A line that an AI wrote, or that has a name in it that somebody chose, is not kept.

"Delete my data" in Settings removes the person's name and fighters, and the bout begins again. It reaches the person's other rooms with a signal, and the deletion of an account does the same. Nothing that began before it is written any more (`Rules/Keeping.cs`). What nobody has used for 90 days is deleted every night (`CleanUpAsync`); a fighter whose link somebody opens counts as used.

## What a day may cost

`Rules/DailyLimit.cs` says how many minutes of listening, thoughts of the AI, new names and lines spoken only for them one person gets in a day. Such a line was written by an AI or has a chosen name in it. The counts are in the database for each user id, and only they survive "Delete my data". When the minutes are used up, the buttons and typing go on, and when the thoughts are, the fighter answers with ready lines. When the spoken lines are, they are only shown. When the count can't be saved, the paid service isn't used. Ten minutes of listening cost 0.08 credits, and a full day of everything stays at about one.

## The picture

`frontend-node/src/lib/cornerman/scene` draws with three.js, without any model files: a body is a sum of round shapes that is turned into a skin (`sculpt.ts`), and a shader makes it wobble (`flesh.ts`). `creatures.ts` holds the five designs. All sounds except the voices are made in the browser (`sounds.ts`). A machine that can't keep up gets fewer pixels.

The colours of the corners are in `state.ts` and again in `CornermanApp.View.cs`, and the two must match.
