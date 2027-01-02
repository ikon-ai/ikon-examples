# Intent

## What the app is for

Stampede is a crowd game for events: a hall full of people with phones and one big screen. Everybody scans a code, becomes one animal in a herd, and plays four short rounds together while a commentator calls what happens. It has to work the moment a phone opens the link, stay smooth with hundreds of phones, and look finished on a projector.

## Principles

- The rules own every clock, round and score. A phone sends only what its person does.
- Nothing is sent per person to everybody: one small state for all, and each phone at most three messages a second.
- A name is on the big screen only after it passed a check.
- Little text: one instruction for each round.
- One sheet of kraft paper and rubber stamps (`branding/brand.md`).

## Decisions

- 2026-12-26, agent, on the builder's brief: a hall is one instance and is never split into shards, because a second shard would be another herd. A full hall says so.
- 2026-12-26, agent, on the builder's brief: no names and no points are stored. Only the day's counts are kept, and for a day or two the mark that somebody deleted their data.
