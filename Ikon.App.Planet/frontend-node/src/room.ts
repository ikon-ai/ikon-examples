// Every visitor gets a room of their own, and the room is part of the address the page connects with.
// So it is chosen here, before the page connects: a new visitor lands in their room at once and sees
// the globe without being sent on from a waiting room first. The server does that sending for any
// client that arrives without a room, and accepts only names of this shape (Rooms/RoomName.cs).
const LETTERS = 'abcdefghjkmnpqrstuvwxyz23456789';
const LENGTH = 12;

// Kept for the tab only. A reload returns to the same room, and a new visit starts a new one, so a
// link given to a friend does not open the person's later visits.
const KEPT = 'planet-room';

function isRoom(name: string | null): name is string {
  return name !== null && name.length === LENGTH && [...name].every((letter) => LETTERS.includes(letter));
}

function newRoom(): string {
  const random = new Uint32Array(LENGTH);
  crypto.getRandomValues(random);
  return [...random].map((value) => LETTERS[value % LETTERS.length]).join('');
}

function keptRoom(): string | null {
  try {
    return window.sessionStorage.getItem(KEPT);
  } catch {
    // Storage is blocked. The room then lasts until the page is reloaded.
    return null;
  }
}

function keepRoom(room: string): void {
  try {
    window.sessionStorage.setItem(KEPT, room);
  } catch {
    // Storage is blocked, as above.
  }
}

export function enterRoom(): void {
  const address = new URL(window.location.href);

  if (isRoom(address.searchParams.get('room'))) {
    return;
  }

  const kept = keptRoom();
  const room = isRoom(kept) ? kept : newRoom();

  keepRoom(room);
  address.searchParams.set('room', room);
  window.history.replaceState(window.history.state, '', address);
}
