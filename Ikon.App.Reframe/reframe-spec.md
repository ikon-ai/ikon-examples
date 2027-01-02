# Reframe

> How the Reframe app works today. Read it before changing the crop, the player or the export.

Reframe crops a video to another shape and keeps the subject in the picture. The original plays with the
crop window over it, and the result plays beside it. A new person sees a sample video that is already
cropped. Each person has their own instance, and their videos are theirs alone.

## The crop

A crop is a window size and a list of `CropKey`s, each saying where the window is from a given moment. The
window glides to a key, or jumps to it when the key is a cut. `Crop` holds this arithmetic. The browser
computes the same curve in `crop.ts` for the preview, and `Crop.OffsetExpression` writes it as an ffmpeg
expression for the export, so a change to the curve is made in all three. `CropTest` compares the two in C#.

The window slides along one axis, set by the shapes of the video and the crop. Keys found for one axis can't be
used on the other, so when the person chooses a shape that changes the axis, the app finds the subject again.

## A new video

An upload is read, split into scenes and cropped with no input from the person. A vision model sees up to
three frames from each scene and says where the subject is in each. `Crop.FitKeys` turns that into one key
for a scene whose subject stays still, or two for one whose subject moves. If the model fails, the window
stays in the middle and the person drags it.

ffmpeg runs one job at a time on one thread, and reads the video from its URL, so that the work fits in the
memory of a small instance.

## What is kept, and who sees it

Uploads and exports are private files under `users/{user id}/`, and `reframe_video` has one row for each video with
its crop. Only its owner's own instance reads them, through addresses that stop working after a while. The app has
no way to share a video, so nobody else ever sees one. A guest is a person of their own for each browser.

A row is written when an upload begins, before its bytes arrive. So when the page closes during the upload, the file is still found, and an
upload that finishes after its owner deleted everything is deleted when it arrives. Later saves of a person's own video only update its row,
so a save that comes late can't bring a deleted video back.

- **Delete** on a video is there in every state. It deletes the files first and then the row, so a failed deletion
  leaves the video on the list to delete again.
- **Delete my data**, under About in the header, deletes every video, export and crop of the person, for guests
  too, with the same code as `EraseUserDataAsync` (`EraseAsync`). Today's counts stay, or deleting would lift the
  limits. Deleting an account removes the counts as well.
- A video longer than five minutes is deleted as soon as it has been read.
- `CleanUpAsync` runs daily. It deletes the videos of a person who has not opened the app for 90 days, and uploads
  that never arrived after a day (`Limits.IsLeft`). It also deletes the files under `users/` that no row points at,
  once everything of their person is older than 90 days (`Limits.Strays`): videos from before videos had rows whose
  owner never came back, and what a deletion in another instance left behind. A video from before videos had rows
  gets its row when its owner next opens the app, so this part waits: the first run only writes its time to
  `reframe_sweep`, and nothing without a row is deleted until 90 days after it (`Limits.MaySweepStrays`).
- A crop whose save fails waits and is written again, up to five times, with the next change, and when the instance
  stops. "Delete my data" drops the crops that wait and holds back the writer while it deletes, and frames that were
  cut out before it do not go to the model after it.
- An export checks after it is written that its video still has a row, and deletes itself when the account was
  deleted meanwhile in another instance.
- Two videos that arrive together are counted and written one after the other, so both can't be the eighth.
- Files are deleted with `permanently: true`, and an export is a temporary file, so nothing can be restored.

Before this table the list was a `PersistentUserReactive`. `MoveFilmsToTableAsync` waits for it to load and moves
what is there when its owner next comes. The platform keeps such a list as a row of `ikon_reactive_storage`
or as a file in its user's own part of the app's files. After the same 90 days of waiting, the clean-up deletes the
rows that nothing has written for 90 days, which it finds by the app's scope key and the list's stable id. A file can
be listed only with its user's id, so the clean-up looks for the list files of the people whose videos it has just
deleted, whose ids are in the paths of those videos.

## Where the picture goes

To find the subject, up to 80 still frames of a video, 640 pixels wide and without sound, go to Anthropic's
Claude (`Claude55Sonnet`): kept up to 30 days, calls flagged for abuse up to two years, not trained on. Nothing
else leaves the app. The page says so in one line above the video and in full under About.

## Limits

`Limits` has them, for each person and day (UTC), counted in `reframe_used` in one statement, whose result is then
checked:

| What | A day | When it is used up |
|---|---|---|
| Videos added | 10 | No more uploads until tomorrow |
| Looking for the subject (each new video starts one) | 20 | The window stays in the middle and the person drags it |
| Exports | 20 | No more exports until tomorrow |

A person keeps at most 8 videos, each up to 500 MB and five minutes. A search shows the model at most 80 frames:
three for each scene, one for each when that is too many, and then only the longest scenes (`Crop.Moments`). A
search of 80 frames costs about 0.1 credits, so a person who uses a whole day costs about 2 credits.

## What ffmpeg may read

An uploaded file is only checked by its name, so `Ffmpeg.Input` tells every command to read nothing but MP4, MOV,
Matroska and WebM, and only from a disk or over HTTPS. A playlist named `.mp4` can't make ffmpeg fetch other
addresses. The address of a stored video opens it, so `Ffmpeg.Scrub` takes every address out of what ffmpeg
printed before that goes into an error's text. The log holds only the kind of a failure, never its text, because what
ffmpeg prints can quote a title that is written in the file.

The sample is a clip of Big Buck Bunny by the Blender Foundation, under CC BY 3.0. The licence requires the
credit that the app shows under it.
