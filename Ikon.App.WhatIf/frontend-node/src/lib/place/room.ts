const KEY = 'whatif.room';
const LETTERS = 'abcdefghjkmnpqrstuvwxyz23456789';

function newRoom(): string {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), (value) => LETTERS[value % LETTERS.length]).join('');
}

/** The server keeps nothing for any other name (Cabinet.IsRoom). */
function isRoom(name: string | null): boolean {
  return name?.length === 16 && [...name].every((letter) => LETTERS.includes(letter));
}

/** Gives a page a room of its own, the same one after a reload. "?new=1" and a link to a copy start another. */
export function enterRoom(): void {
  const url = new URL(window.location.href);
  if (isRoom(url.searchParams.get('room'))) return;
  const isNew = url.searchParams.has('new') || url.searchParams.has('copy');
  let room = '';
  try {
    const last = window.sessionStorage.getItem(KEY);
    room = !isNew && last && isRoom(last) ? last : newRoom();
    window.sessionStorage.setItem(KEY, room);
  } catch {
    // A browser that keeps nothing still finds the room in the address after a reload
    room ||= newRoom();
  }
  url.searchParams.delete('new');
  url.searchParams.set('room', room);
  window.history.replaceState(window.history.state, '', url);
}
