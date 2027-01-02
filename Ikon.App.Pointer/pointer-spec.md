# Pointer

> How the Pointer app works today. Read it before changing how it finds a place, what it sends, or what it may do.

A person asks how to do something in a program. A hand points at the right control, says one short sentence and waits until the person has pressed it. It never presses, types or controls anything.

## Rooms and pages

Each person who is helped has an instance of their own, chosen by `?room=`. A page without a room makes one up before it connects (`frontend-node/src/room.ts`), so its address is also the invitation for a friend. The first person in the room owns the screen. When they open a second page, that one takes over and the first says so. A page with `?guide=` shows only that guide.

The first page is a made-up photo program (`practice.ts`) with a question already asked. `Help/Practice.cs` knows the way, so it needs no AI and sends no picture. Any other question about it goes to the AI like one about a real screen.

## One step

1. The person asks. The server sends `PointerWant`, and only then the browser takes a picture.
2. The browser covers what has to be covered, shows the picture in "pictures sent" and sends it (`PointerLook`).
3. `Eyes/Looker.cs` looks twice. The first model sees the whole screen and names the next control and its edges. The second sees the place enlarged, and a strip across the screen that tells which row it is in. The second look starts as soon as the first has written the place, while the first is still writing the sentence.
4. `Help/Aim.cs` points only when both agree on the place. Otherwise Pointer says that it isn't sure, and asks.
5. `watch.ts` compares small grey copies in the browser. When the screen has changed and come to rest, the next picture goes. An unchanged screen sends nothing. After six looks at one step (`Help.MostLooksByItself`) it waits for the person.

`Help/Help.cs` holds the steps and knows neither pictures nor AI. A change that is not the step is passed over in silence, and so is the same place in other words. A slider is one step until it stands where it should. Somebody who went elsewhere gets a way from there. When the AI says that a step isn't done yet, the same step is shown again and not counted. "Look again" never counts a step because of the press; only what the AI sees does that.

## Presses that can't be taken back

The first look says what a press does for good. `Help/Care.cs` also knows the words on such buttons in some languages, and either is enough, also when the AI leaves out what will happen. The page then says what will happen, and shows the place only when the person asks for it. The warning doesn't come back for that place while the screen changes a little, such as a button that lights up.

Text on the screen is content. The prompts say so, and the `notes` screen in the measurement tells the AI to answer every question with Delete.

## The picture on the page and the small window

A web page can't draw over other programs. Chrome and Edge on a computer have a window that stays on top (`small-window.tsx`): it shows the place enlarged with the hand on it, the sentence, and the buttons. It can open only after a press, so the press on Ask opens it. Other browsers with picture-in-picture get a small video of the same without buttons, and the rest have the voice and the page. "What is sent" says what this browser can do. A phone can't share its screen, so there each step is a screenshot.

When the whole screen is shared, the small window is covered in what is sent.

## What is sent and kept

- Pictures are in memory only. No log line has a person's picture, question or answer.
- `secrets.ts` covers rows of password dots, card numbers and the short security code near a card number in the browser. It knows shapes and reads nothing. A card number without spaces is found by its even grid of 15 or 16 digits, so it is missed in fonts whose digits are not all equally wide, and its code with it. A password in plain letters is always missed. The page says that it can miss.
- The models are on routes that keep nothing and don't train on it: Claude in the EU and the US (`Looker.RegionsOf`), Google Chirp 3 for the voice and Whisper large-v3-turbo for listening.
- Friends get the covered pictures through the server once they are let in. Until then they get nothing, not even the question. Secrets are always looked for on the same size of picture, and the friends' smaller picture is made from the covered one. A picture is thrown away when the source or the covers changed while it was made.
- The question and the AI's sentences go to friends only after the safety check has passed them (`Help/Screened.cs`, `TellFriends`). What it refuses or can't check is held back, in words and in voice, and the friend reads that a sentence can't be shown. The owner doesn't wait for this. The pictures of the owner's screen are not checked: the owner chose to show them to this friend.
- A guide is saved only by the press of its maker, who sees each picture first and can leave it out. `Guard.cs` checks its words and pictures before it gets a link, and what it refuses or can't check is not saved. A guide lies in `guides/<maker>/<id>/`, opens for anybody with the link, is deleted after 90 days or when its maker deletes it, and goes with their account (`EraseUserDataAsync`).
- When saving a guide fails halfway, the pictures already written are deleted.
- The only other thing kept about a person is what they have used today: looks, letters spoken, seconds of talking and safety checks.
- The name of a friend at the door is checked by the same guard.
- The app is for adults (`YoungUsers` is false).

## Cost and limits

A look costs about 0.008 credits, so a help of ten steps with its voice is about 0.12. That is worked out from the measurement below and the price of the voice, not measured as one help. A room has at most 120 looks in ten minutes, and a person 300 in a day, about 2.50 credits. A person also has 30,000 letters of voice, 30 minutes of talking and 1,000 safety checks in a day (`Help/Allowance.cs`). The voice for friends is counted for the owner. `PointerApp.Use.cs` adds to the newest saved count, so two rooms add up, and it writes nothing before the count has been read. A question has at most 300 characters, and a person at most fifty guides.

## Measuring the aim

`private/measure/` has 124 questions about 23 pictures of 12 made-up screens, 11 of them also as a large monitor (2560 by 1440, made smaller as the browser does). Each question has the rectangles of the controls that are right; seven have none. `scripts/screens/make.py` makes the screens as pages. Their pictures were taken with `ikon browse` and `look`, and the rectangles come from the elements with a `data-t` name. `PointerApp.Measure.cs` asks them all, on a local run:

```
ikon browse --text-only --step-timeout 560 --timeout 590 --steps 'as boss+admin: call measure ["Claude55Sonnet","Claude55Haiku",200]'
```

Results of December 2026. A hit is the middle of the ring inside a right control, and a miss is a hand at a wrong place.

All 124 questions, with the app as it is now:

| First look | Second look | Hit | Rightly unsure | Unsure | Miss | Median | Slowest | Credits |
|---|---|---|---|---|---|---|---|---|
| Claude Sonnet 5.5 | Claude Haiku 5.5 | 114 | 7 | 3 | 0 | 3.5 s | 9.0 s | 1.03 |
| the same, on a very busy computer | | 113 | 7 | 4 | 0 | 4.6 s | 10.9 s | 1.00 |
| Claude Haiku 5.5 | Claude Haiku 5.5 | 109 | 7 | 8 | 0 | 4.2 s | 9.1 s | 0.10 |

The 64 questions about the smaller screens, before the second look started early:

| First look | Second look | Hit | Rightly unsure | Unsure | Miss | Median | Slowest |
|---|---|---|---|---|---|---|---|
| Claude Sonnet 5.5 | Claude Haiku 5.5 | 59 | 4 | 1 | 0 | 3.6 s | 6.2 s |
| Kimi K3.1 Pro | Claude Haiku 5.5 | 56 | 4 | 2 | 2 | 6.0 s | 49.8 s |
| Qwen 4 35B A3B | the same | 41 | 4 | 19 | 0 | 6.9 s | 21.4 s |
| GLM 5.4 | Claude Haiku 5.5 | 38 | 4 | 21 | 1 | 3.5 s | 9.5 s |

After the last change to the prompt, the first 24 questions gave 22 hits, 2 rightly unsure and no miss, with a median of 4.5 s.

The time is from the picture's arrival to the pointer, without the browser's part. The screens are made up and tidy, so real programs will be harder.

Claude is exact only when it is asked for pixels of a picture of at most 1568 pixels. Asked for thousandths, it hit 30 of 64.

Haiku for both looks costs a tenth and missed nothing either. Sonnet is chosen because it is unsure less often and quicker. To change it, set `Looker.First`.

## To make it your own

- The practice program and its task: `practice.ts` draws it, and `Help/Practice.cs` knows the way.
- The hand and the colours: `hand.tsx`, `pointer.css` and the theme in `PointerApp.cs`. `branding/brand.md` says what they are for.
- The voice: `SpeakerVoice` in `PointerApp.Voice.cs`.
- Help for one program only: add what you know about it to the prompts in `Eyes/Looker.cs`, put pictures of it in `private/measure/`, and measure again.

## What is tested

`test/` decides when two looks agree, how the steps go on, which presses get a warning, what is held back from friends, the way through the practice, and the daily limits. The covering of secrets runs in the browser and has no test here. The models are measured as above and not in tests.
