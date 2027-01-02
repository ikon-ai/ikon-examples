# Intent

## What the app is for

Two people who share no language talk across a desk: a clinic's reception, a hotel's front desk, a meeting on a building site. One phone lies between them. Each has half of its screen, holds a button to talk, reads what the other said in their own language and hears it spoken. A second phone can take the far half, for a call across a room. It must be fast, never pass on words it is unsure of or a translation it can't vouch for, and keep nothing unless both people ask it to.

## Principles

- Little text: a state is one word, and every word on a half is in that half's language.
- The speaker always sees what was heard, in their own words, before or while it is passed on.
- Unsure is said plainly, with "Say it again". Nothing is guessed.
- Nothing is kept after a conversation unless both halves say "Keep".
- Speech, checks, translation and voice use only services that keep nothing and train on nothing.
- C# decides whose turn it is, who is shown what, and what is kept. The AI hears, translates and speaks.

## Decisions

- 2026-12-26, agent, on the builder's brief: the safety check passes on illness, injury, thoughts of self-harm and reported violence, and refuses a threat made to the listener. A desk has to hear the first, and no desk needs the second interpreted.
- 2026-12-26, agent, on the builder's brief: a second phone joins only when the first phone lets it in, because the code is short enough to read aloud and so short enough to guess.
- 2026-12-26, builder: a second phone that is let in reads and hears nothing that was said before it joined.
- 2026-12-26, builder: a phone that leaves before both have answered the ending counts as "Don't keep". Nobody answers for the other.
- 2026-12-26, builder: an early translation is used only for exactly the words that were settled, a sentence that may lack its end is never passed on without its speaker confirming it, and every translation is read a second time for denials, names and numbers and refused on doubt.
- 2026-12-26, agent, on the builder's brief: deleting one's data also takes one's lines out of the copy of a transcript that the other person kept. The other person's own lines stay theirs.
