# Intent

## What the app is for

Somebody has asked a few suppliers for offers and now holds two to six documents that can't be laid side by side: different currencies, prices per unit or in total, with or without VAT, a yearly fee in the small print. They say what they need, add the offers, and get one table in which every answer comes with a quote from the supplier's own document and every score is arithmetic they can check. They can check the table themselves, because pressing any cell shows the words it is based on.

## Principles

- The AI only finds. Code proves each quote in the offer word for word, reads every number and date from the offer's own words, and does every sum. A number that the AI worked out is never shown as the offer's.
- A cell that can't be proven says "Not proven" and counts as not stated. A number with two readings is shown both ways and is not guessed. When an offer does not state something, the cell says "Not stated".
- The scoring is one file that a person can read and change (`Rules/Scoring.cs`), and the total is a sum shown on the page.
- An offer is a confidential document, and only its owner can read it. A link shows the table, the scores and the quoted words, and never an offer.
- The page has little text and plain labels. Its one colour marks the proof, the offer that leads and what a person should read (`branding/brand.md`).
- No AI route that keeps or trains on what people send.
- Shortlist is not procurement or legal advice, and the page says so.

## Decisions

- 2026-12-26, agent, on the builder's brief: a person has one comparison at a time. Requirements, offers and findings are one board, so there is nothing to mix up and "Delete my data" has one thing to delete.
- 2026-12-26, agent, on the builder's brief: a link shows the table as it was when it was shared or last updated. What a safety model checked is what a reader sees, and a later change needs "Update the link".
- 2026-12-26, agent, on the builder's brief: a colleague's weights travel in the link (`?board=…&w=5.3.2`) and are stored nowhere. The owner opens that link and takes them over, or not.
- 2026-12-26, agent, on the builder's brief: one price line that does not hold makes the whole price "Not proven". A sum without it would make the offer look cheaper than it is.
- 2026-12-26, agent, after measuring on public rate cards: when the AI gives a number that is not in the quoted words (it multiplied, added or converted), code reads the one number of those words that fits, and says so. With two that fit, nothing is proven.
- 2026-12-26, agent, after measuring: a quoted row with several figures is proven and marked with a dot, because code can't tell which column a requirement asks about. In two measured runs the AI picked the wrong column or row once each.
- 2026-12-26, agent, after measuring: the finder is Claude Haiku 5.5. Haiku 4.5 filled a table in 3 to 4 seconds and built quotes of its own in a quarter of the cells; 5.5 takes about 15 seconds and copies.
