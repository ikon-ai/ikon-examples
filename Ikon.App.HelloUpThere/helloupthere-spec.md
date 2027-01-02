# Hello Up There

> How Hello Up There works today. Read it before changing what the people do, what an AI may decide, or how a world is kept.

Twelve people live on a small round world and shout up at the sky when they need something. Whoever opens the page is the sky: they hang up rain, drop seeds and fish, light stars, lift things, or say something. The person who hears it takes it in their own way, does something about it, and remembers.

## Rules first, AI for words

`Rules/` is the whole simulation, and it needs no AI, clock or network. `Life.Step` moves a world on by some seconds: weather, food, wood, health, sleep, work and friendships. Each world has its own random numbers, which are saved with it, so a saved world goes on in the same way.

An AI is asked six things to write, all in `HelloUpThereApp.Minds.cs`: how somebody takes what a god said, how a repeated request is put, what two people say to each other, what a remarkable day is called, what a returning god is told, and how a ready line sounds in another language. It answers by choosing from enums (`Take`, `Deed`, `Turn`, `Rite`) and writing short texts. `Reply.Settle`, `Vows` and `Beliefs` turn the choices into numbers. When no answer comes, ready words are used and the world goes on.

- A **vow** (`Vows.cs`) is what somebody does because the sky spoke. It is repeated for a while, others see it and remember it.
- A **prayer** (`Prayers.cs`) is what somebody asks for. The first one is always the same, a wish for rain, because hanging up one rain cloud answers it.
- A **belief** (`Beliefs.cs`) is a day with a name, a saying, a shrine and a feast. It comes only from something that happened, at most once a day.

To add somebody, extend `Cast.All`. To add something they can be told to do, add it to `Deed` and say in `Vows` what it does.

## What is checked

`HelloUpThereApp.Checks.cs` checks words before anybody else gets them:

| What | When the check refuses it or fails |
|---|---|
| A chosen name: first that it is no word of the world's own texts (`Names.IsOrdinaryWord`), then a moderation model, and a language model, because a bare name says too little to the first | The name is not used, and the person is asked to try again |
| What somebody says to a person down there | The one who said it sees it at once, but friends don't get it, and the person didn't catch it |
| Everything an AI writes, also what a person will remember | The ready words are used |

The words of a god are checked while the AI already writes the answer, so only the check of the answer itself is added to that wait. A name in a world from before names were checked becomes a colour when the world is opened.

What people say or write goes to Claude Haiku (answers), OpenAI moderation (checks), Gemini Flash (names) and, when spoken, Whisper. None of these routes trains on it, and the About dialog says so. The log holds ids and reasons, never words.

## What it costs

`LiveWorld.MayCall` lets every AI call that writes something through, or not: it allows 14 calls a minute for a world. Calls that nobody is waiting for, such as a talk between two people, are limited to one every 55 seconds, and they stop when nobody has done anything for three minutes. The check of a name is counted for the person instead.

`Allowance` says how much one person gets in a day (UTC): 300 things said, 200 texts that an AI writes unasked, 600 lines spoken aloud that have no sound file and 40 new names. It is saved in `sky_used`, so a restart doesn't begin it again. After that the people are tired until tomorrow and say so, and hands still work. Somebody who uses all of it costs about 3 credits by estimate, most of it for voices. What is said is counted for whoever said it; the thoughts and voices of a world that several people look at, for the first of them.

Nothing runs for a world that nobody looks at. The 47 lines that are needed most are sound files in `private/voices`, made by `scripts/voices.py`. Run the script after changing `Lines.cs` or a voice in `Cast.cs`. When somebody speaks to a world in another language than English, the AI translates each ready line once, and its voice is made when the line is said.

## Worlds

Everybody has one world of their own, in `sky_world`, and one instance serves everybody who is alone. Inviting a friend marks the world as shared and moves it to an address with `?world=`, which is an instance of its own. From then on only that instance writes it down; if no page could be moved, the old one goes on. The one whose world it is can stop sharing it, which gives it a new address that nobody knows. A friend can leave it and be forgotten there. While nobody looks, a world stands still; `Away.Pass` catches up with a few days at most when somebody returns.

A world that nobody looks at any more is written down and closed under the same lock that opens worlds, so whoever comes at that moment gets the newest one.

## What is kept

`HelloUpThereApp.Store.cs` has four tables:

- `sky_world`: one world for each person, as it was when somebody last looked at it. It knows its gods only by a key made from the user id, with the name they chose, and holds what the gods said as far as people remember it.
- `sky_visitor`: the name that a person chose.
- `sky_used`: how much a person has used today of what costs money.
- `sky_forgotten`: the key of somebody who asked to be forgotten, for two days.

**Delete my data** in the About dialog and the deletion of an account run the same code, `ForgetAsync` in `HelloUpThereApp.People.cs`. The person's own world and name go, and `Forget.God` takes them out of the worlds of others, with what people remember of them. A world that is open somewhere could write them back, so `KeepAsync` looks into `sky_forgotten` before it writes anything, and whoever still looks is sent to a new world. What an AI began to write before somebody was forgotten is dropped (`LiveWorld.Forgets`), and an answer to them is not taken in (`Forget.IsStillThere`). Only what a person has used today stays when they press the button themselves, because a new count would give them a new day.

The texts that people remember hold names as words, not as keys. When somebody takes another name, `Names.Say` replaces the old one as a whole word, as it was written or with a capital first letter. When somebody is forgotten, it is replaced by "somebody" in any letter case. So a name may not be a word that the world writes by itself. `Names.IsOrdinaryWord` refuses, before any AI is asked, a name of fewer than two letters or one made only of words from the rules' sentences, the ready lines and the villagers' names; a stored one is shown as the colour. Otherwise somebody called "the" could rewrite what everybody in a shared world remembers by taking another name. The words of the rules' sentences are a list in `Names.cs`: add to it when a rule writes a new sentence. A word that only an AI wrote is not on it.

The daily `CleanUpAsync` deletes worlds and names that nobody has used for 90 days.

## The picture

The server sends where everybody is five times a second (`SkyBeat`), what stands there when it changes (`SkyThings`), and what should be seen or heard at once (`SkyCue`). The browser sends what a hand does (`SkyReach`), and the server decides whether it can be done.

`frontend-node/src/lib/sky/ground.ts` and `Rules/Land.cs` compute the height of the land with the same formula, so that people's feet touch the ground. The enums in `Rules/World.cs` and the lists in `scene/` have the same order. `colors.ts` holds the colours of the day and of the gods, and `scene/stage.ts` puts everything together. A machine that can't keep up gets fewer pixels, and a phone starts with fewer.
