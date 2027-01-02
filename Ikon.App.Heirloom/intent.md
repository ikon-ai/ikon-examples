# Intent

## What the app is for

An old person who has stories and somebody in the family who wants them kept. The teller talks; a patient interviewer with a warm voice asks one short question at a time; and what was said becomes a book in the teller's own words, with chapters, pull quotes, a timeline of the years and pages that print. The family reads it by a link and can leave a question for the next sitting. It must be usable by somebody of ninety on a phone or a tablet: huge type, one button, calm, no jargon.

## Principles

- Every sentence of the book is the teller's: a sentence may leave spoken words out, and never adds or changes one. C# proves it for every sentence and shows the spoken words behind it.
- The interviewer never puts words in the teller's mouth: no name or figure that is not in the answer it follows, no guessed feeling, one question at a time.
- C# owns the sittings, the order of questions, which chapter a sentence belongs to once named, the trace of each sentence and who may read. An AI only tidies and proposes a follow-up.
- Private by default. Only the teller reads the book, and whoever the teller gives the link.
- The page always tells the teller what could not be heard, kept or checked.
- The stories name real people. Only AI routes that do not train on what they are sent, said plainly on the page, and "Delete my data" for tellers and readers.
- One button to talk, in one place. Little text, plain labels.

## Decisions

- 2026-12-26, builder: the teller taps to open the microphone and taps to close it, because holding a button for minutes is hard for old hands.
- 2026-12-26, builder: a long telling is heard in pieces of at most 90 seconds, each counted, so that nobody has to stop and the cost of a day stays bounded.
- 2026-12-26, builder: a tidying that adds, changes or reorders a single word is thrown away whole, and the app's own plain tidying is used.
- 2026-12-26, builder: chapters are a fixed list in the order of a life. A chapter appears when a sentence belongs to it.
- 2026-12-26, builder: a reader gets only what the safety check passed. The teller always gets all of their own book, with what readers don't get marked.
- 2026-12-26, builder: per-person data is in database tables only. No per-user file state, so nothing is promised that the app cannot delete.
- 2026-12-26, coordinator: a sentence the teller took out is gone for readers everywhere, also from the spoken words behind the sentences beside it.
- 2026-12-26, coordinator: a tidying may leave out sounds of thinking, repeats and whole stretches, and never a "not", in any of the five languages.
- 2026-12-26, coordinator: a question the teller asked for is never replaced by a late follow-up to the answer before it.
- 2026-12-26, coordinator: after a long telling the page never says that nothing was heard when something was. A failure of the recognizer is said once, and what was heard is kept.
- 2026-12-26, coordinator: the erasure of an account empties the teller's open book, and nothing is saved under that id afterwards.
- 2026-12-26, coordinator: the language model is called only on routes that keep nothing of a call.
- 2026-12-26, coordinator: a decade ("50-luvulla", "på 50-talet") is no exact year in "The years".
- 2026-12-26, coordinator: a book is told in English, Finnish, Swedish, German or Spanish, chosen before its first passage. The rule of the book is the same in all of them. Outside English a second model reading takes the place of the word-by-word check of a follow-up question, and it refuses when unsure.
