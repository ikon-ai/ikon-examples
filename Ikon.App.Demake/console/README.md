# The console's chip

One Rust crate draws the picture and makes the sound. The browser runs it as WebAssembly, twice: once
on the page for the picture, once on the audio thread for the sound.

```bash
cargo test
cargo clippy --all-targets
node tools/build-wasm.mjs           # build, verify and install the module the browser loads
node tools/build-wasm.mjs --check   # verify the installed module
node tools/vox-render.mjs --wav out.wav   # listen to it without a browser
```

The built module is committed at `frontend-node/src/demake/demake-one.wasm`, so the app builds without
a Rust toolchain. After changing the crate, run `build-wasm.mjs` and commit the module with the change.

| Part | What it does |
|---|---|
| `crates/demake-one/src/iris` | The picture: command stream, palette, tiles, map layers, surfaces, fonts |
| `crates/demake-one/src/vox` | The sound: five voices, filter, reverb, chorus, speech |
| `crates/demake-one/src/analog` | The amplifier and speaker |
| `crates/demake-wasm` | The module's memory layout, which `silicon.ts` and `vox-worklet.ts` read |
| `surface-vectors.txt` | What a surface program must compute. This crate and the app's C# tests both check it |

Rules to follow when you change the crate:

- The module imports nothing, because an audio worklet cannot supply an import. `build-wasm.mjs` checks it.
- Every address the module hands out points at a buffer of fixed size. A host asks for an address once and keeps it.
- A register that a frame does not write goes back to its default. The effects board's programs are the
  exception: they keep their values, so one lost frame does not change the reverb.
- A frame runs when it arrives, not when the screen redraws, because map edits and notes travel in it.
- Maths goes through `libm`, so every machine renders the same samples.
