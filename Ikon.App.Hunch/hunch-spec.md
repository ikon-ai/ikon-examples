# Hunch

> How the Hunch app works today. Read it before changing how files are read, what the AI may ask, the charts or the picks.

A person adds a CSV or Excel file and gets a board of charts about it. A press on a bar picks its rows, and every other chart then shows only those. They can also ask a question in words. An AI answers it from the data and puts a chart that shows the answer on the board. Three open data sets come with the app, with boards of their own, so there is something to look at before a file is added.

## A file becomes a book

`Book.Open` reads a file twice. The first time decides what each column holds (`ColumnGuess`): a number, a date or text. A column is a number or a date only when every cell in it can be read as one, so nothing is lost by a wrong guess. Dates are kept as text with the year first. The second time fills a SQLite database in memory. A file has at most 200,000 rows, 60 columns and 20 MB.

An Excel file is a zip, so a small one can unpack to more than the server's memory. A file whose parts say that they unpack to more than 200 MB is refused before it is read. The sizes are the ones the zip states. A workbook that Excel has encrypted is not a zip but holds one, so it is refused (`Book.IsEncrypted`). Excel also keeps a repeated text once, so a small file can hold far more text than its size: a cell is cut at 2,000 characters, and a file whose cells have more than 40 million characters together is refused (`BookLimits`).

## Questions can only read

Every chart is an SQL question, and an AI writes the questions while it reads a file that anyone may have written. So the database itself refuses everything but reading (`Book.Ask`): SQLite's authorizer allows only selects, one question runs at a time, and a question that takes more than a few seconds is stopped. There is no file or network that a question could reach.

## Charts and picks

`Chart` is a title, a kind, a question and, for bars and columns, the expression that gives a bar its label. A press makes that expression and the label into a `Pick`.

A question reads from `data`, which has only the picked rows. `everything` always has them all. That is why every chart follows a pick, even one the AI has just made. A chart's own pick is left out of its question, so its other bars stay to be pressed. `Charts.CheckPick` refuses a chart whose expression doesn't give its labels.

Boards are the person's own, and all of their windows show the same one. What is open and what is picked belongs to one window.

## What is kept, and for how long

Everybody signs in, and an instance of the app is one person's. What a person left is in the app's private files, in a folder named by a hash of their id (`HunchApp.Store.cs`): the file as it arrived, and beside it its board as a small JSON file with the same name. The board of a sample that somebody changed is there too. Boards used to be in the person's stored state, and `LoadAsync` moves them over on that person's next visit.

- **Deleting** a file deletes it and its board with `permanently: true`, and both are written as temporary files, so IKON keeps no copy that could be restored. "Delete my data" in "About Hunch" does this for the whole folder with the code that also runs when an account is deleted (`ForgetAsync`). It first stops a question that is running. Today's count of answers stays, or deleting would lift the limit. A file that was still arriving when the button was pressed is not kept.
- **A late change can't bring a file back.** A board is written only while its sheet is still among the person's (`Sheets.Keep`), one write at a time, and a question that was stopped by "Delete my data" writes nothing.
- **Unused files go.** Opening a file writes its board again, at most once a day. Every night `CleanUpAsync` deletes each file and board of which neither was written for 90 days (`Expiry`). It also brings back and deletes for good any file that was deleted without `permanently`, which anybody who can edit the app could otherwise restore for 30 days.
- **Deleting one file** deletes the file, then its board, then its place in the list, so a deletion that fails halfway can be tried again.
- **A deleted account** is deleted in an instance that is nobody's. It leaves its time in `hunch_erased`, under a hash of the user id, for a day. The person's own instance reads it after every board it writes, and deletes the folder again when the account was deleted after it read the files.
- **Stored state goes too.** The day's counts and the boards from before boards were files are the person's stored state, which the platform keeps as rows of `ikon_reactive_storage` or as files. The nightly clean-up deletes the rows, which it finds by the app's scope key, when none of a person's values was written for 90 days. A file is in its user's own part of the app's files and can be listed only with that user's id, which the app doesn't have for somebody who never came back, so such files stay until the account is deleted. An old board is moved over only while its file is still there.
- A board without its file is deleted when its owner next comes. A file without a board is never opened, so it goes after 90 days.

The line under the question bar and "About Hunch" say where things go: the questions, the names of the columns, their most common values and up to 40 rows for each thing the model looks up go to OpenAI, which doesn't train on them and keeps them for up to 30 days. A spoken question is written down by Whisper at Groq, which keeps nothing. Nothing that one person adds, asks or is told is shown to anybody else, so nothing is moderated.

The logs name a file, a chart and a person by id. They never hold a question, an answer, a column's name or the text of a failure, which could quote one: a failure is logged by its type.

## The analyst

`HunchApp.Analyst.cs` runs a language model with tools to ask the data, change the board and pick rows. It gets a short description of the file (`About.Describe`) and never the whole file. A chart is drawn before it is put on the board, and the model gets the reason when it can't be. One question is one change, so Undo takes back all of it.

## Limits

`Allowance` holds what a person may use in a day (UTC), and `Used` is the count, stored for each person and changed in one step with the check. A day has 100 questions and 10 new files. A first board counts as a question. A spoken question is counted once, when the microphone is pressed, because the listening is paid for whether or not words come of it. The microphone is not offered once the day is used up. One question runs at a time for a person.

The model also reports the tokens of every step, and `Allowance.Cost` turns them into credits at the model's price. A question isn't started once the day's answers have cost 3 credits, and a running one gets no further step. Only the credits stop a running question: the 100th of a day is answered like any other. So the answers of a day cost at most 3 credits and one step for a person, whatever is in their files. Writing down speech comes on top. Change the prices in `Allowance.Cost` together with the model.

When the day is used up, one line that says so takes the place of the question bar. Charts, picks, Undo and deleting work as before.

## Drawing

`frontend-node/src/lib/hunch` draws the charts in the browser. The server sends the values and their texts, and the browser sends back the label of a pressed bar. The outline of the land is from Natural Earth, which is in the public domain.
