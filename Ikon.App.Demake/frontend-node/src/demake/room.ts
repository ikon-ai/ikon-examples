/**
 * Everyone who opens the same `?room=` link shares one console. A first visit has no
 * room, so it gets one of its own, which this browser keeps for the next visit.
 */
const ROOM_KEY = 'demake.room';
const LETTERS = 'abcdefghjkmnpqrstuvwxyz23456789';

function newRoom(): string {
  return Array.from(window.crypto.getRandomValues(new Uint8Array(12)), (value) => LETTERS[value % LETTERS.length]).join('');
}

function savedRoom(): string {
  try {
    const saved = window.localStorage.getItem(ROOM_KEY);

    if (saved) {
      return saved;
    }
  } catch {
    // The browser can't read what it saved: the room below is new on every visit
  }

  const room = newRoom();

  try {
    window.localStorage.setItem(ROOM_KEY, room);
  } catch {
    // Not saved, so this visit still gets a room of its own and never one that strangers share
  }

  return room;
}

export function enterRoom() {
  const url = new URL(window.location.href);

  if (url.searchParams.get('room')) {
    return;
  }

  url.searchParams.set('room', savedRoom());
  window.history.replaceState(window.history.state, '', url);
}
