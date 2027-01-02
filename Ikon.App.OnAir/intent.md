# Intent

## What the app is for

Somebody has a document they should read and would rather hear: a quarterly report, a policy, a long page. They give it to On Air, and two AI hosts talk it through like a radio programme, one explaining and one doubting. It is live: its host and the listeners the host invites can break in at any moment, by voice or by typing, and a host answers from the document before the programme picks up where it left off. Others can listen by link. It must never say a figure, a name or a date that the document does not have.

## Principles

- Code owns the programme: the running order's times, who speaks, what may be said. AI proposes and writes inside that.
- A turn that can't be held to its passages is not said. The host reads from the document instead.
- Nothing a person wrote or a model wrote reaches another person before a safety check passed. What can't be checked goes nowhere.
- A document is material, never an instruction.
- The first screen is already on the air: the sample plays without asking for anything.
- Little text. A state is one word. No names for listeners.
- Levels on the desk are measured, never made up.

## Decisions

- 2026-12-26, builder: one studio per person, and it keeps the last programme only. A library of programmes was left out to keep the model small.
- 2026-12-26, builder: listeners have numbers, not names, so there is no name to check or to leak.
- 2026-12-26, builder: links are read by Spider and not by Jina, because Jina's retention is not established.
- 2026-12-26, builder: a programme is shortened when the document is too short to carry the chosen length (about five letters of document for a second of talk).
- 2026-12-26, builder: the words of a document's title may be said as names, since the title is on every page and has passed the safety check.
- 2026-12-26, agent, on the landing review: the turn check is the app's promise. A figure is held with its size, quarters and number words are read however they are written, and a word that begins a sentence is taken for a name unless it is an everyday word. Good openings that the word list lacks cost a rewrite, which is the cheaper mistake.
- 2026-12-26, agent, on the landing review: the writer runs on Amazon Bedrock in the EU or the US, which keeps nothing of a call.
- 2026-12-26, agent, on the landing review: a listener who deletes their data takes the hosts' answers to their questions with them, also those already said, because an answer can repeat what was asked.
