# Contrail

> How the Contrail app works today. Read it before changing the flight rules, what the controller may say, what strangers see of each other, or what is kept.

One sky over a group of islands, small aeroplanes, and an air traffic controller who answers when you talk to her. Opening the page puts you in the air at sunrise. People fly, land, do small jobs and draw with their contrails.

## Skies

Everybody without `?sky=` shares one sky. A link with `?sky=` opens one for friends, and `?with=` starts somebody beside the pilot who sent the link. Each sky is an app instance of its own. It admits 80 people (`MaxClients`), and more people get another instance of the same sky, up to 20. People in different instances don't see each other, and `?with=` finds only a pilot in the same one.

Computer pilots keep a few people company: four for one or two people, and none from eight. They are marked "computer".

## The rules

`app/Ikon.App.Contrail/Rules` holds the rules, which know nothing about pages, databases or AI. `Sky` brings them together: who flies where, fuel, the sea, jobs (`Sky.Jobs.cs`), landings (`Sky.Tower.cs`) and what the controller says unasked (`Sky.Company.cs`). `Tower` gives a runway to one aeroplane at a time, and people go before computer pilots. A runway stays with somebody for as long as they are talked down. One minute is one hour of a pilot's day, which begins when they arrive. A pilot who comes by a `?with=` link shares the day of the pilot who sent it, and friends in a sky of their own all share one day.

A page that has sent no place for eight seconds, because its tab is hidden or its connection is lost, sleeps. Nobody meets its aeroplane, it uses no fuel, and its pilot is told nothing until it sends a place again. A runway that it had goes to the next after four minutes, and the pilot then asks again.

Every use of `Sky` holds `ContrailApp._gate`. Nothing waits for an AI while holding it.

## The controller

The AI never decides a fact. `Options.For` lists what she may do for this pilot now, each with its values, a ready phrase and the code that does it. `ContrailApp.Controller.cs` lets a fast model choose one and word it in the pilot's language. The model sees slots such as `{heading}` and never the numbers in them. `RadioCheck` refuses digits, unknown slots and long answers, and the ready phrase is used instead. When the runway was taken while the AI thought, a phrase says what happened. If the call fails or takes more than nine seconds, she asks the pilot to say it again.

What she says on her own comes from `private/phrases`, without the language model. `RadioQueue` chooses what one aeroplane's radio says next: one line at a time, the most urgent first, nothing that is too old to be true, and nothing from the press of the talk button until the answer. Urgent advice such as "lift the nose" cuts off the line that is being said. `ContrailApp.Radio.cs` plays the lines.

## Talking somebody down

`Approach.Next` turns a place, a height and a speed into the one thing to do next. `Coach` decides when to say it: not on top of the last words, and not what the pilot is doing already. Her voice takes about two and a half seconds to arrive, so the coach judges where the aeroplane will be by then. The way down ends 140 metres along the runway, so somebody a little low still reaches it. `ApproachTests` lets beginners who do only what they hear land from anywhere, with a wind from any side.

## Many aeroplanes

A page flies its own aeroplane (`flight.ts`) and sends its place 15 times a second. The server refuses places nobody could have reached, and sends all aeroplanes to every page 12 times a second, 23 bytes each (`schema/`). The limit of 80 was measured on a developer's Mac with the voice off: 99 of 100 updates came within 0.1 seconds of the one before, on about three quarters of a processor core. A cloud machine has not been measured.

## Trails and drawings

The server keeps a dot for every 22 metres of a trail (`Trail`) for five minutes, and sends them to whoever arrives. "Keep my drawing" takes the pilot's newest strokes, with what those who are still in the sky drew within 120 metres of them (`Drawing.Gather`). `Sketch` draws the picture from those dots. The page has no way to send a picture.

A kept drawing has a link that hangs it in the sky of whoever opens it. In the shared sky the pilot can also switch on "Others may find this drawing in tomorrow's sky". The switch is off until they do. The three best of yesterday then hang for those who arrive, at most one from each pilot. Drawings kept in a friends' sky never hang there.

## What strangers see

- **Names.** A model checks a chosen name. If it is refused or can't be checked, the pilot keeps the old one. A pilot who has not chosen a name gets one from the app, such as Red Finch.
- **Kept drawings.** A model looks at the picture that the server drew, gives it a title and a score, and refuses what is unfit for all ages. Nothing is kept if the check refuses or fails. Drawings that score at least 4 of 10 can hang the next day.
- **Titles.** The words of a title are checked again on their own before anybody sees or hears them. If they are refused or can't be checked, the title is "A drawing in the sky".
- **Trails in the shared sky.** A flight from place to place shows to everybody at once. `TrailWatch` decides when a trail could be a drawing: when it has turned 250 degrees in all without a long straight flight in between. From then on, what the pilot draws is held back from everybody else until a model has looked at it, from the side and from above, and found it fit. This happens only while somebody else is there, at most 90 times an hour for each person, with at least 20 seconds between two looks. A trail too long for one look is looked at in parts, right after each other. A refusal needs two more looks that agree, because one look now and then takes harmless loops for something rude.
  - So others see a drawing grow in pieces, each about 20 to 25 seconds after it was drawn, and the pilot sees their own trail at once. The first 250 degrees of turning are on everybody's page before any look.
  - A pilot who flies straight on for 600 metres or more, and more after a large drawing, has left the drawing. Their way shows at once again, and the end of the drawing follows when it has been looked at.
  - A refused trail disappears for everybody else. What the pilot draws after a pause shows again. The pause is one minute, and doubles up to 15 minutes with each refusal within an hour, also after a reconnect.
  - When a check can't be made, or the pilot has none left, the part stays held back and is looked at again later.
  - Somebody who arrives gets what the others see: the checked parts and the straight flights.
  - The trail of somebody who has left fades after 20 seconds.
  - Each pilot's trail is checked alone, so two pilots can draw something together that neither check sees. Several short pieces that are far apart are not looked at together either.
- **Hiding a pilot.** Pressing somebody's name, aeroplane or trail offers "Hide this pilot". Their trail and name are then gone for the one who pressed, and the radio calls them by the name the app gave. It holds while that sky runs, also when either of them reconnects. Settings brings them back. A friends' sky has this and no trail checks.
- **Words.** What a pilot says or types is shown only to them, and so is the answer. The answer passes `RadioCheck`, which looks at slots, digits and length. Whether it suits all ages depends on the model's instructions.

There is no way to report a drawing or a pilot to the app's owner.

## What is kept

- `contrail_pilot`: name, sound on or off, language, and counts of landings and jobs.
- `contrail_drawing`: strokes and who drew each, title, score, time, the pilot's name, and whether it may hang. No picture is stored.
- `contrail_used`: how often somebody has used today what costs money. The count is kept under `Use.KeyOf`, a one-way hash of the user id and the day, and not under the user id. It is deleted the next day.
- Phrases that the AI has put into another language, for everybody.

Whom somebody hides and what was refused stay in memory only.

"Delete my data" in Settings deletes a person's rows at once, for guests too. Deleting an account does the same through `EraseUserDataAsync`. The day's counts in `contrail_used` stay until the next day, so deleting gives nobody a new day of calls and checks. Their strokes also leave the drawings of others (`Album.Without`). Nobody has checked what is left of such a drawing, so it no longer hangs for strangers. A page that already shows it keeps it until it is reloaded.

Once a day `DeleteUnusedAsync` deletes drawings that nobody has opened by their link for 90 days, and pilots who have not flown for 90 days.

The app stores no recordings of speech. The last eight lines of talk stay in memory until the pilot leaves. When `RadioCheck` refuses an answer, the log gets the reason and the action, not the words.

## AI services

- **Hearing:** Whisper Large 3 Turbo, by default at Groq. It is the only service that gets a person's voice.
- **Choosing, wording, checking and translating:** Gemini 3.8 Flash. It gets the text of what was said, names and pictures of drawings.
- **Speaking:** Google Chirp 3. It gets the text of the radio lines, pilots' names included. Google keeps nothing of these calls and trains no model on them (`data/ai/ai_models.json` in the platform's repository).

## Cost and limits

Ten minutes with ten questions and one long landing cost about 0.08 credits, most of it for the voice. This is worked out from 0.09 credits measured with an earlier voice, whose price for each letter was a third higher. Somebody who draws without a break in the shared sky adds at most 0.09 credits in ten minutes for the trail checks: 30 looks, at the 0.003 credits that one look cost when 26 of them were measured. A refusal takes three looks instead of one. Somebody who flies straight, or alone, or with friends in their own sky, adds nothing. Each person has 12 calls a minute and 200 an hour, 220 spoken lines an hour, 12 kept drawings, 90 trail checks and 10 new names an hour. After the spoken lines, the radio goes on as text. These counts are in memory, so another sky or a restart begins them again. There are also daily limits, kept in `contrail_used` for each person in all skies together: 500 calls, 900 spoken lines, 300 trail checks, 40 kept drawings, 30 new names and 2 new languages. Without a trail check left, others see where the pilot flies straight and nothing of what they draw.

## To make it your own

- **Islands:** edit `public/world/world.json`, then run `node scripts/make-land.mjs`. A new kind of place needs a model in `frontend-node/src/lib/contrail/scene/places.ts`. The rules, the rounds in `ComputerRounds.cs` and some phrases name places too.
- **Jobs:** `Rules/Job.cs` says what counts, `Rules/Sky.Jobs.cs` when a job is given, `Options.About` tells the AI, `ContrailApp.View.cs` has the card, and the phrases begin with `offer.`, `take.`, `step.` and `done.`.
- **The controller's character:** the instructions in `AnswerAsync` (`ContrailApp.Controller.cs`), the phrases, and `ControllerVoice` in `ContrailApp.Radio.cs`.
- **Languages:** `Rules/Languages.cs` lists the 31 languages that she speaks, each with the locale of its voice. English and seven others have their phrases in `private/phrases`. The AI translates the phrases into another listed language when somebody first speaks it, a model checks the translation, and it is kept for everybody. One person can start two translations a day. Any other locale gets English. To add a language, add it to the list, and to save its translation add a file with every phrase of `en.json`. A file that lacks a phrase is passed over, and `RadioTests` finds that.
- **The look:** `branding/brand.md`, the theme in `ContrailApp.cs`, and `frontend-node/src/lib/contrail`, where all models and engine sounds are made in code.
