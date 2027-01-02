/** One recorded note. */
interface Slice {
  buffer: AudioBuffer;
  pitch: number;
  start: number;
  long: number;
  /** Seconds until the note can be heard well. It is started so much earlier. */
  lag: number;
}

type Book = Record<string, [number | string, number, number][]>;

const books = new Map<string, Promise<Book>>();
const files = new Map<string, Promise<ArrayBuffer>>();

const load = <T>(address: string, read: (r: Response) => Promise<T>) => async () => {
  const answer = await fetch(address);
  if (!answer.ok) throw new Error(`${address}: ${answer.status}`);
  return read(answer);
};

function once<T>(kept: Map<string, Promise<T>>, key: string, make: () => Promise<T>): Promise<T> {
  let made = kept.get(key);
  if (!made) {
    made = make();
    kept.set(key, made);
    // The next one who asks tries again
    made.catch(() => kept.delete(key));
  }
  return made;
}

/** The recorded notes of the instruments, loaded when they are first needed. */
export class Bank {
  private readonly slices = new Map<string, Slice[]>();
  private readonly loading = new Map<string, Promise<void>>();

  constructor(private readonly context: BaseAudioContext) {}

  async need(sounds: string[]): Promise<void> {
    await Promise.all([...new Set(sounds)].map((s) => once(this.loading, s, () => this.open(s))));
  }

  /** The recorded note that is nearest to a pitch. Of the drums, the one with that number. */
  find(sound: string, pitch: number): Slice | null {
    const slices = this.slices.get(sound);
    if (!slices) return null;
    if (sound === 'kit') return slices[pitch] ?? null;
    // A note that is played faster than it was recorded sounds better than one that is slowed down
    const away = (s: Slice) => (pitch >= s.pitch ? pitch - s.pitch : (s.pitch - pitch) * 1.3);
    return slices.reduce((a, b) => (away(b) < away(a) ? b : a));
  }

  private async open(sound: string) {
    const [book, bytes] = await Promise.all([once(books, 'book', load('/sounds/sounds.json', (r) => r.json() as Promise<Book>)), once(files, sound, load(`/sounds/${sound}.mp3`, (r) => r.arrayBuffer()))]);
    const buffer = await this.context.decodeAudioData(bytes.slice(0));
    this.slices.set(sound, book[sound].map(([key, at, long], i) => cut(buffer, sound === 'kit' ? i : Number(key), at, long, sound === 'kit')));
  }
}

/** Finds the exact start of a note, because a decoder may move everything by some milliseconds. */
function cut(buffer: AudioBuffer, pitch: number, at: number, long: number, isDrum: boolean): Slice {
  const rate = buffer.sampleRate;
  const data = buffer.getChannelData(0);
  const from = Math.max(0, Math.floor((at - 0.035) * rate));
  const to = Math.min(data.length, Math.floor((at + 0.6) * rate));
  const piece = Math.floor(rate * 0.004);
  const levels: number[] = [];
  for (let i = from; i + piece < to; i += piece) {
    let sum = 0;
    for (let k = i; k < i + piece; k++) sum += data[k] * data[k];
    levels.push(Math.sqrt(sum / piece));
  }
  const top = Math.max(...levels);
  const first = Math.max(0, levels.findIndex((l) => l > top * 0.02));
  const heard = levels.findIndex((l) => l > top * 0.42);
  const start = (from + first * piece) / rate;
  return { buffer, pitch, start, long: Math.max(0.05, at + long - start), lag: Math.min(isDrum ? 0.012 : 0.1, ((heard - first) * piece) / rate) };
}
