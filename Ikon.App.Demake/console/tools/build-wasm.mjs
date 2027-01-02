#!/usr/bin/env node
/**
 * Build the console and put it where the browser can find it.
 *
 * The module is COMMITTED, next to the TypeScript that loads it, because the
 * app has to build for someone with no Rust toolchain — the same reason every
 * other generated file in this repo is committed. Run this whenever the crate
 * changes and commit the result alongside it.
 *
 *   node tools/build-wasm.mjs           build, verify, install
 *   node tools/build-wasm.mjs --check   verify the committed copy is current
 *
 * The verification is the part that matters. The module must have **no
 * imports** and must export `memory`, or an `AudioWorkletGlobalScope` cannot
 * instantiate it: a worklet has no module loader, no `fetch` and no DOM, so
 * there is nothing to satisfy an import with. A stray `println!` or a panic
 * path reaching for a host function turns into an import, and the failure
 * surfaces as a console that is silent in the browser and fine everywhere else.
 */

import { execFileSync } from 'node:child_process';
import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname, join, relative } from 'node:path';

const HERE = dirname(fileURLToPath(import.meta.url));
const CONSOLE_DIR = join(HERE, '..');
const BUILT = join(CONSOLE_DIR, 'target', 'wasm32-unknown-unknown', 'release', 'demake_wasm.wasm');
const INSTALLED = join(CONSOLE_DIR, '..', 'frontend-node', 'src', 'demake', 'demake-one.wasm');

const check = process.argv.includes('--check');

function fail(message) {
  console.error(message);
  process.exit(1);
}

if (!check) {
  console.log('cargo build --release --target wasm32-unknown-unknown -p demake-wasm');

  try {
    execFileSync(
      'cargo',
      ['build', '--release', '--target', 'wasm32-unknown-unknown', '-p', 'demake-wasm'],
      { cwd: CONSOLE_DIR, stdio: 'inherit' },
    );
  } catch {
    fail(
      'The build failed. If the target is missing: rustup target add wasm32-unknown-unknown',
    );
  }
}

const source = check ? INSTALLED : BUILT;

if (!existsSync(source)) {
  fail(`No module at ${source}`);
}

const bytes = readFileSync(source);
const module = new WebAssembly.Module(bytes);
const imports = WebAssembly.Module.imports(module);
const exports = WebAssembly.Module.exports(module).map((e) => e.name);

if (imports.length > 0) {
  fail(
    `The module wants ${imports.length} import(s) — a worklet cannot supply any:\n` +
      imports.map((i) => `  ${i.module}.${i.name}`).join('\n'),
  );
}

if (!exports.includes('memory')) {
  fail('The module does not export `memory`, so a host cannot read a single register');
}

// The two halves of the console, each of which a host instantiates on its own
// thread. A rename that reaches only one side of the boundary shows up here
// rather than as a chip that silently does nothing.
const REQUIRED = [
  'demake_vox_init',
  'demake_vox_page',
  'demake_vox_commit',
  'demake_vox_render',
  'demake_vox_left',
  'demake_vox_right',
  'demake_vox_meters',
  'demake_vox_stats',
  'demake_speech_script',
  'demake_speech_voice',
  'demake_speech_say',
  'demake_analog_params',
  'demake_analog_apply',
  'demake_analog_process',
  'demake_iris_init',
  'demake_iris_cart',
  'demake_iris_tiles',
  'demake_iris_palette',
  'demake_iris_layer',
  'demake_iris_commands',
  'demake_iris_map_ops',
  'demake_iris_frame',
  'demake_iris_rgba',
  'demake_iris_page',
];

const missing = REQUIRED.filter((name) => !exports.includes(name));

if (missing.length > 0) {
  fail(`The module is missing ${missing.length} export(s):\n${missing.map((n) => `  ${n}`).join('\n')}`);
}

if (check) {
  console.log(`ok   ${relative(CONSOLE_DIR, INSTALLED)} — ${bytes.length} bytes, no imports`);
  process.exit(0);
}

const current = existsSync(INSTALLED) ? readFileSync(INSTALLED) : null;

if (current && current.equals(bytes)) {
  console.log(`ok   ${relative(CONSOLE_DIR, INSTALLED)} unchanged — ${bytes.length} bytes`);
  process.exit(0);
}

writeFileSync(INSTALLED, bytes);
console.log(
  `ok   ${relative(CONSOLE_DIR, INSTALLED)} — ${bytes.length} bytes, no imports, ${exports.length} exports`,
);
console.log('     commit it alongside the crate change that produced it');
