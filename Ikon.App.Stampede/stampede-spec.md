# Stampede

> How the Stampede app works today. Read it before changing the rules of a round, what a phone sends and hears, what the commentator may say, or what is checked, counted and kept.

A crowd game for a hall of phones and one big screen, for events. The big screen shows a code, everybody scans it and becomes one animal in a herd, and four short crowd games follow one another while a commentator calls what happens.

## Rooms and screens

Each hall is an instance of its own, chosen by `?room=`. A room's name is a code of five letters and numbers that the app makes; anything else in the address is shown as "No hall here" and is never put on a screen. A room is a hall once somebody has opened a big screen in it (`Herd/Door.cs`): a phone that comes before that, such as one with a mistyped code, reads "No hall here" too and gets no animal, and is let in when a big screen opens the room. The page without a room shows a herd of 140 computer animals playing the show over and over, and offers to host a stampede or to join one by its code.

- `/screen?stage=1` is a big screen. Its path is a surface of its own in the config (`screen`), the only one that opens a media connection, because only a big screen hears the voice. The phones and the first page open none, so a hall holds more of them. The person who opens the first big screen of a room is its host (`_host`), and only the host's big screens have the controls and the voice. Other big screens only watch.
- Every other page in a hall is a phone. It gets an animal the moment it arrives, without a button and without a name, so a hall can pour in. Arriving waits for no database and no AI (`Arrive`).
- "Play here" gives the person at the host's big screen an animal that the keys steer, so one computer is enough to try a show. "Add 100 animals" adds computer animals, up to 400.

A person is known by user id, and a visitor who has not signed in keeps theirs in the browser, so a phone that reloads comes back to the same animal and its points. An animal waits a minute for a person whose page has closed. A herd has at most 600 animals. In a full herd a person takes the place of a computer animal, and when the herd is full of people a phone reads "The herd is full" and can try again. A herd, its names and its points live only in the memory of the room. A room that no page has open stands still, and after a minute it lets its herd go and is a lobby again (`Show.Idle`), so whoever opens it next does not find the last herd. Its host stays.

## The show

`Herd/Show.cs` owns every clock, round and score, and steps 20 times a second whatever the pages do: lobby, then for each round an introduction of 6 seconds, the round, and its result for 8 seconds, then the end. A hall's show waits at the end for its host. The rounds are in `Herd/Rounds.cs`, in this order:

- **The Run**, 28 seconds. The herd runs to the right through eight fences, each with one gap. Every phone steers up or down, and the herd goes where the average of all phones steers it. The average of many phones hardly wavers, so the gaps are narrower for a bigger herd (`Run.Narrow`): full width up to 20 animals, down to 35 per cent of it from about 250. Computer herds get through about 6.7 of 8 gaps with 20 animals, 6.4 with 60 and 5.2 with 300. Each team gets up to 60 points for the gaps the herd got through and up to 40 for how much of the time its own people steered the right way.
- **The Rope**, at most 30 seconds. Red and Gold pull against Blue and Green by tapping. A side pulls with its taps for each person, so a smaller side is not weaker. A side that pulls the knot over its line wins at once.
- **The Beat**, 35 seconds. Everybody taps on a beat of 100 a minute. A tap counts when it is within 100 milliseconds of the beat. In the middle the drum stops for 16 beats and the herd has to keep the beat by itself. A team's points are how many of its animals were on the beat, in per cent, averaged over the beats that count.
- **The Muster**, at most 30 seconds. Every phone shows its team's colour, and people have to find each other. A team is complete when 70 per cent of it hold their phones at the same time for two seconds. The teams get 100, 75, 55 and 40 points in the order they came together.

A phone that has sent nothing for eight seconds is in a pocket: its animal is left out of every count, so it weakens nobody (`Show.IsAwake`). A page says that it is seen every three seconds, and stops when it is hidden.

What a page could gain by lying about is limited on the server (`Show.Hear`): input that names another round is dropped, and at most three inputs from one person count in any second (`Show.MostInputs`), whoever sends them. A person's taps are the highest count that a page of theirs has told of, and never more than 12 for each second since the round began, however many messages or pages say so. The beat round takes one tap for each beat, only for a beat that is on now. How far a tap was from the beat is measured on the phone against the phone's own picture of the beat, so a slow connection costs nobody points; a phone that lies about it can only raise its own team's share.

The computer animals (`Herd/Crowd.cs`) play like a crowd: most do the right thing a little late, some do nothing and a few do the wrong thing. The tests measure them: a crowd of 60 gets through about 6 of 8 gaps and a hall of 300 about 5, neither side of the rope is favoured, about 60 per cent are on the beat, and two or three teams find each other.

The numbers of the rounds that the pages draw from (the fences, the beat, the share of a team that has to hold) are in `Herd/Rounds.cs` and again in `frontend-node/src/lib/stampede/wire.ts`, and the two must match.

## What travels, and how much

The game has to stay smooth with hundreds of phones on one server, so nothing is sent per person to everybody.

- A phone sends `HerdInput` while a round is on and something changes, once a second when nothing does, and every three seconds between rounds: its steer, its taps so far, whether it holds, and its last three taps of the beat. In every round two messages are at least 350 milliseconds apart, which is under three a second, however the thumb moves (`hands.ts`): what changes sooner goes with the next message. Each message is complete, so a lost one costs nothing. The server never sends these on, and counts at most three from one person in any second.
- The server sends `HerdState` to everybody: the phase and its clock, the herd's size, the scores and the round, in 36 to 60 bytes that name nobody (`Herd/Wire.cs`). Big screens get it 10 times a second while a show is on. A phone draws no herd and keeps the time itself, so it gets every fourth one, and a new phase at once. While everybody waits, in the lobby and after the show, it is sent twice a second.
- The big screens also get `HerdRoster`, the whole herd with each animal's team and kind and its name if it has one that passed the check, at most twice a second while people arrive. A big screen places and moves every animal itself from the state, so the server sends no positions.
- When a round ends, `HerdTally` carries everybody's points in one message, four bytes for each place in the herd, and each phone reads its own place. It also names the places of the three animals with the most points. A place can change hands, so while a result or the end is shown the big screens get it again with every `HerdRoster`, and a big screen shows one of the three only while the same animal stands in its place.
- A phone's page is drawn once from its own animal (`_mine`) and is not drawn again when the game moves: everything that changes arrives as the messages above.

Measured on one machine with `devices/crowd`, a program that joins a local run as separate phones and plays the rounds. Each of its phones moves a thumb 40 times a second in the Run, taps the rope press by press, taps each beat at its moment and holds in the Muster, and paces what it sends as the page does. With 300 phones: all joined, a step of the show took 0.05 milliseconds on average and under 10 at most, and each phone sent 2.85 inputs a second all through the Run and the Rope and never more than three in any second, so the server heard about 860 a second. It used about a third of one processor during a round and a fifth between rounds, and each phone heard a state every 400 milliseconds (95 per cent within 450). With 508 phones a step took as long, the server heard about 1,410 inputs a second in the Run and used about two thirds of a processor during a round, and 23 of the show's 127,000 inputs arrived bunched so closely that they were the fourth of their second and did not count. Other programs were building on the machine during both runs, and an earlier run with 300 phones used half a processor. The local run limits how fast clients sign in, so 300 took 35 seconds to join, and of 600 only 508 got in before the round began. The big screen drew 300 animals at 60 pictures a second. The phones were SDK clients, which open no media connection on either surface, so what the phones' own surface saves in a browser is not in these figures. A hall runs on a server with two processors and 2 GB (`ComputeProfile` on the app class, `standard-8`, which `ikon app shape list` offers to this app); 300 phones need between a third and half of a processor. One instance holds a hall; a second instance of the same room would be another herd, so `MaxShards` stays 1 and a phone that finds the server full reads "This hall is full".

Hundreds of phones in a hall often share one network address. `GuestInstancesPerAddress` is 400, which lets 1,600 new visitors from one address in ten minutes.

## The commentator

Everything that may be said begins as a fact in the rules (`Herd/News.cs`), and no AI decides what has happened.

- Each piece of news has ready lines (`Herd/Caller.cs`) that need no AI. They are on the big screen in the same moment, except the line that opens a round, because the card of the round is shown then.
- After each of the first three rounds and at the end, a language model writes one more line from a sheet of the rules' numbers: the result, the points and the size of the herd. The sheet has no name that a person typed. The line is held against what the rules know (`Caller.Holds`, `Caller.TruthOf`) and dropped when it has a number that is not on the sheet or a number written in words, which can't be compared, when it calls a round perfect or dreadful that was neither, speaks of a draw that is none or puts a team in front that is not, when it does not pass the safety check or the check could not run, or when the next round has opened meanwhile.
- A voice says the lines on the host's big screens, one at a time. A new line takes the place of one that still waits, unless the waiting line is about something more important (`Line.Weight`). News that has grown old (2 to 7 seconds) is not said. A line that is being said is cut off only when it takes longer than 9 seconds or when the host ends the show.

When the model, the check or the voice fails, the ready lines go on in writing. In a show with the "Voice" switch off the commentator has only the ready lines and calls no AI. Names are still checked by AI.

## Names

An animal is called by its kind and its place, such as "Zebra 42", until its person sends a name. A name goes to the big screen, so it is checked first (`StampedeApp.Checks.cs`): by a moderation model and by a language model, because the first hardly reacts to a bare name. The language model has to give a verdict on every name, and a name that it said nothing of was not checked (`Fitness.Read`). Names that wait are checked together, up to 40 in one go. The language model reads them all in one call, and the moderation model gets one call for each name. A name that is refused, or that nobody could check, is not shown, and its person reads why. An answer of the moderation model without any score, or with a score that is no number, has checked nothing (`Fitness.IsFit`). What a person types is cut to 14 characters (letters, digits, spaces, hyphens and apostrophes) before anything reads it (`Names.Clean`).

## Limits

For each person and UTC day (`Herd/Allowance.cs`, counted in `stampede_used` in one statement before the paid call): 10 shows with a voice, which count for the host and cover the written lines, their checks and the voice, and 5 name checks. A show has at most 45 spoken lines and 6 written ones. One whole show with a voice was measured at 0.029 credits (0.026 for the voice, 0.002 for the written lines), so a host's worst day, ten shows, costs about 0.3 credits. A name check costs about a thousandth of a credit. After the day's shows the commentator goes on in writing, and after the day's names the animal keeps the name it has; each message says which of the two has run out. A room also checks at most 1,500 names a day, counted in its memory, as a second stop. A name counts for the room only after it has counted for its person, so somebody whose own names are used up can't use up the room's. A count that the database does not answer within 3 seconds is given up (`Keeper.Patience`): the show starts without a voice, and the name is not checked.

## What is kept

- `stampede_used`: how many shows with a voice a person started and how many names they had checked on a day. Deleted the night after.
- `stampede_forgotten`: a hash of the user id and the time of a deletion, deleted the first night after it is a day old.
- Nothing else. Names, animals and points are never stored, and the app has no value that the platform saves for a person.

The tables are made when something first uses them, so a hall opens also when the database can't be reached, and then plays without new names and without a voice.

"About and your data" is on the first page, in the lobby of the host's big screens and behind "Name" on every phone, for guests too. It says where names and lines go and has "Delete my data". That and the deletion of an account (`EraseUserDataAsync`) share `ForgetEverywhereAsync`: it takes the person's animal out of the herd with its name and points, writes the mark, and tells every other room, which does the same. A room that was cut off and may have missed the message reads the marks of its people. A name that was being checked when its person deleted their data, in whichever room, is dropped: the check reads the marks before it shows anything. The day's counts stay after "Delete my data", or deleting would lift the limit. When the account is deleted, the platform deletes them too. Somebody who is out of the herd can join again, as a new animal.

The models: Gemini 3.8 Flash reads names, OpenAI's moderation model checks names and written lines, Grok 4.20 writes the lines, and Gemini 3.8 Flash Lite TTS speaks them. None trains on what it gets (`ikon model list` shows each model's terms; read them before changing one). Names go only to the two that check them. The log has counts and a random mark for the room (`RoomTag`), never a code or a name. Of an error it has only the type, because an error's message can quote what a model was sent.

## The picture

`frontend-node/src/lib/stampede` draws both screens. `stage.ts` draws the big screen on one canvas as a sheet of kraft paper, `animals.ts` cuts the eight animals as rubber stamps from plain shapes and prints them in the ink of each team, and `pad-view.tsx` is the phone: one control for the round that is on. `clock.ts` sets a page's clock by the server's steps, which is what the drum, the countdown and a tap of the beat are measured against. All sounds are made in the browser (`sounds.ts`). No ready pictures or models are used.
