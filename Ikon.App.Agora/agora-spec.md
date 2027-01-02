# Agora

> How the Agora app works today. Read it before changing when the AI speaks, how it makes things or what a room keeps.

Agora is a room where people say what they want and an AI makes it while they watch: a page, a game, a painting
or a text. They can speak up while it works, and it changes course. The AI follows the pace of the
conversation and decides itself when to answer.

## Rooms

Each room is one app instance (`SessionIdentity(string? Room)`, `?room=`). Without a room, the first page offers
a few ideas and an empty room. Picking an idea opens a new room and puts the idea in the message box for the person to send. The room's name can't be guessed,
and it is the only thing that keeps others out. A link never sends a message by itself, so a link from somebody else can't speak for the visitor.
Everyone with the link sees everything said and made there; the Invite dialog
says so. People join as Guest 1, Guest 2 and so on until they give a name, which is kept for every room.
The first person into a new room opened it (`agora_rooms.opened_by`) and is the one who may delete it.

## When the AI speaks

The AI that talks in the room, called the voice in the code, is a live agent (`Voice.cs`) that never wakes by itself. Messages reach its conversation as they arrive, and
only the floor, the code that decides when the AI speaks (`AgoraApp.Floor.cs`), wakes it. The floor uses the turn-taking of `Ikon.Agentic.Live`, described in
`docs/specs/live-agent-spec.md`: a decision model reads the newest message, `TurnRules.Decide` says whether to wait,
speak or stop the work, and `Pace` sets how long to wait and in what tone to answer. When the decision model is slow or
fails, the floor guesses from the words and the silence.

Questions and requests always get an answer. A statement gets one only when it helps. The word under
each message (Noted, Asked, Answered, Steered, Stopped) says what became of it, and pressing the word says why. When the AI ends its
turn without answering a question, the room says so.

## Making things

Work (`Work.cs`) runs in the background, at most two things at a time in a room. Pages and games are HTML, paintings are SVG that the AI draws,
looks at and improves, and texts are written section by section. Pages and games are asked for with low effort, because otherwise the model
thinks for minutes before there is anything to watch.

Before each step the work reads what people said that was meant for it. After each version it waits a little for a
reaction. A request to change something adds a version to it. Every version is kept, and using an
earlier one adds it again as the newest.

Each thing belongs to the person the AI was answering when it started it: whoever wrote the newest message. It goes
when that person deletes their data, also when somebody else had it made again after it stopped. A version counts
against the day of the person who asked for that version: the owner for the first ones, and whoever asked for a
revision for those. A line that says a person's day is used up goes with that person's data.

## Nothing is shown before it was checked

Everything one person or the AI wrote passes a check (`Rules/Guard.cs`, OpenAI's moderation model) before anybody else
sees it. When the check says no, or cannot run, the others get nothing. An answer of the moderation model that names
no category, or gives a score that is not a number, counts as "could not run" and never as a pass (`Guard.Read`).

- **A name** is checked when it is typed and again in each room the person joins. Until it passed they are a guest.
- **A message** is shown to its writer at once, marked "Checking". Only when it passed does it go into the room's log
  and to the AI. One that did not pass stays with its writer, in memory only, with a line saying why.
- **What the AI says** is checked before it becomes a line. An answer that did not pass is replaced by a line of the app's own.
- **A title** is checked before the work starts, because the list shows it at once.
- **A version** is checked when it is finished: a page by its words and its whole source, in pieces, and by the
  pictures it carries as `data:` addresses; a painting by the words written in it and by the picture the server drew
  from it, which is the only form people get; a text as it is. A version that did not pass is
  dropped, the work ends, and the room is told in the app's own words.
- **A picture** (a painting, or one a page carries) goes to the moderation model and is also looked at by a language
  model (Claude Haiku, `Guard.LookAsync`), because the moderation model reads hate and harassment only in text. A page
  keeps at most 8 carried pictures of at most 2 MB each, as PNG, JPEG, GIF, WebP or SVG; any other carried file
  (sound, video, a font) and any picture past those limits is taken out of the page, because nothing checks it. While a first version or a text is being written,
  only the person who asked for it watches (`Watching.SeesUnfinished`); the others see that it is being made.

The check refuses hate, harassment, sexual content, anything sexual about minors, and self-harm. It lets violence
through, because people ask for games with fights. It reads words and looks at pictures: what a page draws with code
alone, on a canvas or as a picture its script puts together, it does not see.

Of what did not pass, a message stays on its writer's page. A name, an answer of the AI and a version are shown to nobody.

The log (`RoomLog`), the made things, the drafts and the waiting messages are `[ServerOnly]`: a browser gets only what
its own page was drawn with. Rows from before the check existed (item schema 1, lines without `checked`) are never
loaded, and go when their room expires. Things from before pages were cleaned and pictures were looked at (item
schema 2) are held back when their room loads until `CheckOldAsync` has cleaned the pages, taken out the pictures they
carry, and checked the paintings as new ones are. A name kept the old way is checked and moved to `agora_names` when
its person next joins a room.

## What the AI writes is not trusted

A made page is kept from the app and from the network in three layers. `preview-frame.tsx` explains each part.

**The frame.** Two sandboxed frames without same-origin access, so the page cannot read the app, its cookies or its
session, with a content policy that allows no address, in the page and in the frame around it. So nothing is loaded
or sent, and the page cannot move itself to an address by a link, a form or a script. The sandbox refuses new
windows, downloads and moves of the app's page. WebRTC, which a content policy does not cover, is taken away by the
only script the policy lets a page start with (`START`), which then runs the page's own scripts.

**What no policy covers.** A content policy has no say over the hints that ask a browser to look up, connect to or
fetch an address ahead of time (`<link rel="dns-prefetch">`, `preconnect`, `prerender`). In Chromium a script that
added such a link got a connection out, and with `prerender` a whole request. So a made page gets no `<link>` at all:

- The server reads each page as a browser does (`Rules/MadePage.cs`, with AngleSharp, never by searching the text)
  before it is checked and kept, and takes out every `<link>`, `<base>`, `<meta http-equiv>`, frame, `<object>`,
  `<embed>`, `<noscript>`, `ping`, every address that is not a part of the page itself (`#…`) or a carried picture,
  and in styles every `url()` and `@import` that points elsewhere. The frame does the same again with the browser's
  own reader. A draft is cleaned the same way each time it is shown.
- `START` gives a script that asks for a `<link>`, a `<base>` or a frame an element that does nothing, and cleans
  every piece of HTML text that a script turns into elements. Where the browser has Trusted Types, the policy makes
  that cleaning the only way in. Elsewhere `START` wraps the same functions itself.
- A link out of the page loses its address right after a script adds it, before anybody can press it.

**What is measured and what is not.** `test/frame-probe/` holds a page that tries every way out named here, a
listener that writes down each connection the browser makes, and the steps that run them. In the browser that
`ikon browse` drives (Chromium) no try gets out and the listener stays empty. Not measured: Firefox and Safari; a
look-up of a host name alone, which leaves no trace the probe can see (the probe shows only that a script gets no
element that could ask for one); and what a browser does when a person begins to press a link in the moment before
its address is taken away. A browser without Trusted Types relies on `START` knowing every function that turns
text into elements. So the app does not promise "no network at all": the About dialog says the pages are kept from
loading or sending anything, that this is tested in Chrome, and that nobody should type secrets into a made thing.

A page keeps its own scripts but they run after the page is read, and a 3D game gets three.js (with
`OrbitControls`) from the frame instead of a CDN. `onclick` and the other handler attributes work, also on elements a
script adds later. A draft is shown with nothing in it running. Keep it that way: never render what the AI wrote in
the app's own page.

The painting renderer removes every link from a painting before the server draws it, so the server fetches nothing.

## Limits

One person gets, per UTC day (`Rules/Allowance.cs`, counted in `agora_use` in one statement with the check):
150 messages, 6 versions (a text counts as one; a version is at most 24,000 tokens, and one that is cut off there is
not kept), 5 name changes and 60 name checks on joining. A room makes two things at a time. When a day is used up the person is told calmly which kind ran out, the AI says so
when asked for more, and everything made stays open. A message that is not taken because the day is used up goes back into the message box with its files. Deleting one's data does not reset the count.
A day at its worst costs about 5 credits: 6 versions at their longest are about 2.7, and 150 messages with their
answers about 2.2. The look at a version's pictures is one short call to a small model and adds well under 0.1. An ordinary long evening is nearer 1.5.

Guests are each a user of their own, so the count per person does not stop somebody who keeps coming back as a new
guest. The platform's daily cap for all guests of the app is what stops that.

## What a room keeps

`Store.cs` keeps the made things, their versions and the conversation in the app's database. The work changes only
lists in memory, and one writer saves the difference. A room that starts again loads them; work that was running is
shown with the versions it finished. A room that could not be loaded is not saved, so its stored contents are never overwritten.
A room loads its newest 1,000 checked lines, and numbers new lines after every stored one.
What people see is saved only once it passed the check: a waiting message, a draft and a text being written are not
saved, and neither are the words that steered a thing (the thing names those messages by id, running work reads their
words from the room each time, and a version's note says "Followed 2 messages"). One thing is saved unchecked: a
thing's brief, the AI's own summary of what was asked, which can repeat people's words. Nobody is shown it; only
the AI reads it, when the thing is revised. It goes with the thing.

## Deleting and expiry

`AgoraApp.Forget.cs`. **Delete my data** is in the About dialog, on the first page and in every room, for guests too,
and runs the same code as the deletion of an account: the person's messages in every room, what the AI said to them
(an answer often repeats their words), the things made at their request, and their name. What others asked for
stays, and a room they opened stays for the others without an opener. **Delete this room**, for the person who opened
it, deletes everything said and made in it. The link then opens an empty room.

A running room holds its contents in memory, so a deletion first writes down who deleted and when (`agora_erased`,
by a hash of the user id), which every save checks in the same statement, then deletes the rows, then tells the
running rooms (`SomebodyDeleted`). Each room drops what it holds of that person and gives the AI a fresh memory.
Clearing the AI's memory does not stop the work that is running for other people (`StartOwnWork`); an answer the AI
was giving at that moment is cut off, and the room says that it did not answer.

A check takes a while, so something can finish its check after its person deleted their data. Everything therefore
carries the time it began: a message when it was sent, an answer and a started thing when the person they answer
wrote, a name when it was typed. What began before the deletion is dropped when its check ends: in memory
(`Forgetting.Drops`, `RoomLog.Add`) and in the statement that saves it, so it holds across rooms.

If the database fails while a room is being deleted, the room stays whole and the person can try again: the rows
are deleted first and the memory is cleared after.

Names are kept in `agora_names`, with the time the person last joined a room. Every night (`CleanUpAsync`) rooms
that nobody used for 90 days are deleted with everything in them, and so are the names of people who joined no room
for 90 days, and names still kept the old way that were given more than 90 days ago. A day's counts are deleted on
the second night after that day. The database's backups hold deleted rows for seven more days.

## Where words go

The About dialog says it in plain words: messages and attached files go to Anthropic's Claude (kept up to 30 days,
flagged calls up to two years), to the decision model Jev through OpenRouter (kept for as long as the company that runs the model decides)
and to OpenAI's moderation model (keeps nothing). None of them trains on them. The pictures of a made thing go to
OpenAI's moderation model and to Claude, which looks at them.

Logs name a room by a short hash (`RoomTag`), because the room's name opens the room, hold no words people wrote
and no file names, and of an exception only its type.
