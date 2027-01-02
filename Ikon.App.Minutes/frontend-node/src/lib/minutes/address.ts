const LETTERS = 'abcdefghjkmnpqrstuvwxyz23456789';

/** Gives a page without a call one of its own. Whoever has the address can open the call, so it can't be guessed. */
export function enterCall(): void {
  const url = new URL(window.location.href);
  if (url.searchParams.get('call')) return;
  const id = Array.from(crypto.getRandomValues(new Uint8Array(24)), (value) => LETTERS[value % LETTERS.length]).join('');
  url.searchParams.set('call', id);
  window.history.replaceState(window.history.state, '', url);
}
