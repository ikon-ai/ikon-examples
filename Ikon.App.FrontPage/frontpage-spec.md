# Front Page

> How the Front Page app works today. Read it before changing how files are read, how figures are worked out and checked, what a model may write, what is printed, or what is kept.

A person adds a CSV or Excel file of a company's numbers and gets a news story about it: a headline, a standfirst, three to five parts that each have a chart, and a closing part on what the data cannot tell. C# finds what is in the file and does all the arithmetic. A language model chooses which findings make the story and writes the words around the figures. Every figure in the text can be pressed to see how it was worked out and, for the file's owner, the rows it came from, each with its row number in the file. Three ready stories come with the app (a shop's sales, a customer survey, a department budget), so the first page is a story already.

## Pages

Every person has an instance of their own (`SessionIdentity` is the user id), and a visitor who has not signed in is a user of their own as well. Somebody who opens a shared story reads it in their own instance, which gets the story from the database and never the file.

- A page opens on the person's newest story, or on the first ready story when they have none or the database has not answered within two seconds.
- "Your spreadsheet" takes a file. While the story is made, the page lists what the desk has found (`frontpage-wait`). The page that sent the file is taken to the story when it is ready, unless it has opened something else in the meantime; the story is then in "Stories".
- `?story=` shows one story: the person's own, or one that its owner gave a link. Anybody else's is "private or gone". When the database can't be read, the page says that the story can't be read right now and offers to try again.
- The owner's line above a story has "Write again", "Share by link" or "Stop sharing", and "Delete". "Stories" lists the person's stories and the ready ones, and "About" says where things go and has "Delete my data".
- "Print" prints the page. On paper there is no masthead, every chart is drawn with nothing lit, every sentence is in full ink, and each figure carries the number of its line in "How each figure was worked out" (`@media print` in `frontpage.css`).

The app sets no limit on how many instances run at once (`MaxInstances = 0`, `MaxInstancesPerUser = 0`), so a link that many people open is not refused. `MaxShards` is 1: all pages of one person share one instance.

## A file becomes a sheet

`Press/Sheet.cs`. Only the first sheet of a workbook is read. The row that names the columns is the first of the top twelve rows that has at least six tenths as many cells filled as the widest of them, holds a word and holds no number, so a title above the table is passed over. A year counts as a name when the cells under it are not years too ("Region, 2023, 2024"). When no row looks like names, the first full row is taken and the closing part says that it holds numbers and is in no figure. A row whose first filled cell is "Total", "Sum" or the like is left out, so that nothing is counted twice. Every kept row keeps its row number in the file (`Sheet.Lines`).

A column is a number or a date only when every cell in it can be read as one. Numbers may carry spaces between thousands, a decimal comma, a minus before or after a sign of money, and a sign of money or a percent sign, which becomes the column's unit when every cell has the same one. In a workbook the sign is in the cell's number format: 15% is kept as 0.15 and is read as 15 with the unit %. A number with a leading zero is a code. Time is read as a date, a month ("2025-03", "Mar 2025", "March"), a quarter ("Q2 2025", "Q2") or a year in a column called a year. The text of a cell loses braces, « », line breaks and characters that cannot be seen before it becomes a group's name.

Dates that look like days are not always days (`Times.StretchOf`). When all dates of a column are the first or all are the last day of a month, they are months (a workbook keeps "Jan 25" as 1 January), or quarters or years when they fall only on those. When they are seven days apart they are weeks, each named by its date ("the week of 6 Jan 2025"). The closing part says so.

Nothing that can be read two ways is read silently (`ColumnGuess.Decide`, `ReadNotes.Said`):

- A column in which every number with a mark has one mark and three digits after it ("1.234", "12.500") fits whole numbers and decimals. It is read as whole numbers, unless a cell starts with 0 or an unmarked cell has four or more digits, which only a column of decimals has. The closing part gives an example and how it was read.
- Dates with slashes that fit day/month and month/day are read the way that puts them at even steps, and with the day first when that does not settle it. The closing part gives an example and how it was read.

Limits (`SheetLimits`, and 8 MB for the file in `FrontPageApp.Desk.cs`): 20,000 rows, 40 columns and 400,000 cells; more is refused. A cell is cut at 200 characters, and a file whose cells have more than 8 million characters together is refused, because an Excel file keeps a repeated text once. An Excel file is a zip: one whose parts say that they unpack to more than 100 MB is refused before it is read, by the sizes that the zip states. A workbook that Excel has encrypted is not a zip but holds one, and is refused (`Sheet.IsEncrypted`).

What reading left out is counted (`ReadNotes`: cut cells, other sheets, lines above the column names, total rows) and is said in the story's closing part.

## Findings

`Press/Findings.cs`, `Desk.Read`. The desk decides what the columns are:

- An **amount** is a number column that is not a code (a name such as "id" or "code", a name that ends in "no" or "number" or "#", or at least five whole numbers that are all different with no gap between the lowest and the highest, as row numbers are). "Number of orders" and "# of visits" are amounts. It is added up, or averaged when it is a score, has a percent sign, or its name says so ("rate", "price", "score", "days", "hours" and others in `AveragedName`). A score is a column of whole numbers whose name says so, or whose numbers run from 1 to 5 and whose name does not say that it counts something ("quantity", "units", "orders"). An underscore in a name counts as a space. Money comes first, then scores, then the rest.
- **Time** is the first date column, in the finest stretches of which there are at most 31 (days) or 60 (weeks, months, quarters, years). When a file of days is told by month, quarter or year and its days do not fill the first or the last of them (rows that end on 5 June), that stretch is left out of trend, step and outlier, and the closing part says so (`Desk.CoverOf`). When fewer than three whole stretches would be left, it stays, the trend counts half, and the closing part says that a change to or from it says little.
- A **group** column is a text column with 2 to 24 different values and at least twice as many rows as values, or, in a table without dates, the first text column that names each of at most 40 rows.

From these it makes findings, each with a chart, its figures, a headline and sentences of the desk's own, and a weight:

- **trend**: an amount over time, first to last, with the highest and lowest stretch.
- **step**: the biggest change between two stretches that follow each other without a gap. Days are held to this too.
- **ranking**: an amount, or the number of rows, by group: the highest, the lowest, the highest's share, and how many times the lowest it is.
- **outlier**: among at least six, one stretch or group that lies at least 3.5 of the others' usual distances from the middle one (scaled as for a bell curve) and is at least half as large again, or as small. The chart can draw the middle one as a line.
- **scores**: how many rows gave each score, the average, and the shares of the highest and lowest score given.
- **gap**: an amount whose name has a plan word as a whole word ("budget", "target", "forecast"; "Plants sold" is none) beside the first other added-up amount in the same unit whose name says what came of it ("actual", "spent", "sales", "revenue") or is the plan's name without the plan word ("Units" beside "Forecast units"): the difference, and the group with the widest gap. A budget beside a headcount gives no gap.
- **link**: among the first five amounts, with at least ten rows that have both, the pair whose Pearson's r, row by row, is at least 0.5 and under 0.98, one that rises together and one that moves in opposite directions. A pair at 0.98 or more is one amount written twice and is left out. Its chart is a grid of 16 by 10 squares that says how many rows fall in each (`Desk.GridOf`), with round numbers at its edges. It holds no row's numbers.

At most nine findings are offered, the heaviest first, and each further finding of the same kind counts 0.7 times as much, so that a story is not five trends.

## Every figure is taken from the rows twice

A figure (`Fact`) has a working (`Working`): one number taken from rows, or two of them and a sum such as "first minus second" or "first as a share of the second". Each number (`Term`) says which column, what is done with it and which rows pass (`Measure`, `Filter`).

`Desk` computes a figure once while it groups the rows. `Proofs.Holds` then takes it from the rows again by its working alone. A finding with a figure that does not come out the same is not offered (`Reading.Refused`, logged as a count). The same working gives the owner the rows behind a figure (`Proofs.RowsOf`), with the number taken from exactly those rows once more beside them.

Figures are printed by `Print`, with the invariant culture. A fall is printed without its minus sign, so the sentence has to say that it is a fall. An amount under 0.01 and a change under 0.05% keep two digits that count, and a share from 99.5% up to but not at 100% keeps one decimal, so that nothing small prints as 0 and nothing short of all as 100%. A change is a share of the size of what it began from, and the slip prints that as "÷ |−100|" when it began below zero.

## What a model writes, and what is printed

`Press/Brief.cs` is what the model is told and given: the findings by letter, each figure as a key such as `{b.change}` with what it prints as and what it is about, and the closing part. It gets the names of columns, the names of groups that carry a figure or are named in the closing part, and the figures. It never gets the file or a row. In a short table with one row for each name, a name's figure is that row's number. Everything from the file is between « and », and those marks are taken out of the file's own words.

The model (`FrontPageApp.Desk.cs`, Claude Haiku 4.5, 30 seconds at most) hands in a headline, a standfirst and parts with a heading and sentences (`Draft`). `Editor` (`Press/Story.cs`) prints a sentence only when all of this holds:

- every key in it is a figure of that part's finding (for the headline and standfirst: of any finding told), and it has at least one;
- outside its keys and the file's own names it has no digit and no number in words ("one", "both", "two", "half", "double", "second", "most of", "percent"; "from one month to the next" is let through);
- it does not say why ("because", "due to", "driven by") or what comes next ("will", "expect", "expected");
- every word that states a direction ("rose", "climbed", "fell", "dropped") has a figure that went that way in the sentence: a figure that is a rise or a fall, or two plain figures of one finding that the desk compared (its first and last stretch, the two sides of its biggest step, plan and outcome). "Sales climbed from" 600 "to" 150 is refused;
- for every figure that is a rise or a fall, the nearest word of direction is its own, and there is one. Weaker words count here too ("up", "above", "more", "down", "below", "less"). A sentence with a rise and a fall is checked for each: "revenue fell" beside a rise "while returns rose" beside a fall is refused. Of two words equally near, the one that states the direction counts, then the one before the figure. A weaker word that is nearest to no rise or fall is not checked;
- a word such as "highest" or "lowest" stands only in a sentence with a figure that the desk found to be that extreme;
- when the sentence names any group or stretch of time of its findings, every figure that is about one or two of them has one of them as the last such name before it or the first after it. The names are those of all groups of the finding, also of groups that the chart has no room for, and years ("2023"). A name of four or more characters counts in any case ("north"), a shorter one only as the file spells it, and a month counts by its name alone or in full ("December" for "Dec 2025", when the finding has one December). "North led with" South's figure and "came to" the figure of 2020 "in 2023" are refused. This looks only at which name stands nearest: a sentence that names two groups and gives both their figures in an order that fits is printed, whatever else it says about them. A sentence that names no group is not checked for this, because it may follow one that did;
- it is at most 260 characters (110 for the headline) and holds no link, address or markup.

A heading has no figure: it may hold no number, no "why", and no word for a rise or fall that no figure of its finding shows; otherwise the desk's own title is printed. A part has at most three sentences and a story at most five parts, each on another finding. Where no sentence of a part is printed, the desk's own sentences stand in, and a story has at least three parts when the file gives three findings. When the model fails or is too slow, the whole story is the desk's own, the page says so, and "Write again" asks once more. The byline says "Words by AI" only when a sentence or a heading of the model is printed (`Story.IsDeskOnly`). Before the day's count and the model, the desk puts its own story together once, so a file that it cannot print costs the person nothing.

What was not printed is never kept. Under the story, "How each figure was worked out" lists every figure, and below it the story says how many of the model's sentences were not printed and why, each reason once.

The editor cannot check a claim that has no figure and none of the listed words, such as an adjective. A heading that is refused is replaced by the desk's title and is not counted among the sentences that were not printed.

## What the data cannot tell

`Press/Limits.cs` writes the closing part from what the desk counted: fewer than 30 rows; no dates, or dates that are all in one stretch; fewer than six stretches of time; months without a year; a first or last stretch that the file's days do not fill; weeks, months, quarters or years without rows, and how many days have none; rows without a number in one of the first three amounts; in the first two group columns, a group of fewer than five rows; that two amounts moving together shows no cause; which columns were added up and which averaged, and that this was chosen from their names and the numbers in them; columns that play no part; what reading left out; and every cell that could be read two ways, with how it was read. A story's closing part is written for the findings it tells (`Editor.Edit`), so a column that only an untold finding uses is named as playing no part. The last line is always that the file says what happened, not why, and nothing about what comes next.

## The page

`frontend-node/src/lib/frontpage` draws a story from the JSON that the server sends and decides nothing. The chart of a part stays in place while its sentences pass (beside them on a wide page, pinned above them on a narrow one). The sentence nearest the reading line is the one being read: it is in full ink, and the names its figures are about light up in the chart. A chart draws itself once, when it first comes into view. The slip of a figure shows its working with up to four decimals, and the browser sends the story, its wording, the figure and the number of its working with a request for rows; the server answers only for the story and wording that the page still shows, and the page shows rows only beside the figure they were asked for. Bars have a zero line, so a loss is drawn to its left. A chart of bars draws as many rows as its box has room for, keeps the ones the sentence being read is about, and says how many fit.

Colours and typefaces are in `branding/brand.md`, in the theme in `FrontPageApp.cs` and in `frontpage.css`, and they must match.

## Whose AI gets what

| Service | Gets | Keeps |
|---|---|---|
| Anthropic Claude Haiku 4.5 on Amazon Bedrock, in the EU or the US (`WriterRegions`) | the names of columns, the names of groups that carry a figure or are named in the closing part, the figures, and the closing part | nothing; trains on nothing |
| OpenAI moderation | every word of a story that a reader would see, when its owner asks for a link | nothing |

"About" says the same in plain words, and the line under "Ready stories" says the first of these. The log names a person by user id, a story by the beginning of a hash of its id, and a failure by the name of its type. It never holds a file's name, a column's name, a figure or a sentence.

## What is kept

Everything about a person is in database tables (`FrontPageApp.Store.cs`). The app keeps no per-person state in files.

- `frontpage_story`: a story as JSON, its headline, the file it was made from, the file's name, and whether it has a link. At most 12 for a person; a thirteenth is refused until one is deleted. Nobody but the owner reads the file.

**What a story holds, and so what a reader of a link gets.** The names of columns and groups; the charts, which are sums, averages and counts for each group or stretch of time, and for a link a count of rows in each square of a grid; the figures of the printed sentences with their workings (which column, what is done with it, which group); and the closing part. It holds no row of the file and never the two numbers of one row. Where a group or a date has a single row, as in a table with one row for each name, that group's figure is that row's number: the link's label, "About" and the slip of a figure say so. The rows behind a figure are sent only to the owner, on request, and to anybody for a ready story. A story saved by an older version of the app may hold points of a link chart in the database; they are dropped when the story is read and never reach a page.
- `frontpage_used`: how much a person has used today and yesterday of what costs money.
- `frontpage_forgotten`: that somebody deleted their data and when, under a hash of their user id, until the first night after it is a day old.

**A link.** "Share by link" first refuses a story that holds anything that looks like a link, an address or a phone number (`Decency.Address`), then has a moderation model read every word a reader would see (`Story.Words`). A story it refuses, or one that could not be checked because the model failed or gave no scores, gets no link. The link is given to the wording that the page showed: if the story was rewritten or deleted on another page in the meantime, it gets none. "Write again" on a shared story switches its link off, because nobody has checked the new words, and every page of the owner that shows the story says so. Whether it had a link is what the database says when the wording is replaced. While a story is being written, "Share by link" is off. A page that already shows somebody else's story goes on showing it until it is reloaded.

**Deleting.** "Delete" removes one story with its file. "Delete my data" is in "About" on every page, for people who have not signed in too, and the deletion of an account runs the same code (`EraseUserDataAsync`). It deletes the person's stories, files and links. A file that began to arrive before the deletion is not read, not sent to a model, not saved and not shown, however long its upload takes: the time is taken when the upload starts and is kept with the turn at the desk (`Desks`, `Turn.Since`). `Keeping` refuses the file in the person's own instance, and the statement that saves a story checks the mark in `frontpage_forgotten`, so no other instance writes it either. A story, a list or a file that was being read from the database when the person deleted their data is dropped when the read is done. The deletion of an account runs in the app's shared instance, which publishes a signal (`SomebodyForgotten`); the person's own instance hears it, clears their file and list from memory and takes their open pages off their stories. An instance that misses the signal shows a story until its page is reloaded and can save nothing. Every night the app deletes the stories that nobody has opened for 90 days, the counts from before yesterday and the old marks (`CleanUpAsync`).

A story that can't be saved is tried three times, and an attempt that finds the row already there counts as saved. After that the page says that it couldn't be saved.

## What a day may cost

For each person and UTC day (`DailyLimit` in `Press/Rules.cs`): 12 stories, 24 rewrites and 20 links. Each is counted in the database in one statement whose result decides whether the person gets it, before the model is called. When a count can't be saved, the model is not called, and the person is told that the desk can't take a story right now, not that the day is used up. "Delete my data" keeps the count. One story at a time is written for a person, whichever of their pages asked. Whoever begins one holds a turn (`Desks`), and only that turn frees the desk: an upload that fails after its page has closed does not end a story that another page began since.

A draft cost between 0.003 and 0.005 credits in local runs on 26 December 2026.

## Measuring

Local runs on 26 December 2026: the draft for the shop file took 5.5 to 6.1 seconds on Bedrock in the EU and the US, called with the IKON tool, against 7.8 on Anthropic's own route; a 114-row file became a story 5.1 seconds after it was sent; the page drew 60 frames a second, with no frame over 25 ms, while a script scrolled a whole story in nine seconds at 1440 by 900 and at 390 by 844.
