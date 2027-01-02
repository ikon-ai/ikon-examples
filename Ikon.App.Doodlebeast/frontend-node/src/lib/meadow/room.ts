const KEY = 'doodlebeast.room';
const LETTERS = 'abcdefghjkmnpqrstuvwxyz23456789';

function newRoom(): string {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (value) => LETTERS[value % LETTERS.length]).join('');
}

/** Gives a page without a meadow one of its own, the same one each time this browser comes back. "?new=1" starts another. A link to one creature's page needs none. */
export function enterRoom(): void {
  const url = new URL(window.location.href);
  if (url.searchParams.get('room') || url.searchParams.get('beast')) return;
  const isNew = url.searchParams.has('new');
  let room = '';
  try {
    room = (!isNew && window.localStorage.getItem(KEY)) || newRoom();
    window.localStorage.setItem(KEY, room);
  } catch {
    // A browser that keeps nothing still finds the meadow in the address after a reload
    room ||= newRoom();
  }
  url.searchParams.delete('new');
  url.searchParams.set('room', room);
  window.history.replaceState(window.history.state, '', url);
}
