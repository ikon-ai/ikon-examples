# Snag

> How the Snag app works today. Read it before changing what gets on the list, who may do what in a walk, or how the camera and the AI work together.

Someone walks through a place, filming with a phone and talking. An AI writes the list of faults, and each fault has a picture with the fault marked. Once the owner shares the walk, others follow it live from its link, and the same link opens the finished list later.

## The list

`Walks/Walk.cs` holds the rules of the list and knows nothing of cameras or AI. Every fault gets the next number, and a number is never used again, because people have already said it aloud. A fault that a person took off stays known, so that the AI doesn't put it back.

Everything that changes the list goes through one method in `SnagApp.cs`: what the AI saw, what the person said, and every press.

## Seeing and hearing

`SnagApp.Eyes.cs` takes a still from the running camera every few seconds and gives it to a vision model together with the list so far. The model says what is new and what it has seen before. When the person speaks, the words go with a still from the moment they began to talk, and they count for more than what the camera shows. Only the person's words can correct the list or take something off.

The sample flat shows photos where the camera would be. The app handles these photos in the same way as pictures from a real walk, except that its own photos need no check.

Only the sound of the device that films goes to the speech recogniser (`streamFilter` in `WatchCameras`).

## Close-ups

The camera sees more than the fault: a person, papers on a table, a screen. So no whole picture is ever kept, and the list never shows one. Watchers of a shared walk do see the whole live camera while it films. While somebody films, the newest still and the one from when the person began to talk are in memory. When a fault is found, the server cuts the still to the fault with a margin (`Cut.Of` in `Walks/Walk.cs`, `CutOut` in `SnagApp.Store.cs`) and writes that part as a new picture. The part is never more than three quarters of the picture's width or of its height (`Cut.Most`), also for a large mark or none, so a camera that films in 4:3 does not have its whole picture kept. A vision model and a moderation model then look at the close-up (`Guard.IsPlainPictureAsync`). When it shows a person, or a paper or screen that can be read, or when the check doesn't run, no picture is kept and the fault is on the list without one.

The close-up is the only picture there is, so the owner's screen shows the same file that everybody with the link gets. A fault that the AI could not mark keeps the middle of the picture, after the same check.

Whole pictures from before this rule are cut when their walk is loaded and by the daily job (`CutOldAsync`). Each close-up gets the same check as a new one and is deleted when it doesn't pass (`Checks.KeepsOld`). One that had no mark is deleted. When the check doesn't run while a walk is loaded, the picture is deleted. The daily job stops for the day instead and leaves the remaining pictures for the next one. These checks are not counted against anybody's day, because each stored picture gets one.

## Who may do what

A walk begins only from the start page, for the person who pressed (`StartAsync`). A link never begins a walk and never makes anybody its owner. `Access.Of` in `Walks/Rules.cs` gives everybody one of four parts:

- **Owner**: films, takes faults off, shares, deletes.
- **Helper**: a second device of the owner, let in by the code on the owner's screen. The code works once and is then changed (`AdmitAsync`), so an address that still has it gives nothing. The device is known by its user id afterwards, which the store adds to the walk's list itself. It can film and share, and not delete.
- **Watcher**: anybody with the link, once the owner shares the walk. Watchers get the list and the close-ups, see the camera while it films, point at the picture, write to the person filming and tick faults as fixed.
- **Nobody**: everybody else. They get one page that doesn't say whether the walk exists.

A walk is its owner's alone until the owner shares it (`ShareAsync`), and "Stop sharing" puts every watcher out at once. While it films, the page says "Only you" or how many are watching. The camera goes only to the clients that have a part (`ShowVideo`).

Every page is drawn on the server for the person it is for. The values it is drawn from are `[ServerOnly]`, and each action checks the part of the client that pressed (`Require`).

One device films at a time.

## What others read

Nothing that a person typed or said, and nothing the AI wrote, reaches a watcher before a moderation model has passed it (`Guard.IsFitTextAsync`): what the walk is about, each fault, the summary, what the person filming says, what the AI answers and what a watcher writes. `Walk.ForOthers` gives watchers only what passed. A text that is refused or can't be checked stays with the owner. The owner's page says "Only you see this" on a fault that was refused and "Not checked yet, so only you see this" on one that could not be checked, with a line that says how many texts wait and why (`Checks.Telling`). A check that did not run is tried again after 15 seconds, then after longer waits up to five minutes, while somebody has the walk open, and when somebody opens it (`RetryLater`). When the owner's checks of the day are used up, the next change of the list or the next person who comes tries again. A watcher whose line is refused is told that it wasn't sent.

What a check said of a text of the list is stored in `snag_check` under a hash of the text, so a walk that starts again checks only texts that are new or changed. A moderation answer without scores counts as no check (`Checks.IsFit`).

## Limits

`Limits` in `Walks/Rules.cs` has what one person can use in a day. `snag_use` counts it for each user id, and counting and checking are one statement (`TakeAsync`). "Delete my data" keeps the counts.

| A day | Most | What it pays for |
|---|---|---|
| Walks begun | 20 | |
| Sample walks | 3 | five looks and a summary each |
| Minutes of filming | 30 | the speech recogniser hears the microphone |
| Looks | 500 | a still to the vision model every 3 seconds, each time the person speaks, and the summary |
| Spoken lines | 100 | the AI's answers and the owner's own lines, on the filming phone |
| Lines of a watcher | 30 | checked and spoken |
| Checks | 500 | close-ups and texts |

A look costs about 0.0045 USD, so the worst day of one person is about 3 USD. The looks, the minutes and the checks are the owner's, whoever films. When the day's limit is used up, the filming stops and the page says why. The list, sharing and ticking still work.

## What is kept

`snag_walk` has the walk, `snag_item` its faults with one close-up each, `snag_check` the results of the text checks, `snag_use` the counts of the day. The video and the sound are not kept. The log names a walk by a short hash (`Walk.Tag`), never by its room, and has no words that anybody said or wrote: of a failure it has the kind of the exception and not its message (`Walk.Kind`).

- The picture of a fault that was taken off is not saved any more. It can be put back until the walk's instance stops.
- The owner deletes a walk on its page, also one where nothing was found.
- "Delete my data" under "About Snag" on the start page deletes every walk that a person began, for guests too, and takes their devices out of other walks (`ForgetAsync`). Deleting an account does the same (`ForgetPersonAsync`), and the platform deletes the counts.
- A walk that nobody opened for 90 days is deleted by a daily job (`CleanUpAsync`).
- Open walks are told through the `WalksDeleted` signal and close. A save that comes late writes nothing, because it only writes into a walk that is still there.

The database can be restored to a moment in the last seven days by the app's owner, so the page says "delete" and not "for good".

Stills go to Google (Gemini) and sound to Groq (Whisper). Checks go to OpenAI's moderation and Google. None of them trains on what it gets, by `data/ai/ai_models.json`. Google may keep a flagged call for up to 90 days. "About Snag" and the page before filming say so.
