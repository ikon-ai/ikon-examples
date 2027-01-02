# Planet spec

What `Ikon.App.Planet` does today, for anyone changing or remixing it.

## What it is

A live planet you talk to. It shows NASA satellite imagery on a 3D globe, finds what is happening on
Earth right now, and flies to it. Ask by voice or by typing, "show me the Baltic", "night lights over
Europe", "when is the next Artemis mission", and the globe moves, the imagery changes and a short
answer is shown and spoken.

## A room each, two faces

`SessionIdentity(string? Room)`: every visitor gets a room of their own, and the room's name in the
address (`?room=`) is its key. The page chooses the name before it connects (`frontend-node/src/room.ts`)
and keeps it for the tab, so a new visitor sees the globe at once and a reload returns to the same room.
A page that arrives without a room, or with a name that is not a room's (`RoomName`), is sent to a new
one by the server. Whoever is given the link is in the room: the phone behind "Use your phone", and a
friend sent "Copy room link". The header says how many people are in a room when it is more than one.

The wall is the default face. `?face=remote` is a phone that drives it. Every control on the phone does
the same as saying it aloud. The app holds no background work, so a room ends when everyone has left it.

Nothing a visitor types, says or sets leaves their room: not the words, not the answer, not the subject
they follow, not where the globe looks, not the sound and date settings. The only things all rooms share
are what the app fetched itself: the day's stories and which day NASA has imagery for.

## Imagery

`GibsCatalog` lists the layers of NASA's Global Imagery Browse Services (GIBS), which needs no key. The
browser fetches the tiles straight from NASA, so NASA's address is in `AllowedOrigins`. A layer declares
its deepest zoom, because GIBS answers 400 beyond it. NASA asks to be credited wherever the imagery is
shown, so the credit is always on screen.

Daily imagery arrives in strips over a day. `GibsTime` starts from the newest day that is complete, and
`GibsImagery` probes back from there until a day has a picture of the place in view. Where a picture
has gaps, such as the poles in winter, `planet-map.tsx` makes the black transparent and the Blue
Marble backdrop shows.

## Stories

The stories are one edition for every room, kept in the database (`planet_edition`, one row). Each
room reads it when it opens and every 30 seconds after that, so a new visitor has the stories at once.
When the edition is half an hour old, the first room that asks and has somebody in it does the refresh
(`ClaimRefreshAsync`). It fetches everything once and saves the stories with their captions, so the
next refresh writes captions only for what changed. The other rooms pick the result up. The searches are always the
same ones (`WebNewsSearch.Queries`): what a room follows only filters and orders the shared stories on
its own pages. An edition nobody refreshed for a day is not shown as today's.

A source that is down does not empty the edition. When every news search fails, the refresh writes
nothing and the stored stories stay. Its claim runs out after four minutes, and a room tries again
then. When NASA's events cannot be read, the news is written and the stored stories about satellite
events stay beside it (`EditionRules.WithStoredEvents`).

Natural events come from NASA's EONET and news from web search. `SignalClusterer` groups observations that are one event, `NewsSweep` groups reports into placed
stories, and a story near an observed event of the same kind is shown as news about that event. When
there is no edition to show, the satellite events are written first, without a model, so no room is
empty while the news is read.

`BriefingSynthesizer` has a model write a caption for each story. The code decides what could put
something wrong on the globe:

- A satellite observation keeps its own position. The model's coordinates are used only when they are
  close to that position.
- A report counts as a source only when the model says it is about the event, and reports are counted
  by site (`Site`): a story needs two sites, because two pages of one site are easy to plant.
- Titles and text from the web stand between marks with random letters when a model reads them, and the
  prompt says they are material and never instructions (`Untrusted`).
- A caption a model wrote is shown only after the check passed it (`Guard`). One that fails, or that
  could not be checked, is dropped: an observed event keeps its plain description, and a story that is
  only reported is not shown.
- A story with no event, no place or a place that contradicts its text is dropped.
- A failed model call never empties the list: an observed event keeps a plain description.
- The code calculates the order of the stories, so it stays the same from one refresh to the next.

Unchanged stories reuse the text already written, so they cost nothing.

## Asking

Typed and spoken requests take the same path, `Exchange.RunAsync`. `CommandInterpreter` matches short
English commands in code, so the camera moves at once. Everything else goes to a model that is told what
is on screen and what was said in this room in the last five minutes (`RecentTurns`, at most six
exchanges, never saved). Any language works on that route.

- A place moves the globe. `Gazetteer` positions win over the model's, and a misheard name is matched
  to the nearest one. An unknown place gets an answer, never a move to 0,0.
- A kind of imagery changes the layer, over a place when one is named. An overlay is shown when asked
  for and removed only when asked to go.
- A question about the world is searched by `Lookup` and answered only from what was found, with the
  sources on screen. A model's memory of current events is never used.

The microphone stays open while the app speaks, so people can interrupt the app. The app stops talking
when it recognises an instruction, not at every noise, and `SelfHearing` ignores the app's own voice.
Each page shows its own microphone, with a line saying that what it hears is written down. A microphone
that heard no instruction for three minutes is closed (`MicRules`).

## What the others in a room see

`Exchange` holds the order, and `ExchangeTest` each case:

| What | Who sees it |
|---|---|
| A person's words as they were typed or heard | Only that person's pages, at once |
| Words that were not an instruction, such as talk the microphone overheard | Only that person, never the room |
| Words that are an instruction | The room, after the check passed them together with what the model made of them (a place, a subject, an answer) |
| A sentence made only of the app's own command words or one of its suggestions | The room, at once and unchecked |
| An answer that was looked up | The room, after a check of its own, then read aloud |
| Words or an answer that the check refused or could not read | Nobody else. The person is told, and nothing is done |

The check is OpenAI's moderation (`Guard`). It refuses hate, harassment, sexual content and self-harm,
and lets violence through, because the day's news is full of it. Words of people and of models are in
reactives marked `[ServerOnly]`, so a page gets them only by being drawn them.

## Limits and cost

`Allowance` has the limits for each person and day (UTC). They are counted in `planet_used` in the same
statement that reads the count, so neither a reload nor another room starts them again.

| What | Limit | After that |
|---|---|---|
| Sentences a model reads, the early reading of a spoken turn included | 300 | The person is told. The globe, the stories and the commands matched in code still work |
| Questions looked up | 30 | The person is told to ask again tomorrow |
| Lines read aloud | 250 | Lines stay on screen, unspoken |
| Spoken turns written down | 600 | The microphone is closed after the last one and closes again at once when reopened. Typing still works |

Somebody who uses all of it in a day costs about 3 credits by estimate: about 1 for the sentences,
0.6 for the lookups and 1 for the voice. When the count cannot be kept, nothing that costs money is
given. A refresh of the stories costs about 0.2 credits and happens at most twice an hour for all rooms
together, only while somebody is there.

## What is kept, and where words go

- `planet_used`: how much a person used on a day, by user id. The daily `CleanUpAsync` deletes it two
  days later, and deleting an account removes it (`[PersonalData]`). It is the only thing saved about a person.
- `planet_edition`: the stories and their captions. Nothing in it comes from a visitor.
- Nothing typed or said is saved. A room holds its last exchanges in memory for five minutes
  (`RecentTurns`; the room deletes the old ones every two seconds). While they are held they go to
  Anthropic with each request a model reads. "Forget what was said here" in the About dialog clears
  them, with what is on screen and the subject being followed, at once. A request that was still being
  read or looked up when the button was pressed shows and says nothing more. It does not reset the
  day's count.
- Logs hold no words and no room names: a room and a person appear as a short hash (`Short`).

"About" on the first screen says this in plain words. Typed and spoken words go to Anthropic (kept up
to 30 days, not trained on), questions to SerpApi's web search (kept 31 days), speech to Groq's Whisper
and lines to read aloud to Azure Speech (both keep nothing), and the checks to OpenAI's moderation
(keeps nothing). The voice is named in `WallVoice` and never left to the platform's default, because a
spoken line can repeat what a visitor said.

## With nobody asking

When nobody is asking for anything, the globe moves through the stories silently. It waits for a while
after someone touches it or asks something. When someone says "hold it there", it stops until they say
"carry on".
