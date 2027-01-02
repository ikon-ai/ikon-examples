# Telltale

> How the Telltale app works today. Read it before changing how the plant is simulated, what the detectors find, what the shift lead may say, who sees what, which AI services get what, or what is kept and counted.

A factory's sensors stream live to a wall screen, code spots what is going wrong before a person would, and an AI shift lead says it out loud and answers "what's wrong with line 2?". The plant is simulated, and every page says so.

## Plants

Each plant is an instance (`SessionIdentity(string? Room)`), and everybody who opens its link is on it together: they see the same readings at the same moment. A person has one plant. A page that is opened without a room is told the id of its person's own plant, which is made on the first visit (`PlantOfAsync`), and opens that plant itself (`door-view.tsx`). The page keeps its own address and changes only the room in it, and the new address replaces the old one in the browser's history. A visitor who has not signed in is a user of their own (`Guests = "per-visitor"`).

- A room id that no plant has, or whose owner deleted it, shows "This plant is closed" and a link to the visitor's own plant. A plant that can't be read shows "The plant can't be reached right now" and "Try again".
- At most 300 plants run at once, and visitors who have not signed in may have started half of them (`MaxInstances`).
- A plant runs only while a page is open on it. When the last page leaves, no reading is made, nothing is said and no model is asked, and where the plant stood is saved. The next visit goes on from there.
- A plant is kept as its seed (a hash of its id), its shift number, how far the shift has got, and what was pressed in the shift, each press with its place in the order. The simulation's readings are never stored. Opening a plant plays its shift again from those (`Shifts.Open` in `Plant/Watch.cs`), which gives the same readings, findings and log: the simulation and the watch use no clock and no random source but the seed. A test plays a shift twice and compares them, and another pins the seed of one id, its schedule and four readings, because every kept plant depends on them.
- A page gets the last six minutes of readings when its wall opens (`PlantPast`), and one row of 36 readings four times a second after that (`PlantBeat`). Both are Teleport messages (`schema/`). A page that was hidden, or that gets no readings for three seconds, asks for the past again, and gets it at most six times a minute.

## The simulated plant

`Plant/Sim.cs`, `Plant/Sensors.cs`. Three lines, each with twelve sensors: line speed, motor power, front and rear bearing temperature, spindle vibration, hydraulic pressure, filter pressure drop, coolant flow, coolant temperature, two dryer probes that measure the same air, and reject rate. Readings come four times a second.

- Speed wanders by a percent or two. Power and vibration follow speed, the bearings warm with a delay of most of a minute, and the dryer is held at 180 °C as probe A reads it.
- Five things go wrong, each over five to seven minutes: a bearing wears (vibration, front bearing temperature and power climb, faster at higher speed), probe A drifts upwards (so the control turns the heat down and the dryer really cools, which only probe B shows), the coolant filter clogs (its pressure drop rises and the flow falls), the hydraulics leak (pressure sinks), and a sensor dies (it repeats its last reading).
- A reading past its alarm limit for a second trips the line. A line that stops, by a trip or by a person, is put right while it stands and starts again by itself after 45 seconds.
- Slowing a line runs it at 70 percent, which slows a bearing's wear to about a third. Somebody sent to look reports back after 40 seconds: a filter, a fitting, a probe and a dead sensor are put right then, and a worn bearing is only reported, because it needs a stop. The card names who is looking, or who sent somebody, until the report is back.
- A shift is 16 minutes of the plant running, after 6 minutes that are played before anybody looks, so the charts are full and the detectors know what is normal. A shift has one of each fault, on lines chosen by the seed. The first begins 12 seconds before the shift's clock starts, so the first early warning comes within a minute, and the others follow about three minutes apart. A plant's first shift opens with the bearing.

## To use a real plant

`Plant/Feed.cs` has the one interface to implement, `IFeed`: `Step` gives one reading for each sensor a quarter of a second after the last, and NaN for a sensor that has no new reading in that moment. `Order` takes "slow", "full speed", "look" and "stop" for a line, and `TakesOrders` says whether it acts on them. Three members have defaults: `Pace` (how many seconds lie between two readings of a sensor, when that is more than one), `HasPast` (whether a shift can be played again from its beginning) and `Kind` (the word in the page's header). `Feeds.Open` returns the feed, and `Plants.Sensors` in `Plant/Sensors.cs` lists the sensors with their names, units, chart ranges, alarm limits and how each is watched.

- A feed without a past (a message queue, an OPC UA server) is not played from a beginning: the wall starts empty, says LEARNING, and what was pressed before the instance started is not played again. A test runs such a feed.
- The wall holds a reading for two and a half times the feed's pace. After that it has no reading, which is a gap and no dead sensor.
- A feed that reports nothing about its plant still shows when a line stands: its speed reads under a tenth of its chart for three samples. That is logged as "Line stopped", ends the line's findings as stopped, and raises no alarm from a flow or a pressure that reads zero. Without a speed sensor a line is taken to run.
- A line of a feed that takes no orders can't be slowed or stopped from the wall (`Watch.WhyNot`). Taking a finding and sending someone to look are noted in the log.
- With other lines or sensors, `store.ts` in the frontend has to count the same number of each, and `Plant/Ground.cs` has to know the sensors' names. The column names of a saved file come from the server.

Without code, a plant's owner can upload a recording ("Recording and invite" in the menu): a CSV file whose first column is the time, in seconds or as a date and time written like `2026-03-01 14:05:00`, and whose other columns are sensors named like `L2.vibration` (`Plant/Csv.cs`).

- Sensors may be missing, a cell may be empty or in quotes, and empty lines are skipped. A sensor that is not there is not on the sheet for answers, and nothing is said about it.
- How far apart the rows are is learnt from the file: the median of the steps between them, rounded up to whole seconds. The detectors then judge one row at a time and learn from as many rows as they otherwise take seconds, so a file with a row every 10 seconds needs 22 minutes before anything can be found in it.
- Rows out of order are sorted, and of rows with the same time the first is kept. A stretch of more than two and a half paces without rows is a gap: the wall shows no readings there, nothing is found in it, and after ten missing samples the detectors learn anew. The dialog says how many rows were sorted and left out, how many gaps there are, and the pace when it is not a second.
- A file is refused when it is over 2 MB, has more than 28,801 rows or 37 columns (both counted before any row is read), is shorter than 4 minutes or longer than 2 hours, has fewer than 200 paces of rows, has a value more than five chart heights outside its sensor's chart, or has a time that can't be read. A refusal names the row by its number in the file and never repeats the file's text.
- The wall then watches the recording in place of the simulation, says RECORDING, and plays it again from the start when it ends. The shift that was running ends with its handover note first. The detectors' learning (135 paces) is played before the shift clock starts where the pre-roll has room for it.
- "Save readings as CSV" on the same dialog saves the last six minutes of any wall in that shape, as the wall drew them.

## Detection

`Plant/Detect.cs`. Everything a detector finds is arithmetic on the readings, one sample at a time: a second's mean, or one reading of a feed whose readings are further apart. No model has a say in it.

| Detector | Looks at | Used for |
|---|---|---|
| Rolling baseline | the mean of the last 10 samples against the mean and scatter of 90 samples that ended 30 earlier | coolant flow, coolant temperature, reject rate |
| Correlation break | the same, against the straight line that relates the sensor to line speed in those 90 samples | spindle vibration, motor power |
| Rate of change | the slope of a straight line through the last 60 samples, against how well such a slope can be told from none | hydraulic pressure, filter pressure drop, and only towards an alarm limit |
| Twin | the gap between the two dryer probes, against the gap they normally have | the dryer |
| Flat line | a sensor that repeats one value for 10 samples, or four times as long as it has been seen to repeat a value while it lived | every sensor |

- A measure that is at least 6 times its normal spread away from normal for 5 samples in a row is a finding. The window that triggered the finding starts where the measure reached 3 times its normal spread. For the rate of change it starts at the first of the 60 samples, which is also the moment its "was" figure is of.
- The correlation detector widens its band by how far line speed now is from the speeds its line was fitted on (the prediction interval of a least-squares fit). Without that, a speed that wandered gave one false alarm in the first 15 minutes of seed 11, which is now a test. A finding is followed with the same allowance.
- A flat line needs 30 samples of the sensor and 10 changes of its value first, and is not counted while the line stands or the reading is at the bottom of its chart. A small reading written with one decimal, which has shown one value since its first row, is therefore not called dead.
- A reading past its alarm limit on a running line is an alarm whether or not a detector saw it coming.
- How far out a measure is is shown as a word: "clear" from 6 spreads, "very clear" from 12. It is no probability, and no figure of it is given to a model or said.

**What is normal belongs to an operating state.** The detectors forget what was normal, wait, and learn again for 130 samples:

| When | Waits first |
|---|---|
| the plant reports that a line was slowed or put back to full speed, or the detectors see its speed move by more than 8 percent | 30 samples |
| a line stops, trips or starts again | 60 samples after it runs |
| the plant reports that a part was changed (a filter, a fitting, a probe, a bearing) | 60 samples |
| a dead sensor moves again | nothing, and only that sensor and its twin |

The wall says LEARNING for that line, and nothing new is found on it meanwhile except a reading past its limit. So no finding comes from the change itself, and a dead sensor that was changed leaves no finding behind. While a line runs steadily with nothing open on it, what the detectors have learnt is kept as the normal of that speed (`Sentinel.KnownAt`, speeds within 4 percent, eight states at most).

Measured with `Plant/Trials.cs` on 27 December 2026, each fault alone on a plant that nobody touches, over 200 seeds each. The figures are the same as before the detectors learnt operating states, which changed nothing for a plant that is left alone:

| Fault | Found after it began | Found before its alarm limit tripped the line |
|---|---|---|
| Wearing bearing | 22 to 39 s (median 29) | 326 to 369 s (median 346) |
| Drifting dryer probe | 21 to 40 s (median 32) | 307 to 340 s (median 324) |
| Clogging filter | 19 to 31 s (median 25) | 348 to 366 s (median 358) |
| Slow leak | 17 to 25 s (median 21) | 306 to 321 s (median 315) |
| Dead sensor | 11 s | it never reaches a limit |

A simulated week of a healthy plant (seed 1) and 40 further days (seeds 2 to 41) gave no finding at all.

Measured the same day with `Trials.Acted`, over 100 seeds for each of the five faults and each of five things done 35 to 160 seconds after the fault began (slow the line, slow it and put it back, stop it, send someone to look, nothing until it trips), 2,500 runs of 15 minutes: no finding that the fault does not explain, no finding after the fault was mended, no finding that ended as "back to normal" while its fault went on, and none still open five minutes after its fault was mended. A stop 35 seconds in comes before the finding in 2 of 100 seeds for the bearing and the probe.

Those are the simulation's figures: its noise is bell-shaped and never beyond 3.5 spreads, which a real plant's is not. The per-commit tests hold every fault to "at least 240 seconds early" over 12 seeds, two healthy hours to no finding, and each fault with each action over 2 seeds. The 100 seeds run in the sweep tier (`IKON_ENABLE_EXTRA_TESTS=true`).

## Findings and the shift log

`Plant/Watch.cs` keeps each finding from its first sign to its end and writes the log.

- One thing going wrong on one part of one line (spindle, hydraulics, coolant, dryer, quality) is one finding. Another sensor of the part that leaves its level joins it, and so does the reject rate of a line that already has a finding.
- A finding is EARLY when a detector found it, RISING once a reading of it is half-way from normal to its alarm limit (its own sensor's, or that of another sensor of the part that is further), and ALARM at the limit. It keeps which sensor reached its limit, and the alarm names that one: a clogging filter is found on its pressure drop, and the coolant flow trips the line. The time to the limit is that of whichever sensor of the finding gets there first.
- It ends when its measure has been back inside its band for 20 samples, when somebody stops the line, when the line trips, or with the shift. A feed that ends by itself is closed the same way, so every open finding gets its last line.
- "Back inside its band" is judged against the normal of the operating state the line is in. When a line is slowed, or put back, while a finding of the baseline or correlation kind is open, the finding is held against what was learnt at that speed, if the line ever ran there with nothing wrong. Otherwise it is **held**: no percentage is stated (the sentence gives the reading, and what it was up before the speed changed), no "back to normal" is possible, and it stays open until the line is back at the speed it was found at, is stopped, trips, or the plant reports the repair and the detectors have then learnt anew. A slower line reads lower without being any better: before this, a worn bearing on a slowed line was closed as "back to normal by itself" in 6 of 40 seeds.
- A flat-line finding shows the value the sensor stands at, also while it is being changed, and ends in the first two samples in which the sensor moves again, whatever the line does.
- Anybody on the wall can take a finding ("Take it", or "Acknowledge" on a phone), and the first to do so has it. "Send someone to look" and, on a phone, "I'm looking at it" start a look on the line, which also takes its findings. "Slow the line" and "Full speed" change the line's speed. "Stop the line" opens a dialog that a person confirms, and an agent that drives the page can't press it (`OnlyHumansAct`). The watch decides whether each can be done now (`Watch.WhyNot`), and its answer is what the person reads. A press carries the shift it was drawn in, and a button on a finding's card carries the finding: a press that arrives after the shift changed or the finding ended is refused.
- The log has a line for each finding, each step it took, who took it, what was done, what the plant reported and how it ended. A line holds figures and a user id. The sentence is made when it is shown (`Words.Entry`), with the name the person has then.

## What the shift lead may say

`Plant/Words.cs`, `Plant/Ground.cs`. For each finding, code makes a plain sentence at once ("Line 2, spindle: spindle vibration is up 40 percent in 6 minutes while line speed is steady."), and that is what the page shows first. When a finding is found, and again when it is rising, a model is asked to say it better and to pick a likely cause and a button, by number and by word, from lists in code (`Causes`, `Words.DeedsFor`). The model gets a sheet of facts with every figure rounded as it will be said. Each fact is also kept as what it is (`Ground.Fact`): its line, its sensor, its unit as spoken, and its role (a reading, a normal level, a change, a rate, a limit, a share of the way to the limit, how long it has gone on, how long to the limit). Before its sentence is voiced, `Words.WhyNotSay` holds it to those:

- one sentence of at most 28 words, with no symbol that can't be spoken and no capital word that is not a line, a probe's letter, a sensor or a plain opening;
- every figure in it, in digits or in words ("forty-two", "one hundred and forty", "four point six", "40 thousand"), is a fact with the same unit, of the sensor it stands beside, said as what it is: a limit only beside "limit" or "alarm", a normal level only beside a word like "normal", "expected" or "was", a change only beside a word of movement, a time to the limit only beside "limit". "Up 6 percent in 40 minutes" fails when the facts say 40 percent in 6 minutes, and so does the alarm limit said as a reading. A number after "line" is a line, and must be the finding's;
- it names the finding's sensor (at the alarm, the one that reached its limit), and no sensor that the facts have no figure or movement for: the finding's own, those that joined it, and line speed where the finding is held against it;
- a word of movement ("climbed", "fallen", "above", "steady") is about the sensor it stands beside and agrees with what was measured of that sensor. Of a sensor that nobody measured moving, none may be said;
- a word of state, of work, of a cause or of a condition ("tripped", "stopped", "tightened", "worn", "leak", "overheating") may be said only when the facts' own words have a word of that family, and "not tripped" only when they have none. The cause is shown from the list, beside the sentence, so the sentence names none;
- no order: a clause that begins with a verb ("stop the line now", "…, check the bearing"), or a verb after "to", "and", "then" or "now", is refused, whatever else the sentence says. No advice ("should", "must", "you"), no size that nobody measured ("doubled", "half"), and nothing that says all is well ("safe", "fine", "running normally", "back to normal");
- of two probes that disagree it says only how far apart they are, never which reads more or which is right: the facts for the pair have the gap and nothing of either probe.

A sentence that fails is written once more, with the reason. One that holds goes to a safety model. A sentence that fails twice, that the safety model does not pass or could not read, or that took longer than 6 seconds, is replaced by code's plain sentence. The voice is made while the safety model reads, and is stopped when the check fails. The page marks each as "checked", "rewritten after a check" or "plain sentence", and counts them at the top of the side panel. A model's sentence is of the moment it was said: once its line has been slowed or put back since, the card shows code's sentence of now in its place. Code's own sentence is always the one of now. An alarm is said in code's words without asking a model, and it cuts in on a sentence or an answer that is being said. The tests hold code's own sentence for every fault and stage, also after a line was slowed or looked at, to the same check.

The check reads English. It knows the words in its lists, so a new way of giving an order or of saying that all is well passes until somebody adds it: `Ground.Orders`, `Ground.AllClear` and `Ground.Guarded` are where.

A sentence is said only if it is still true when it is ready: the finding is open, at the same stage, in the same shift. That is asked before the model's sentence is voiced and again before it is played. The cause and the suggested button are shown only when they are in the lists for that finding and stage. Stopping is suggested only for a rising finding, and the page adds that a person confirms it.

## Asking

Anybody on a wall can type a question or hold "Hold to ask" and speak. The question and its answer are shown on the asker's page only (`ClientReactive`), and a page can have only one question waiting for its answer.

- A question is cut to 200 letters, between two characters, and read by a safety model before any other model gets it. One that is refused or could not be checked is not answered. A typed question that could not be checked or answered goes back into its field.
- The model gets a sheet (`Answers.Of`): each line's state (also that its detectors are still learning), each sensor the line has with its mean of the last 10 samples and its alarm limits, each open finding with the same facts as above, and the last four log lines, with operators unnamed. It answers in one or two sentences, or says that the sheet does not have it.
- `Answers.WhyNot` holds the answer to the sheet like a spoken sentence, line by line: a figure is of the line named last before it and of the sensor beside it, so one line's reading can't be given to another, a temperature can't be said as a pressure, and an alarm limit can't be said as a reading. An answer with figures and no line is refused. A word of state or work is held to that line's state and to everything in its log, so "line 3 tripped" fails for a line that runs and "restarts in about 40 seconds" holds for one that stands. A cause may be given only when it was chosen for an open finding of that line.
- That all is well may be said only of lines that have no open finding, do not stand and are not learning. A sentence that names no line is about all of them, so "all lines are running normally" fails while any line has a finding. "Not" turns it round only directly before the phrase.
- An answer that fails is written once more. When no answer holds, the shift lead says "I can't put that into words that hold to the readings." When the model says the sheet does not have it, it says "The readings don't show that." When no answer could be made (the model failed, the day is used up), it says so. These are three different sentences.
- With the answer the model names the line and sensor it is mostly about. When the answer names that line, the wall lights that chart with a cyan frame until the answer is closed.
- While a page asks and is answered, the shift lead's own sentences are not played to it, so the two voices never talk at once there. An alarm is, and it stops the answer.
- An answer leaves the page by itself after 90 seconds, because it is about the readings of the moment it was given.
- A question whose person asked something else, left or deleted their data goes to no further service: that is asked before the recognizer, the safety check, each attempt of the model and the voice. An answer that comes after the shift changed is not shown.

## The handover note

When a shift ends (after 16 minutes of running, at the end of a recording, when the plant's owner presses "End this shift now", or when the owner uploads a recording or goes back to the simulation), what is still open is handed over, a note that code wrote from the log is shown at once (`Handover.Plain`), and a model is asked to write it better from the same log, in which everybody is "an operator". Ending a shift names the shift, so a second press or a press in the moment the shift ends by itself ends nothing.

The note is held to the log line by line (`Handover.WhyNot`): a figure, a time and a word like "tripped", "fixed" or "open" are checked against the log of the line they are said of, so nothing that happened on one line can be put on another. It names no person and gives no advice. It then passes the safety check, because everybody with the link reads it. A note that fails is written once more, and otherwise code's note stays. "Handover" shows the note with the log it was written from, and "Print" and "Save as text" give both: on paper the note and its log alone, in ink on white. The paper and the saved file both say whether that shift's readings were simulated or played from a recording.

## Whose AI gets what

| Service | Gets | Keeps |
|---|---|---|
| Anthropic Claude Haiku 5.5 on Amazon Bedrock, in the EU or else the United States (`MindRegions`) | the facts of a finding, the sheet of readings with a question after its safety check, the log of a shift without names | nothing, and trains on nothing. Amazon's prompt cache may hold the start of a call for up to an hour. The same model's route without a region keeps calls for 30 days, so it is never used |
| OpenAI moderation | every name, every question, every sentence and note a model wrote for more than one person | nothing |
| Azure Speech, in the EU | every sentence the shift lead says | nothing, and trains on nothing |
| Deepgram Nova-3 | the voice of somebody who holds the button to ask | neither sound nor words, and trains on nothing |

"About and privacy" in the menu says the same in plain words. Nobody hears anybody's voice. The log has no name, no word of a question or an answer and no room id: a plant is named by the start of a hash of its id, a person by user id, a failure by the name of its type.

## People

Everybody on a wall has a number ("Operator 3") until they give themselves a name ("Your name" in the menu). A name is at most 20 letters, is refused before any model when it has an address (a site by any ending, as in "casino-win.com"), a long number, or is one of the wall's own words for people ("Operator 2", "Shift lead", "Somebody"), and is shown to others only after the safety model passed it. A person can save six names in ten minutes. A name whose check was under way when its person pressed "Remove my name" is not saved. A name that could not be checked is not saved. Names are kept for each person, so they follow them to other people's plants, and every open plant is told when one changes (`SomebodyRenamed`). When a plant is opened, the names of the people who pressed something in its shift are read with it, so the log names them when they are not there. A wall lists 60 people: a 61st can watch and act, and is "Somebody" in the log.

## What is kept

- `telltale_plant`: a person's plant: its shift and how far it has got, its last handover note with the log it was written from (without user ids) and whether that shift was a recording, and a recording if one was uploaded.
- `telltale_event`: what was pressed in a plant's current shift, with its place in the order and the user id of who pressed. Earlier shifts' rows are deleted when a shift begins.
- `telltale_person`: a person's name.
- `telltale_used`: how much a person, and the whole app, used today and yesterday of what costs money.
- `telltale_forgotten`: that somebody deleted their data and when, under a hash of their user id, until the first night after it is a day old.

Plants and names go when they have not been opened for 90 days (`CleanUpAsync`, nightly). A visitor who has not signed in is the same user for as long as their browser keeps the site's session, at most 90 days without a visit (`SessionDays`). After that their plant can't be reached by them and goes with the 90 days. Questions, answers and the simulation's readings are kept nowhere.

"Delete my data" is in the menu on every page, and comes back there when somebody who deleted their data presses or names something again, for people who have not signed in too, and the deletion of an account runs the same code (`EraseUserDataAsync`, `ForgetEverywhereAsync`). It deletes the person's plant with its note, recording and link, and their name. The database is written first, and when it can't be reached nothing is deleted and the person is told. Every open plant is then told (`SomebodyForgotten`): their own plant closes for everybody on it, and on other people's plants they become a new operator with a new number, and what they took or did stays in the log as done by "Somebody", because the plant's readings depend on it. The user id in `telltale_event` is cleared in the same transaction, and a press that is saved afterwards finds the mark in the transaction that writes it and is written without the id. Today's counts stay, or deleting would lift the limit.

A press that can't be saved waits and is tried again with every save of the plant, which happens every 15 seconds while it runs and when the last page leaves. The handover note is saved with the shift, or with the next save that works, and counts as saved only when what was written is still its text. A model's note is written over code's in at most four attempts, and after that with the plant's next save. A recording is saved in a statement that is cancelled at 8 seconds, so "not saved" is what happened. When the tables can't be made at the start, the next page that opens tries again.

## What a day may cost

For each person and UTC day, and for the whole app, counted in the database in one statement whose answer decides (`CountAsync`, held to `DailyLimit.Take` in `Plant/Kit.cs`). The person's own limit comes first: a request past it is refused and counted nowhere. Everybody's count goes up only for a request that the person's limit allowed, and only while it is under the ceiling, so one person can't use up everybody's day. At the ceiling a refused request still counts towards its person's own day.

| | a person a day | everybody a day |
|---|---|---|
| things a model writes: a sentence, an answer, a note | 240 | 36,000 |
| sentences made into sound | 240 | 36,000 |
| presses of the button to ask, 15 seconds at most each | 40 | 6,000 |
| typed questions | 60 | 9,000 |
| safety checks | 400 | 60,000 |
| recordings uploaded | 10 | 1,500 |

- A plant's spoken sentences, their checks and its handover notes count towards its owner, whoever watches. A question, its check, its answer and the answer's voice count towards whoever asked.
- A press is counted when the button goes down. The app collects the sound itself, cuts it at 15 seconds, and sends it to the recognizer only after the button is let go and the count has allowed it. A press shorter than 0.3 seconds is counted and sent nowhere. Sound from a page whose last question is still waiting for its answer is thrown away when its first frame arrives.
- When a count can't be saved, the paid service is not used. When a day is used up, the wall goes on watching with code's plain sentences and no voice.
- No voice is made while no page of the plant has its sound on.
- The message for a used-up day names what is used up: questions, spoken questions, recordings, safety checks, or the shift lead's own sentences.

## The page

One page. On a wide page the wall is on the left and the shift lead on the right: the open findings with their sentences and buttons, a strip with each line's state and its "Slow" and "Stop", the shift log, and the field to ask. A narrow page is for the person on the floor: tabs for the three lines, the line's alert with "Acknowledge" and "I'm looking at it", the line's twelve sensors, and the field to ask. It follows the line with the worst open finding until its person picks one.

- `frontend-node/src/lib/telltale` draws and decides nothing. `store.ts` keeps the readings a page has, placed by their tick. `wall.ts` is one canvas: every sensor a tile with its name, its reading as the mean of a second, and a trace of the last two minutes. The sensor of a line's worst finding is drawn over four tiles' room with six minutes of trace, its normal level and band, the window that triggered the finding, its alarm limit once the reading is near it, and for the dryer the other probe's trace. Tiles glide to their places, and while a finding is open the tiles that have no part in it are dimmed.
- The right edge of every chart runs a tick behind the newest reading and moves with the clock, so traces glide and do not step.
- A browser plays nothing until its person presses something, so the voice is off until "Sound" is pressed.
- What went wrong for one page is shown at the top of that page, and inside a dialog while one is open.

Measured on 27 December 2026 in local runs:

- The wall drew 60 frames a second at 1440 by 900 and at 390 by 844 with a finding open, and no frame took longer than 17 ms (five seconds of `requestAnimationFrame` at each size). Measured before the detectors learnt operating states, and not again.
- One watched shift of 16 minutes with one page and the sound off, in which "Send someone to look" and "Slow the line" were each pressed once on the line with the wearing bearing: the plant took 14.9 ms of processor time a minute and sent 37.5 kB a minute to the page. It had the 5 findings of its schedule and no other. Neither press raised a finding, and the bearing's finding stayed open on the slowed line until the handover. Two lines tripped and started again, and nothing was found on either afterwards.
- In that shift 9 sentences were made, of which 2 were rewritten after a check and 2 were replaced by code's plain sentence (one because the model did not answer in 6 seconds). A sentence was ready 8.9 seconds after its finding (the median of the 9, with sentences waiting their turn behind each other for the 4 seconds each stays lit).
- With the sound on, measured before this check was rewritten and not again: the first word of a sentence came 5.6 seconds after its finding (the median of 12), sentences that a model wrote took 4.9 to 8.6 seconds, and an alarm 1.7. A typed question was answered aloud after 10.8 seconds in a busy moment and after about 4 seconds in quieter ones, and a spoken one 4.7 seconds after it had been written down. That shift cost 0.036 credits: 0.028 for 1,834 letters of voice, 0.006 for the model and 0.001 for the server. An hour of watching costs about 0.13 credits with the sound on and about 0.03 with it off. The safety checks cost nothing.

Every shift that was watched for half a minute or more writes one line to the log at info when it ends: the minutes watched, the processor time and bytes a minute, the findings, the sentences said, rewritten and replaced, and the median delay from a finding to its sentence being ready, heard or not. Every sentence that is heard and every answer writes how long it took, at debug.

The colours are in `branding/brand.md`, in the theme in `TelltaleApp.cs`, in `palette.ts` and in `telltale.css`, and they must match.

## To make it your own

- `Plant/Feed.cs` and `Plant/Sensors.cs`: where readings come from, and which sensors a line has. When the lines or sensors change, `store.ts` in the frontend has to count the same number of each, and `Plant/Ground.cs` has to know their names.
- `Plant/Sim.cs`: the simulated lines and their faults. `Schedule`: how long a shift is and when its faults begin.
- `Plant/Detect.cs` (`Sentinel`): the windows, the band, the trigger, and how long the detectors wait after a change.
- `Plant/Words.cs` (`Causes`, `Words.DeedsFor`, `Words.Voice`): the causes and buttons the shift lead may choose from, and what the model is told.
- `Plant/Ground.cs`: what counts as a figure and its unit, a sensor's name, an order, advice, a word of state or cause, and a way of saying that all is well.
- `Plant/Kit.cs` (`DailyLimit`): the day's limits.
