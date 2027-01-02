# Agora — open work

The work list for Agora (`agora-spec.md` is what it does today). Ticked items are deleted.

- [ ] **AG-1 — Projections.** Views of the discussion, each kept up to date by its own model: a board,
  a live painting, sound, a design book, a spoken summary. A board and a painting drawn stroke by stroke
  as people talked were built and then removed, because they added noise. They come back once making
  and revising things works well.
- [ ] **AG-2 — Several AI voices.** More than one AI voice on one floor, each with its own stance. The
  floor (`AgoraApp.Floor.cs`) wakes a single voice today.
- [ ] **AG-3 — An overseer.** Something that watches the room and the work and corrects drift.
- [ ] **AG-4 — Pointing at results.** People point at a part of what was made to say what they mean. Today a
  message carries only which thing the person has open.
- [ ] **AG-5 — Voice and phone on the same floor.** People in a voice call or on a phone line take part
  in the same floor as those typing. Today the composer's mic only turns a held recording into a typed
  message (`AgoraApp.Input.cs`).
- [ ] **AG-6 — Compare against plain chat.** Measure the floor against a chat that replies to every
  message, on labelled transcripts.
