import type { Song, SungLine } from './card';
import { CardScene, type Look } from './scene/card-scene';
import type { Player } from './sound/player';

/** A page begins to turn this long before the line on it is sung, so that it lies still by then. */
const TURN_BEFORE = 1.5;
const LOOK_BEFORE = 0.45;

/** Leads the pages, the light and the camera through the song. */
export class Show {
  private song: Song | null = null;
  private strength = 0;
  private all = 0;
  private dim = 0;
  private lit: { id: string; strength: number }[] = [];
  onLine: (line: SungLine | null, word: number) => void = () => {};

  constructor(private readonly scene: CardScene, private readonly player: Player) {}

  get hasSong() {
    return this.song !== null;
  }

  setSong(song: Song | null) {
    this.song = song;
  }

  private lineAt(t: number) {
    const lines = this.song?.lines ?? [];
    return lines.find((l, i) => t >= l.start - 0.06 && t < Math.max(l.end + 0.35, Math.min(l.end + 1.1, (lines[i + 1]?.start ?? 1e9) - 0.06)));
  }

  /** A narrow screen stays at the page it is at, where the writing is large enough. */
  private chorusLook(): Look {
    const { scene } = this;
    if (!scene.isNarrow) return { at: 'card' };
    const place = scene.look.at === 'signature' ? scene.book.placeOf(scene.look.id) : null;
    return place ? { at: 'page', isLeft: place.page % 2 === 0 } : scene.look;
  }

  update(dt: number) {
    const { scene, player, song } = this;
    player.update();
    const t = player.position;
    const isOn = player.isPlaying && song !== null;
    const line = isOn ? this.lineAt(t) : undefined;

    if (isOn) {
      // The next line that came from somebody decides which pages are open
      const next = song.lines.find((l) => l.from.length > 0 && l.end > t);
      const place = next ? scene.book.placeOf(next.from[0]) : null;
      if (place && next!.start - t < TURN_BEFORE) scene.book.target = Math.floor(place.page / 2);
      else if (scene.book.target < 0 && t > 0) scene.book.target = 0;
      const ahead = song.lines.find((l) => l.end > t);
      if (!ahead) scene.look = { at: 'card' };
      else if (ahead.start - t < LOOK_BEFORE) scene.look = ahead.from.length > 0 ? { at: 'signature', id: ahead.from[0] } : this.chorusLook();
    }

    const soft = 1 - Math.exp(-dt * 7);
    const from = line?.from ?? [];
    this.strength += ((from.length > 0 ? 1 : 0) - this.strength) * soft;
    this.dim += ((line ? 1 : 0) - this.dim) * (1 - Math.exp(-dt * 3));
    this.all += ((line && from.length === 0 ? 1 : 0) - this.all) * soft;
    for (const id of from) if (!this.lit.some((l) => l.id === id)) this.lit.unshift({ id, strength: 0 });
    for (const l of this.lit) l.strength += ((from.includes(l.id) ? 1 : 0) - l.strength) * soft;
    this.lit = this.lit.filter((l) => l.strength > 0.01).slice(0, CardScene.slots);
    const wave = line ? (t - line.start) / Math.max(0.3, line.end - line.start) : 1;
    for (let slot = 0; slot < CardScene.slots; slot++) {
      const l = this.lit[slot];
      scene.light(slot, l?.id ?? null, l?.strength ?? 0, l && from.includes(l.id) ? wave : 1.2);
    }
    scene.mood(this.all, this.dim);
    this.onLine(line ?? null, line ? line.words.filter((w) => w.start <= t + 0.03).length : 0);
  }
}
