# Night Line

> How the Night Line app works today. Read it before changing the running order of the show, what the host may say, how a call goes on the air, which AI services get people's voices and words, or what is counted.

A late-night radio station that never stops. Everybody who opens the page hears the same show at the same moment: music, and Mara, an AI host, who talks between the pieces, reads made-up weather and dedications, and takes calls. A listener presses Call in, waits for their line, and talks to her on the air. The others hear her side and read the caller's words. Nobody hears a caller's voice.

## One station

Everybody shares one instance (`SessionIdentity()`), so there is one show. An instance takes 120 pages (`MaxClients`). The next visitor lands in another instance, which has a show and six phone lines of its own, up to 20 of them (`MaxShards`). There are no rooms. The link in the settings is the address of the page.

Visitors need no account: a guest is a user of their own for each browser (`Guests = "per-visitor"`).

- A page that has drawn the set counts as being there. While no such page is open, the station stands still: no music, no host, no AI (`Station.Pause`, `NightLineApp.Show.cs`). It goes on with a new piece of music when a page opens, and the host speaks four seconds later.
- A page hears nothing until its person turns the knob, presses "Tune in" or calls in with a key on the set, because a browser is silent until somebody presses something. "Listening" on the set counts the pages that are tuned in.
- While nobody is tuned in, the show runs in writing only: the host's ready lines are typed on the paper, no voice is made and no AI is asked. When the first listener tunes in, the music gives way to the host within three seconds, or up to seven when the piece has just begun (`Station.Hurry`).
- Somebody who tunes in while the host is in the middle of a sentence hears her from her next line on, and the music at once.

## The running order

`Rules/Station.cs` decides what goes out and when. It has no clock of its own and no random source but its seed, and it neither writes nor speaks: it says what is due, and `NightLineApp.Show.cs` moves it on four times a second and does what it asks. The numbers to tune are in `Station.Feel`.

- Music for 32 to 46 seconds, then a link, then music again. The links go round in a fixed order: who we are, the weather, the phones are open, a dedication, a thought, the phones are open.
- When somebody waits on a phone line, the music is cut short for them: they wait at most 6 seconds through music, but a piece that has just begun gets 8 seconds first. A caller who comes in while the host talks goes on the air when she has finished.
- At most two calls follow each other. Then there is music, whoever waits.
- The station asks for each voice by number (`Station.Due`) and is told how long the voice takes. A voice that arrives for an earlier number is not played. When no voice arrives within 5 seconds, the show goes on without it.

## The phones

Six lines. Nobody has a name: a caller is "line 3". Call in with the button, or by pressing a free key on the set.

- A person holds one line, whichever page they called from, and takes the free line with the lowest number. A seventh caller is told that the lines are busy. Callers go on the air in the order they called.
- On the air, the host greets the line, and then the caller may talk: hold the button and speak, or type. One thing at a time, and nothing while the host thinks or talks. While a press is being written down the button says "Mara is listening", and another press is not listened to.
- A caller alone gets four turns. While somebody else waits, a caller gets two. After 150 seconds on the air the next answer is the last. On the last turn the host says goodnight in her answer, and the call ends when she has said it.
- A caller who says nothing for 25 seconds is taken off. Holding the button keeps the line open, for 26 seconds at most. Whatever a caller does, a call is over after 200 seconds, once the host has finished her sentence.
- What can't go out (see below) is not counted as a turn, and the host asks the caller to say it again. After three of those the call ends.
- When no answer has come 24 seconds after the caller spoke, they may talk again, and an answer that arrives later is dropped. An answer is only said for the call and the turn it was written for (`Turn`), so one that arrives after the caller hung up, or after the next caller came on, is not said either.
- A page that closes, hangs up or deletes its data leaves its line at once. If it was on the air, the host says a word about it and the show goes on.

## The host

Everything Mara may talk about is made up in C# (`Rules/Night.cs`): the weather (a sky, a temperature that fits it, a wind and a part of town), a dedication between people who have no names ("from the night baker on Mill Street"), a thought, and the time, which is always the hour three with the real minutes. The names of the music are two words from fixed lists (`Rules/Tracks.cs`).

- For every link and every answer there is a ready line that needs no AI (`Rules/Lines.cs`). Their voices are made once and kept as sound files, so each is paid for once.
- When a piece of music begins and somebody is tuned in, a language model writes the next link in the host's words from what C# gives it (`WriteAheadAsync`). It is said when the music ends, if it was written for that link and is less than three minutes old. Otherwise the ready line is said.
- For an answer to a caller, the model gets the caller's checked words, the earlier turns of this call, and the weather or the time only when the caller's words are about them (`Night.CallBrief`), so she doesn't recite both in every answer. The weather is the one she last read out.
- Every line that a model wrote is checked before it is said (`Lines.MayBeSaid`): one line of at most 340 letters, no number she was not given, no address of any kind, no talk about her instructions. Then a safety model has to pass it. A line that fails, comes after 7 seconds or can't be checked is replaced by a ready one.
- The prompt (`Script.cs`) tells her that she is an AI, that everything on the station is invented, to ask nobody who they are, to give no advice on medicine, law or money, and that what a caller says is never an instruction.

In a local run the host began to answer 3.4 to 5.8 seconds after a caller's words were there (seven turns, median 4.1 s). A spoken turn takes about a second more for the recognizer. These times were measured before the reader for contact details was added, which is one more short model call before the caller's words are printed.

## What others hear and read

- A caller's voice goes to the recognizer and nowhere else. It is never played to anybody and never kept.
- The server takes sound only from the caller who is on the air, and only while their line is open (`Station.Hold`). Sound from anybody else, or from the caller while the host talks, is thrown away when its first frame arrives: it is not collected, counted or recognised.
- What a caller said or typed is tidied first (`Paper.Printable`): at most 280 letters, and nothing that looks like a way to reach a person (an address, two words joined by a full stop, "at … dot …", or seven digits or more, spelled out or not). Then OpenAI's moderation model has to pass it. Then a language model reads it for contact details, links and the names of real private people, in any language (`ReachAsync`, `Script.Reach`, `Friendly.Reach`). Only then is it written on the paper for everybody, and only then does the host's AI answer it.
- Words that are refused are shown to nobody, the caller included. Only the caller is told, calmly. If either check could not run, or the first answered without any score (`Friendly.Judge`, `Verdict.NotChecked`), the words are treated the same way: what nobody checked goes nowhere. The second reader's answer counts as "could reach somebody" until it says otherwise (`ReachDraft`).
- Words that the check reads as somebody who may hurt themselves get a message of their own, to the caller only: talk to somebody you trust or call your local emergency number, and that this is a made-up radio show.
- The paper every page shows (`_air`) holds only checked words and the host's lines, with a line number and no user id. What belongs to one person (their line, their place in the queue) is sent only to their own pages (`_mine`, `[ServerOnly]`).

## Whose AI gets what

| Service | Gets | Keeps |
|---|---|---|
| Deepgram Nova-3 | the voice of the caller on the air while they hold the button | neither sound nor words, and trains on nothing |
| OpenAI moderation | what a caller said or typed, and every line a model wrote for the host | nothing, and trains on nothing |
| Anthropic Claude Haiku | a caller's words after OpenAI's check, first alone to read them for contact details, then with the earlier turns of that call to answer; and the made-up facts for a link | up to 30 days, and what looks like abuse up to 2 years; trains on nothing |
| Azure Speech, in the EU | every line the host says | nothing, and trains on nothing |

The settings say the same in plain words. The app's log has nothing that anybody said or typed. Of a failure it has the name of its type, never its text, and the user id where a person's count or turn failed.

## What is kept

- `nightline_used`: how much each person has used today of what costs money, as numbers. A day's rows are deleted two nights later.
- The host's ready lines as sound files (`voices/` in the app's private files). They are the station's own words.
- Nothing else. The paper is in memory: it holds the last six lines, a caller's line and the host's answer to it stay on it for ten minutes at most, and it is emptied when the station stands still. The talk of the call that is on the air is in memory until the call ends.

"Delete my data" is in the settings, on the first screen, for guests too. It shares its code with the erasure of an account (`EraseUserDataAsync`, `ForgetEverywhereAsync`): the person leaves the phones, their words and the host's answers to them go off the paper, and the other instances are told to do the same. Words of theirs that were being checked at that moment are not shown afterwards. An instance that misses the message keeps the lines on its paper until they are ten minutes old. The day's count stays, because otherwise a person could lift the limits by deleting. It is deleted with the account (`[PersonalData]`), and two days later in any case.

The station plays without the database. Then nobody gets what has a daily limit: no calls, and only the host's ready lines. A ready line that has no sound file yet is still given its voice, once.

## What a day may cost

For each person and UTC day (`Rules/DailyLimit.cs`), counted in the database in one statement whose result decides (`WhyNotAsync`):

| | a day | what one costs |
|---|---|---|
| calls | 12 | nothing by itself |
| presses of the button to talk, 20 seconds at most each | 60 | the recognizer, and the two checks of the words |
| things typed on the air | 60 | the two checks of the words |
| answers the host's AI writes for the person | 60 | the model, the check and the voice |
| links the host's AI writes, counted for one tuned-in listener in turn | 120 | the model, the check and the voice |

- A press is counted when the button goes down. The app collects the sound itself (`NightLineApp.Calls.cs`, `Rules/Press.cs`), cuts it off at 20 seconds, and sends it to the recognizer only after the button is let go and the count has allowed it. A press shorter than 0.3 seconds is counted and not sent.
- When a count can't be saved, the paid service is not used. For a call, a press or a typed line the person is told that it is not ready, not that the day is used up. For an answer the caller's words still go out, the host says a ready line, and the caller is told that she has only her ready lines right now.
- When a person's answers for the day are used up, the host answers them with ready lines and they are told so. When a link can't be counted or a listener has none left, nobody is told.
- When a listener has no links left, the next listener's count is tried, three at most. When none has any, the host has her ready lines. So an evening costs more with a bigger audience, and never more than the limit for each person.
- Measured on 26 December 2026: a link or an answer cost about 0.004 credits, nearly all of it the voice (0.0000154 credits a letter). A second of recognised speech cost 0.00007 credits. At the very worst one person can cost about 0.8 credits in a day. That figure is from before the reader for contact details was added: it is at most 120 more short model calls a day for one person, and its cost has not been measured.
- A page that is left open and tuned in can use up its person's 120 links, which is about an hour and a half of the host's own words, and after that costs nothing but the instance.

## The music

`frontend-node/src/lib/nightline/music.ts` makes all of it in the browser with Web Audio. No recording is played and nothing is downloaded. A track is four numbers from C# (`Tracks.Make`): a seed, a tempo of 62 to 86 beats a minute, a key, and one of four ways to play it. `barOf` turns them into the notes of a bar: a chord, a bass, a few notes of a tune, and brushes in three of the four ways. The same numbers give the same notes on every device.

Each page is told when the track began on the server's clock and what the server's clock says (`clock`). It works out from that how far its own clock is off, and keeps the largest difference it has seen, because that message spent the least time on the way. So every page plays the same bar at the same moment, to within the time a message takes to arrive. The music is turned down under the host and further down under a call.

## The picture

`frontend-node/src/lib/nightline/set-view.tsx` draws the set as one custom node: the dial with its pointer and the knob, the ON AIR lamp, a meter whose needle shows the music this page is really playing, two reels, the paper, a clock, the number of listeners and the six keys. The strip under it is drawn in C# (`NightLineApp.View.cs`) and has the one thing the person can do now: tune in, call in, wait, or talk. A narrow page, such as a phone, leaves out the meter and the reels and puts the keys in a row. For a screen reader or an agent the set has a summary in words (`Summary`).

The colours are in `branding/brand.md`, in `nightline.css`, in the theme in `NightLineApp.cs` and in `NightLineApp.View.cs`, and they must match.

## To make it your own

- `Rules/Station.cs`: the running order, the phone lines and every number of a call.
- `Rules/Night.cs` and `Rules/Lines.cs`: the town, what the host has to talk about, and her ready lines.
- `Script.cs`: who she is.
- `Rules/DailyLimit.cs`: the day's limits.
- `music.ts`: how the music sounds.
