# Intent

## What the app is for

Somebody with a spreadsheet of a company's numbers (sales by month, a survey, a budget) gets a news story about it that they can check and pass on. Ordinary arithmetic finds what is in the file and works out every figure. An AI only chooses which findings make the story and writes the words around the figures. The reader can press any figure to see its working and the rows it came from.

## Principles

- No number in a story comes from an AI. A sentence that the figures do not bear out is not printed, and the story says how many were left out.
- Nothing is left out without saying so: rows, sheets, columns, long cells and sentences.
- A file is its owner's alone. The AI gets names and worked-out figures, never the file or its rows. A reader of a shared story gets the story with its charts and figures, which are sums, averages and counts for each group or date, and never the file or the rows behind a figure. Where a group has one row, its figure is that row's number, and the page says so.
- What can be read two ways (1.234, 3/4/2025) is never read silently: the story says how it was read.
- It looks like a publication, not a dashboard: one page to read from top to bottom, little text around it.
- Every story ends with what the data cannot tell.

## Decisions

- 2026-12-26, agent, on the builder brief: the writer is Claude Haiku 4.5, because Haiku 5.5 took 20 to 30 seconds for a draft in local runs and 4.5 took 5 to 8. On Anthropic's own route both keep what they are sent for 30 days and train on nothing.
- 2026-12-26, agent, on the landing review: the writer runs on Amazon Bedrock in the EU or the US, which keeps nothing of a call.
- 2026-12-26, agent, on the builder brief: the ready stories' words were drafted by the same model and then edited by hand; they go through the same checks as any draft each time the app starts.
