# Intent

## What the app is for

Somebody has a handbook, a contract, a policy or a report and one question about it. They add the document, ask, and get a short answer in which every sentence points at the exact words on the page that it came from. They trust the answer because they can see the words, not because an AI sounds sure.

## Principles

- A sentence without proof is not shown. Code finds its quote in the document, word for word, and checks the sentence's numbers and dates against the quote. A name may also come from the text around the quote, the question or the document's name. What the code can't check is refused.
- "The documents don't say" is an answer. The app never guesses.
- The page says how many sentences were refused, and why.
- A document is its owner's alone. A link shows the question, the answer and the quoted words, with the documents' names when they passed a check of their own. It never shows the document, or any word of it besides the quoted ones.
- Little text, plain labels. The only colour is the marker, and it only ever means "these exact words".
- No AI route that keeps or trains on what people send.

## Decisions

- 2026-12-26, agent, on the builder's brief: the search for passages is word matching in code (BM25), not embeddings, so that no second service reads the documents and the same question always gets the same passages. Its cost is that a question in other words than the document's can miss.
- 2026-12-26, agent, on the builder's brief: a scanned PDF is refused with a plain message. Reading pictures of pages would send whole documents to an OCR service.
- 2026-12-26, agent, on the builder's brief: an answer whose words hold a link, an email address or a phone number gets no link, because nobody can check where it leads.
- 2026-12-26, owner: the proof check is the app's promise. A number matches as a whole token, a date in figures as a date, a name at the start of a sentence is checked like any other, and what the checker can't verify is refused, also when that refuses a fair sentence.
- 2026-12-26, owner: a reader of a link gets exactly what the owner saw before sharing and what the page says: the quoted words, and no text around them.
