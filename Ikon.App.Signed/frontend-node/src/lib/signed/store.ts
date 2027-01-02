import { appMessaging } from '@ikonai/sdk';
import type { UiComponentRendererProps } from '@ikonai/sdk-react-ui';
import { SignedCueMessage } from '../../generated/protocol/signed-cue';
import { SignedFrontMessage } from '../../generated/protocol/signed-front';
import { SignedGoneMessage } from '../../generated/protocol/signed-gone';
import { SignedHelloMessage } from '../../generated/protocol/signed-hello';
import { SignedHereMessage } from '../../generated/protocol/signed-here';
import { SignedInkMessage } from '../../generated/protocol/signed-ink';
import { SignedPhotoMessage } from '../../generated/protocol/signed-photo';
import { SignedSheetMessage, type SignedSheet } from '../../generated/protocol/signed-sheet';
import { SignedSongMessage, type SignedSong } from '../../generated/protocol/signed-song';
import { SignedSpotsMessage } from '../../generated/protocol/signed-spots';
import type { Cover, Signature, Song, Spot, Sticker, Stroke, SungLine } from './card';
import { Clock } from './clock';
import { readInk, writeInk } from './ink-code';
import { LivePens } from './live-pens';
import { heightOf } from './paint/piece';
import { imageOf, loadImage } from './save/images';

export type Client = NonNullable<UiComponentRendererProps['context']['client']>;

/** What changed, for whoever draws it. */
export type Change = { what: 'cover' | 'spots' | 'song' | 'here' } | { what: 'piece'; id: string; isNew: boolean };

const readSong = (m: SignedSong): Song => {
  const lines: SungLine[] = m.From.map((from) => ({ words: [], start: 0, end: 0, from: from ? from.split(',') : [] }));
  m.Words.forEach((text, i) => lines[m.Lines[i]].words.push({ text, start: m.Times[i * 2], end: m.Times[i * 2 + 1] }));
  for (const line of lines) [line.start, line.end] = [line.words[0]?.start ?? 0, line.words[line.words.length - 1]?.end ?? 0];
  return { lines, seconds: m.Seconds };
};

/** Everything on the card, as far as this browser may know it. */
export class CardStore {
  readonly clock: Clock;
  readonly signatures = new Map<string, Signature>();
  readonly pens = new LivePens((id, stroke) => {
    this.signatures.get(id)?.strokes.push(stroke);
    this.tell({ what: 'piece', id, isNew: true });
  });
  cover: Cover | null = null;
  spots: Spot[] = [];
  song: Song | null = null;
  songUrl = '';
  /** The signatures that somebody writes on now. */
  here: string[] = [];
  /** The signature of this person, which only this browser changes. */
  me = '';
  onCue: (startsAt: number) => void = () => {};
  private readonly messaging: ReturnType<typeof appMessaging>;
  private readonly heard: { close(): void }[];
  private readonly listeners = new Set<(change: Change) => void>();
  private readonly photos = new Map<string, string>();
  private readonly early = new Map<string, Stroke[]>();
  private sheetTimer = 0;
  private artUrl = '';

  constructor(client: Client) {
    this.messaging = appMessaging(client);
    this.clock = new Clock(this.messaging);
    const { messaging } = this;
    this.heard = [
      messaging.on(SignedFrontMessage, (m) => {
        const art = m.Art === this.artUrl ? (this.cover?.art ?? null) : null;
        this.artUrl = m.Art;
        this.cover = { title: m.Title, name: m.Name, paper: m.Paper, inside: m.Inside, foil: m.Foil as Cover['foil'], type: m.Lettering, art };
        this.tell({ what: 'cover' });
        if (m.Art && !art) void this.picture(m.Art).then((image) => image && this.artUrl === m.Art && this.cover && this.setArt(image));
      }),
      messaging.on(SignedSheetMessage, (m) => this.takeSheet(m)),
      messaging.on(SignedInkMessage, (m) => this.takeInk(m.Id, m.From, readInk(m.Data), m.IsLive)),
      messaging.on(SignedGoneMessage, ({ Id }) => {
        this.signatures.delete(Id);
        this.photos.delete(Id);
        this.pens.forget(Id);
        this.spots = this.spots.filter((s) => s.id !== Id);
        this.tell({ what: 'spots' });
      }),
      messaging.on(SignedSpotsMessage, (m) => {
        this.spots = m.Ids.map((id, i) => ({ id, page: m.Pages[i], x: m.Places[i * 4], y: m.Places[i * 4 + 1], width: m.Places[i * 4 + 2], turn: m.Places[i * 4 + 3] }));
        this.tell({ what: 'spots' });
      }),
      messaging.on(SignedHereMessage, (m) => {
        this.here = m.Ids;
        this.tell({ what: 'here' });
      }),
      messaging.on(SignedSongMessage, (m) => {
        this.song = m.Url ? readSong(m) : null;
        this.songUrl = m.Url;
        this.tell({ what: 'song' });
      }),
      messaging.on(SignedCueMessage, (m) => this.onCue(m.StartsAt)),
    ];
    messaging.send(SignedHelloMessage, { Number: 1 });
  }

  listen(listener: (change: Change) => void) {
    this.listeners.add(listener);
    return () => void this.listeners.delete(listener);
  }

  private tell(change: Change) {
    for (const listener of this.listeners) listener(change);
  }

  get mine() {
    return this.signatures.get(this.me);
  }

  private async picture(url: string) {
    try {
      return await loadImage(url);
    } catch (e) {
      // The card is shown without it
      console.warn('A picture of the card could not be loaded:', e);
      return null;
    }
  }

  private setArt(art: CanvasImageSource) {
    this.cover = { ...this.cover!, art };
    this.tell({ what: 'cover' });
  }

  private takeSheet(m: SignedSheet) {
    const known = this.signatures.get(m.Id);
    const stickers: Sticker[] = [];
    for (let i = 0; i + 4 < m.Stickers.length; i += 5) stickers.push({ kind: m.Stickers[i], x: m.Stickers[i + 1], y: m.Stickers[i + 2], size: m.Stickers[i + 3], turn: m.Stickers[i + 4] / 100 });
    const strokes = known?.strokes ?? this.early.get(m.Id) ?? [];
    this.early.delete(m.Id);
    const isMine = m.Id === this.me && known !== undefined;
    const s: Signature = isMine
      ? { ...known, name: m.Name, words: m.Words }
      : { id: m.Id, name: m.Name, words: m.Words, hand: m.Hand, color: m.Color, height: m.Height, stickers, strokes, photo: known?.photo ?? null };
    if (!m.Photo) s.photo = null;
    this.signatures.set(m.Id, s);
    this.tell({ what: 'piece', id: m.Id, isNew: true });
    if (isMine) this.fit();
    // The address of the same photo is another one each time it is sent
    const file = m.Photo.split('?')[0];
    if (file && (file !== this.photos.get(m.Id) || !s.photo)) {
      void this.picture(m.Photo).then((photo) => {
        const now = this.signatures.get(m.Id);
        if (!photo || !now || this.photos.get(m.Id) !== file) return;
        now.photo = photo;
        this.tell({ what: 'piece', id: m.Id, isNew: true });
        if (m.Id === this.me) this.fit();
      });
    }
    this.photos.set(m.Id, file);
  }

  private takeInk(id: string, from: number, strokes: Stroke[], isLive: boolean) {
    const s = this.signatures.get(id);
    if (!s) {
      this.early.set(id, strokes);
      return;
    }
    this.pens.finish(id);
    if (id === this.me && isLive) return;
    s.strokes.length = Math.min(from, s.strokes.length);
    if (isLive && document.visibilityState === 'visible') this.pens.add(id, strokes);
    else s.strokes.push(...strokes);
    this.tell({ what: 'piece', id, isNew: strokes.length > 0 });
    if (id === this.me) this.fit();
  }

  /** Adds a line of this person's pen. It is on their own page at once, and the server passes it on when it is checked. */
  addStroke(stroke: Stroke) {
    const { mine } = this;
    if (!mine) return;
    this.messaging.send(SignedInkMessage, { Id: mine.id, From: mine.strokes.length, Data: writeInk([stroke]), IsLive: true });
    // The server counts lines the way they travel, and a very long one travels as several
    mine.strokes.push(...readInk(writeInk([stroke])));
    this.tell({ what: 'piece', id: mine.id, isNew: true });
    this.fit();
  }

  takeBackStroke() {
    const { mine } = this;
    if (!mine || mine.strokes.length === 0) return;
    mine.strokes.pop();
    this.messaging.send(SignedInkMessage, { Id: mine.id, From: mine.strokes.length, Data: new Uint8Array(), IsLive: true });
    this.tell({ what: 'piece', id: mine.id, isNew: false });
    this.fit();
  }

  /** Changes this person's own stickers, hand or color. */
  change(change: Partial<Pick<Signature, 'stickers' | 'hand' | 'color'>>) {
    const { mine } = this;
    if (!mine) return;
    Object.assign(mine, change);
    this.tell({ what: 'piece', id: mine.id, isNew: true });
    mine.height = this.neededHeight(mine);
    this.sendSheet();
  }

  async setPhoto(photo: Uint8Array | null) {
    const { mine } = this;
    if (!mine) return;
    mine.photo = photo ? await imageOf(photo) : null;
    // The next sheet says which photo the card has. When this one is refused, that is the one before
    this.photos.delete(mine.id);
    this.messaging.send(SignedPhotoMessage, { Data: photo ?? new Uint8Array() });
    this.tell({ what: 'piece', id: mine.id, isNew: true });
    this.fit();
  }

  /** In steps, so that the neighbours don't move with every line of the pen. */
  private neededHeight(s: Signature) {
    return Math.min(700, Math.ceil(heightOf(s) / 25) * 25);
  }

  /** Asks for more or less room when it is needed. */
  private fit() {
    const { mine } = this;
    if (!mine) return;
    const height = this.neededHeight(mine);
    if (height === mine.height) return;
    mine.height = height;
    this.sendSheet();
  }

  private sendSheet() {
    window.clearTimeout(this.sheetTimer);
    this.sheetTimer = window.setTimeout(() => {
      const { mine } = this;
      if (!mine) return;
      const Stickers = mine.stickers.flatMap((t) => [t.kind, Math.round(t.x), Math.round(t.y), Math.round(t.size), Math.round(t.turn * 100)]);
      this.messaging.send(SignedSheetMessage, { Id: mine.id, Name: mine.name, Words: '', Hand: mine.hand, Color: mine.color, Height: mine.height, Stickers, Photo: '' });
    }, 160);
  }

  /** The sound of the song. Its address ends after a while, and then the server is asked for another one. */
  async songFile() {
    const first = await fetch(this.songUrl).catch(() => null);
    if (first?.ok) return first.blob();
    await new Promise<void>((resolve, reject) => {
      const late = window.setTimeout(() => {
        stop();
        reject(new Error('No other address came for the song'));
      }, 10_000);
      const stop = this.listen((change) => {
        if (change.what !== 'song') return;
        window.clearTimeout(late);
        stop();
        resolve();
      });
      this.messaging.send(SignedHelloMessage, { Number: 2 });
    });
    const again = await fetch(this.songUrl);
    if (!again.ok) throw new Error(`The song could not be loaded: ${again.status}`);
    return again.blob();
  }

  close() {
    window.clearTimeout(this.sheetTimer);
    this.heard.forEach((h) => h.close());
    this.clock.close();
  }
}
