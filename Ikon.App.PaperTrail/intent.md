# Intent

## What the app is for

The app is for somebody back from a work trip with a pocket of receipts, and for the person who has to approve the claim. The traveller photographs or drops the receipts, an AI copies each one, and the app's own code then does the auditing: adds the lines, checks the VAT and the total, converts the currency, applies the company's rules and finds duplicates. Where a receipt and the code disagree, the figure is marked on the picture with both numbers. The result is a report that can be exported, printed, and sent to an approver by a link.

## Principles

- An AI copies and never calculates. Every sum, VAT amount, conversion, limit and total on a page is worked out by tested code. The owner's page works them out at the moment it shows them, and an approver's page shows them as they were when the report was sent.
- No figure is ever changed for the person. A mismatch is shown with what the code computed and what the receipt says, and only a tap by the person corrects it. What was read stays visible beside the correction.
- The company's rules are one plain file (`Rules/Policy.cs`) that a remixer edits. No model reads them, applies them or waives them.
- Rates are a dated table in the app, never a live service. Rounding is half up, and the page says so.
- A picture is for its owner only. It is kept in the database with a bar over the card number where the AI found one, is not kept at all when a card number on it could not be covered, and never goes behind a link.
- Words that came from a picture, and an approver's line, are checked before anybody else sees them. What could not be checked is not shown.
- The sample trip always works, without a camera, a database or any AI.
- Little text, one highlighter.

## Decisions

- 2026-12-26, builder: rounding is half up (away from zero), not banker's. It is what an invoice and a person do, and the tests check it.
- 2026-12-26, builder: a report is named by the days of its receipts and nobody types a name, a note or a merchant. A correction is a number, a date or a choice from a list, so nothing a person types needs checking except an approver's line.
- 2026-12-26, builder: an approver's link carries figures and marks and no picture. An approval is for the fingerprint of the figures that were sent; a report that changes afterwards has to be sent again.
- 2026-12-26, builder: anybody with the link can decide, once, except under the user id that sent the report. The link is the key; no approver list is kept.
- 2026-12-26, builder: a picture is written to the database only after it was read, so that a card number the AI found is painted over first. One that could not be read is never saved.
- 2026-12-26, builder: a PDF is read and not shown. Its marks are in the list beside it.
- 2026-12-26, owner: card numbers fail safe. When the AI saw or copied a card number and the app can't tell where it is, the picture is not stored; the figures are.
- 2026-12-26, owner: reading a printed number is code's job and is exact. A price such as "1,899" that can be two numbers is settled by its line, and when the line does not settle it the person is asked. Nothing is guessed.
- 2026-12-26, owner: an approval is for the exact report the approver saw, corrections included, and the approver is shown every corrected figure with what was read. A report has one link, which its owner can always stop.
- 2026-12-26, builder: alcohol, a weekend, an old receipt or a missing VAT number are marked and left to the approver. The app does not subtract anything from a claim.
- 2026-12-26, builder: the marks on a photograph stand where the AI said the figure is. That place is the one thing on a page that code does not check.
