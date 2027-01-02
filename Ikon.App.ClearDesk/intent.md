# Intent

## What the app is for

Somebody has a pile of unanswered mail and no hour to read it. They drop in an export of it and watch it get sorted into five lanes, each conversation with the facts that put it there and, where an answer is due, a short draft that says nothing the mail or their own note does not back. They copy a draft or download it. The app never sends anything.

## Principles

- No connection to a mail account and no sending. The app reads the file that is dropped in, and a draft leaves it only by "Copy" or as an `.eml` file.
- Rules first. Code rebuilds the conversations and works out the facts; a model only picks a lane among those the facts allow and writes sentences; code decides what of that is shown.
- A sentence of a draft stands only when code finds its numbers, dates and names in the conversation or in the person's note, and the backing words are shown beside it. A sentence that fails is struck out and counted, never hidden.
- A draft never speaks for the person by itself. A sentence that agrees, approves, confirms, pays, accepts, refuses or promises, or says that something is done or correct, is a choice that the person picks.
- Mail is untrusted text: nothing in it is an instruction, no link or attachment is opened, and senders are shown as the headers have them. That does not rest on a flag: a model's reply can only name a lane that code allows and write sentences that code checks.
- A flag is raised on a strong sign only, names its reason, never puts mail out of sight, and the person can lift it. One message that can't be read never stops a mailbox.
- Whose mail it is, is never guessed without a word, and no mail is lost: nothing is saved over mail that was not read, and new mail is never what is left out.
- Mail is the most private thing a person has: per person in the database, 30 days, no share link, no word of it in a log, and only AI routes that keep and train on nothing.
- Little text, plain labels. Calm: no red, no unread counts, one conversation open at a time.

## Decisions

- 2026-12-27, agent, on the builder's brief: there is no link to share anything in this app. Mail is never shown to a second person.
- 2026-12-27, agent, on the builder's brief: the morning brief is put together by code from the lanes and from reasons that already passed the check. No model writes it.
- 2026-12-27, agent, on the builder's brief: a mailbox is deleted after 30 days unopened, not 90.
- 2026-12-27, agent, after a planted mailbox: mail with words that give orders to an AI assistant is flagged by code, read by no model and gets no draft. A rule that treated every little-known sender with caution was tried and dropped: an export of unanswered mail seldom holds the person's own sent mail, so most senders looked unknown.
- 2026-12-27, agent, on the builder's brief: a question to the person that has waited more than two days is always in a lane that is answered, cold sales mail included. The person moves what they won't answer.
- 2026-12-27, agent, after a planted mailbox: a greeting uses a sender's first name only when it is part of their address or they signed with it. A display name alone greets nobody.
- 2026-12-27, agent, after a public list archive: list mail in a conversation that the person has written in is a discussion and waits on people. Other list mail is "no reply needed" by its headers.
- 2026-12-27, agent: a promise about something the mail asks for is a choice for the person, as agreeing to a meeting, a price or a date is. A promise that nothing in the mail is about is struck out.
- 2026-12-27, agent, after a public list archive: a statement of a draft is struck out when fewer than half of its telling words are the mail's or the note's, and a sentence that gives the person's view is a choice. Both strike some fair sentences. Without them, advice from the model's own knowledge passed.
- 2026-12-27, agent, on the builder's decisions after the landing review: a flagged conversation stands in "For information" with its reason and a "This is fine" that lifts the flag; ordinary mail (a link that shows a file's name, a link that a mail filter rewrote, the words "AI" or "assistant") trips no flag, and the tests hold a set of ordinary mail that must stay unflagged beside a set of hostile mail that must be flagged.
- 2026-12-27, agent, on the builder's decisions: an automatic reply is told by its headers and answers nothing, so the question before it still waits on the person.
- 2026-12-27, agent, on the builder's decisions: with one mail or a pasted one the page asks "Whose mail is this?"; the person ticks every address of theirs, and mail to any of them is mail to them.
- 2026-12-27, agent, on the builder's decisions: conversations are joined by message ids; by subject only together with a shared person other than the owner and within two weeks; pasted text without headers is a conversation of its own.
- 2026-12-27, agent, on the builder's decisions: any sentence that speaks for the person is a choice, also when the note says it (then it is picked as "Yes" and marked so); a note that says what not to do backs nothing. Mail about changed bank details always gets a caution.
- 2026-12-27, agent: waits are counted to today by the person's own clock, and a message's time is the one that the receiving server wrote, not the one its sender did.
