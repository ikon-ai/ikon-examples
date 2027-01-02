const LETTERS = 'abcdefghjkmnpqrstuvwxyz23456789';

/** Every errand has a room of its own, named in the address, so that the address is the invitation. A page without one gets a new one before it connects. */
export function openRoom() {
  const url = new URL(location.href);
  if (url.searchParams.get('room')) return;
  url.searchParams.set('room', Array.from(crypto.getRandomValues(new Uint8Array(10)), (n) => LETTERS[n % LETTERS.length]).join(''));
  history.replaceState(null, '', url);
}
