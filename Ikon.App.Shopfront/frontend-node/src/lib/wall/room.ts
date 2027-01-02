const KEY = 'shopfront.room';
const LETTERS = 'abcdefghjkmnpqrstuvwxyz23456789';

function newRoom(): string {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (value) => LETTERS[value % LETTERS.length]).join('');
}

/** Gives a page without a campaign a room of its own, the same one after a reload. "?new=1" starts another. A link to a shop page shows only that page. */
export function enterRoom(): void {
  const url = new URL(window.location.href);
  if (url.searchParams.get('room') || url.searchParams.get('shop')) return;
  const isNew = url.searchParams.has('new');
  let room = '';
  try {
    room = (!isNew && window.sessionStorage.getItem(KEY)) || newRoom();
    window.sessionStorage.setItem(KEY, room);
  } catch {
    // A browser that keeps nothing still finds the room in the address after a reload
    room ||= newRoom();
  }
  url.searchParams.delete('new');
  url.searchParams.set('room', room);
  window.history.replaceState(window.history.state, '', url);
}
