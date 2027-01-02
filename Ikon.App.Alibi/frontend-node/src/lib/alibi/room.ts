const KEY = 'alibi.room';
const LETTERS = 'abcdefghjkmnpqrstuvwxyz23456789';

/** Somebody who comes back on another day gets a new room, because people may still have the link to the old one. */
const KEPT_HOURS = 6;

const newRoom = () => Array.from(crypto.getRandomValues(new Uint8Array(10)), (value) => LETTERS[value % LETTERS.length]).join('');

function ownRoom(): string {
  const now = Date.now();
  try {
    const [room, since] = (window.localStorage.getItem(KEY) ?? '').split(' ');
    if (room && now - Number(since) < KEPT_HOURS * 3_600_000) return room;
  } catch {
    // A browser that keeps nothing gets a new room for each visit
  }
  const room = newRoom();
  try {
    window.localStorage.setItem(KEY, `${room} ${now}`);
  } catch {
    // The room is in the address, so a reload still finds it
  }
  return room;
}

/** Gives a page without a room one of its own, so that the first screen is a case already. A shared case gets a room for itself, and leaves the game that is on alone. */
export function enterRoom(): void {
  const url = new URL(window.location.href);
  if (url.searchParams.get('room')) return;
  url.searchParams.set('room', url.searchParams.get('case') ? newRoom() : ownRoom());
  window.history.replaceState(window.history.state, '', url);
}
