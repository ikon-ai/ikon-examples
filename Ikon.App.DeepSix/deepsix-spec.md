# Deep Six

> How the Deep Six app works today. Read it before changing how the boat behaves, what a mission may be, what the captain may say, or what is kept.

Up to four people work the stations of one small submarine, which everybody sees cut open, and a captain with a voice tells them what he wants as things go wrong. He sees everything and touches nothing, so the crew has to talk.

## Pages and boats

The page without a room is for one person: each window has a boat of its own, and one instance serves up to 24. In an address with `?room=` everybody shares one boat.

- A wide page shows the boat with the open station beside it. A narrow one, such as a phone, shows only its station, and the boat when the dive is over.
- `?stage=1` makes a page the big screen of its room: the boat, a code to scan, and no station. Any page becomes one from the "Dive with friends" dialog. The code to scan is shown while fewer than four people are on board.
- `?mission=` starts a boat with a certain mission, and `?log=` opens the log of a dive. A value longer than 40 characters is not looked up: the log page says that the log is gone.
- A room holds 24 pages (`MaxClients`, `Rules/Room.cs`), big screens included. A 25th lands in another instance of the room, with a boat of its own, and the invitation says that the boat is full.
- When the last page leaves a room, its dive is over. Whoever comes next begins a new one.
- On a wide page with a mouse, the keys work the open station, for somebody who dives alone at a computer: 1 to 4 open the stations, and the plate lists the rest under its controls (`keys.ts`). They do nothing while a dialog is open or somebody types.

In a local run, `?pace=` makes the dive run up to 20 times faster, for looking at an ending without diving for six minutes. A deployed app ignores it.

## Stations

Helm (depth and heading), Engine (the reactor and who gets its power), Sonar (listen and say what is out there) and Repairs (leaks, fires and the pump). Nobody has a name: a person is their station.

- A station that no person has is worked by a computer hand (`Rules/Crew.cs`), so a page that nobody touches still dives.
- The first touch of a free station's control takes it. One person alone holds one station at a time and takes another by touching it. Two or three people hold up to two each, and with four or more it is one each. A person who takes one more than that lets go of the one they took first. The limit is only looked at when somebody takes a station, so whoever already holds two keeps both until they let go or take another.
- A person who has not touched their station for 25 seconds gets a computer hand until they touch it again, and the captain calls them once. A hand that holds a lever which springs back (ballast, wheel, vent, patch, douse) counts as there, however long it holds it.
- A computer hand does not act on what sonar has not named. The helm steers by the chart, and the chart has only what sonar has named.

### Beginning again

`Rules/Restart.cs` decides who may begin a boat's dive again, with the same mission or another.

- While a dive is going on: the person who began it, at once. Anybody else only asks, and every page of the boat shows the question. Pages that are not big screens have Yes and No. The dive begins again when everybody on board has said yes. One no ends the vote, and so do 20 seconds. Whoever leaves no longer has to answer.
- Anybody may begin a dive again when it is over, or when it began by itself on a boat nobody had touched. Somebody who is alone on board may do so at any time.
- A big screen has no vote.

The stations need each other. Sonar hears the patrol boat and the helm has to slow down. The engine decides whether the pumps that repairs needs get power, and pumps are loud. The wreck is only "somewhere ahead" for the helm until sonar names it.

## The dive

`Rules/Dive.cs` decides everything that is true about the boat, 20 steps a second, with no clock of its own and no random source but its seed. The numbers to tune are in `Dive.Feel`.

- **Depth.** Ballast tanks, the weight of water that has come in, and the planes, which only work while the boat moves. Water in the bow pulls the bow down.
- **Hull.** Below the safe depth (200 m for a sound hull) the hull weakens and may spring leaks. At the crush depth, or when nothing is left of it, it gives way. Both depths shrink as the hull weakens.
- **Power.** The reactor makes what the rods ask for. Motors, pumps, hydrophones and air scrubbers each ask for a share. What the reactor lacks comes from the battery, and with a flat battery everybody gets less. On the surface a diesel charges the battery.
- **Heat.** The reactor heats with the square of its power and trips at 100, for 22 seconds. Venting cools it and is loud.
- **Air.** The crew uses it up, scrubbers with power restore it, fire eats it, and the surface refills it. A minute after the mission's time the scrubbers are spent.
- **Time.** Three minutes after the mission's time the dive is called off wherever the boat is (`Feel.Overtime`), also on the surface, where the air never runs out. So every dive ends: surfaced, lost, or out of time, after eleven minutes at most.
- **Water.** A leak lets in more the deeper the boat is, into one of four compartments. The pump empties the compartment it is set to, with the power it gets, and a hand pump works without power. A patch needs the repairs hand to be there and to hold it.
- **Sound.** Speed, pumps, the vent, repair work and a ping make the boat loud. A patrol boat hears it by loudness and distance, less through the layer of cold water, and then comes after it and drops a depth charge every 11 seconds while it is within 260 m. Every charge weakens the hull, and each has an even chance of holing it. The boat's own noise also deafens its hydrophones.

The server sends every page the whole state 20 times a second (`DiveState.tp`, written by `Rules/Picture.cs` and read by `state.ts`), and what happens as cues (`DiveCue.tp`). A page sends what a hand moves (`StationInput.tp`), shows its own move at once, and after half a second shows what the server says again. The page only draws. It decides nothing. When a dive is over, its last state goes out twice a second, so a page that opens then sees the end too.

## Missions

A mission is a small record (`Rules/World.cs`): legs to travel, things in the sea, what breaks when, and the weather. The three ready ones (`ReadyMissions`) need no AI: find a wreck and hover beside it, creep past a patrol boat under the cold layer, and charge the battery on the surface in a storm.

For a new one a language model fills in a form (`MissionDesign`): the goal, the length, how deep, how much trouble, whether there is a whale or rocks, and two words for the name from fixed lists. A person's wish reaches the model only as a wish, and is not kept. `MissionMaker` builds the dive from the form, `MissionRules.Check` brings every number within its limits, and `Proof.Repair` has a steady computer crew dive it five times. A mission they do not all survive within eight minutes is made easier step by step: a shorter route when the crew ran out of time, the biggest hazard taken out when the hull gave way. One that cannot be saved is refused. A stored mission is checked again when it is read.

Measured with 400 dives each: the steady crew survives all three ready missions, in five and a half to seven minutes. A careless beginner crew (slow to look, fast and loud, 30% of its looks wasted) survives the first mission 9 times out of 10 (361), the storm always, and the patrol boat 2 times out of 3 (273): it is heard and hunted every time, and takes 16 depth charges on average. The steady crew is never heard, but only because its sonar names the patrol boat in time: with nobody at sonar it was heard and lost in 200 dives of 200.

## The captain

Everything he may want starts as a fact in C# (`Rules/Captain.cs`): `Captain.Orders` reads the boat and lists what is wrong, the worst first, each for one station. `Bridge` decides when he speaks: an order to a person counts as two steps more urgent than one to a computer hand, the same order not again for a while, a pause after every line.

- An order is said with a ready line at once, so the captain never waits for an AI when the boat is in danger.
- While a person is working a station, a language model puts the most pressing order that is not urgent into the captain's own words, ahead of time. The line is said only if the order still stands, within 25 seconds.
- What the crew says, by holding the button or typing, goes to the same model with the facts of the boat (`Rules/Facts.cs`), and the captain answers in character, to the station of whoever spoke, or to "sailor" when they have none. He refuses to work a control. He answers one person at a time, and whoever speaks meanwhile is told to say it again. In a local run the answer to a spoken question was on the screen about four seconds after the button was let go.
- Every line that a model wrote is checked before it is said (`Lines.MayBeSaid`): short, for the station of its order and no other, no number that he was not told, no patrol boat, whale or rocks that sonar has not named, no talk of prompts. Then a safety model has to pass it. A line that fails, comes after six seconds, or cannot be checked is replaced by a ready one. An answer of the safety model without any score counts as not checked.

The captain's ready lines never say what an unnamed contact is. The facts for the model start with the mission's brief. The brief may say that there is a patrol boat, a wreck or rocks, but nothing says which contact is which.

## Whose AI gets what

| Service | Gets | Keeps |
|---|---|---|
| Deepgram Nova-3 | the voice of somebody who holds the button to talk | neither sound nor words, and trains on nothing |
| Anthropic Claude Haiku | what the crew says or types, as text, and a wish for a mission | up to 30 days, and what looks like abuse up to 2 years; trains on nothing |
| OpenAI moderation | the captain's lines that a model wrote | nothing |
| Azure Speech, in the EU | every line the captain says | nothing, and trains on nothing |

The settings say the same in plain words. The app's log has neither what people said nor the name of a room. Of an id that opens a page it has only the beginning of its hash (`Stored.Short`), and of a failure only the name of its type, never its text.

## What others see

Nothing that a person says or types is shown to anybody else or kept. The others hear the captain's answer, which has been checked. A mission's name is two words from fixed lists, and the lines of a dive's log are put together in C# (`Rules/Logbook.cs`), so no text of a model or a person reaches the page of a log or a mission that is opened by its link.

## What is kept

- Missions made from a wish (`deepsix_mission`), for the person who wished.
- The log of a dive in which a person stood at a station (`deepsix_log`): the mission, how it ended, its moments with the best and the worst, the depths, and for each station whether a person or the computer had it at the end. Who stood at a station is in `deepsix_log_crew`.
- How much each person has used today of what costs money (`deepsix_used`).

When the log of a dive cannot be saved after three attempts, the result card says so in place of the link.

"Delete my data" in the settings, for guests too, deletes the person's missions and takes them out of their logs. It is the same code that runs when an account is erased (`EraseUserDataAsync`). A log goes when nobody of its crew is left, so nobody deletes another person's log. `Rules/Keeping.cs` refuses to write anything about a person that began before they deleted, such as the log of a dive that was still going on. A deletion also leaves a mark in the database for a day (`deepsix_forgotten`: a hash of the user id and the time), and the statement that saves a mission or a log checks it, so an instance that never heard of the deletion writes nothing either. A log and its crew are saved in one transaction, and a deletion only looks at the logs its person was on. Every night the app deletes the missions and logs that nobody has opened for 90 days.

The boat dives without the database. Then there are no missions from wishes, no logs and no words of the captain's own.

## What a day may cost

For each person and UTC day (`Rules/DailyLimit.cs`): 150 presses of the button to talk of at most 20 seconds each, 400 lines or answers that a model writes (each with its safety check), 400 of them spoken, and 12 missions from wishes. Each is counted in the database in one statement, whose result decides whether the person gets it. When the count cannot be saved, the paid service is not used, and the person is told that it is not ready, not that the day is used up. A press to talk is counted when the button goes down. The app collects its sound itself (`DeepSixApp.Captain.cs`, `Rules/Press.cs`), cuts it off at 20 seconds, and sends it to the recognizer only after the button is let go and the count has allowed it. A press shorter than 0.3 seconds is counted and not sent. When a person has used up a limit, the ready lines, the levers and the ready missions still work. "Delete my data" keeps only this count. If it deleted the count too, a person could start the day's limits again by deleting.

The captain's ready lines are kept as sound files, so each is paid for once. A line that a model wrote is not kept.

## The picture

`frontend-node/src/lib/deepsix/scene` draws the boat and the sea with three.js, with shapes built in code and no model files. The sea is cut along the same line as the boat. What sonar has not named is not drawn. The stations (`panels.tsx`, `controls.tsx`) are brass and enamel things for a thumb. The helm has the engine telegraph, whose handle falls into five fields, a depth wheel for the planes, a tiller that springs back, and the ballast lever. The engine has the rod lever, four breakers with three places each (off, half, full) under lamps that glow with the power they get, a heat dial, and a vent button. Sonar has a scope that a beam sweeps: a tap on a dot points the hydrophone at it, and four tags name it. Repairs has the boat from the side to walk in, a cock under each compartment for the pump, two handwheels that turn while they are held (patch and douse), and the hand pump, where every push of the handle is a stroke. A control that is taken away while it is held lets go. All sounds except the captain's voice are made in the browser (`sounds.ts`), also what the hydrophone hears, and its trace shows the same on the panel for whoever has the sound off. A machine that cannot keep up gets fewer pixels.

The colours are in `branding/brand.md`, in `deepsix.css`, in `scene/boat.ts`, `scene/stage.ts`, `state.ts`, `controls.tsx`, `panels.tsx`, `boat-view.tsx` and `profile-view.tsx`, in the theme in `DeepSixApp.cs` and in `DeepSixApp.View.cs`, and they must match.
