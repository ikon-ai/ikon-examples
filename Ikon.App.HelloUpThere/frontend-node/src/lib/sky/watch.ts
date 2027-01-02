import * as THREE from 'three';
import { appMessaging } from '@ikonai/sdk';
import { SkyBeatMessage } from '../../generated/protocol/sky-beat';
import { SkyCueMessage, type SkyCue } from '../../generated/protocol/sky-cue';
import { SkyReachMessage } from '../../generated/protocol/sky-reach';
import { SkyThingsMessage } from '../../generated/protocol/sky-things';
import { godColor } from './colors';
import { air } from './scene/clay';
import { CLOUD_HEIGHT } from './scene/drift';
import { type Stage, VILLAGE } from './scene/stage';
import type { Sounds } from './sounds';

/** What a hand does. The order is that of Reach in LiveWorld.cs. */
const REACH = ['open', 'awake', 'look', 'hover', 'rain', 'seed', 'star', 'fish', 'grab', 'move', 'letGo'] as const;

/** What lies in the tray, in the order of the keys 1 to 4. */
export const TOOLS = ['rain', 'seed', 'star', 'fish'] as const;
export type Tool = (typeof TOOLS)[number];

/** The order is that of CueKind in Rules/World.cs. */
const CUE = ['say', 'chat', 'splash', 'sprout', 'rise', 'spark', 'bonk', 'harvest', 'feast', 'answered'] as const;

/** Words over somebody's head. color: the light of the god who said it, or -1 when the person did. */
export interface Bubble {
  no: number;
  who: number;
  words: string;
  color: number;
  asks: boolean;
}

/** How near the camera comes to somebody who speaks. */
const CLOSE = 0.5;
/** Whoever has just been looked at stays in the picture for this long before the camera goes anywhere by itself, in seconds. */
const LEAVE_ALONE = 7;
const NOWHERE = new THREE.Vector3();

type Messaging = ReturnType<typeof appMessaging>;

/** Joins what the server tells, what the picture shows and what the hand does. */
export class Watch {
  onBubble: (bubble: Bubble | null) => void = () => undefined;
  onReady: () => void = () => undefined;
  /** Who holds the talk. */
  listener = 0;
  chosen = 0;
  /** Whoever speaks or is spoken to. */
  bubble: Bubble | null = null;
  private bubbleUntil = 0;
  private speaksUntil = 0;
  private readonly messaging: Messaging;
  private readonly heard: ReturnType<Messaging['on']>[] = [];
  private held: { id: number; isCloud: boolean; at: THREE.Vector3 } | null = null;
  private feastUntil = 0;
  private worldTime = 0;
  private movedAt = -99;
  private sentAt = 0;
  private lookedAt = 0;
  private focus = 0;
  /** Whoever the camera stays with while they walk. */
  private following = 0;
  private no = 0;
  private isReady = false;
  /** before: how long a frame took before the last pixels were taken away. */
  private readonly slow = { frames: 0, seconds: 0, before: 0, isSettled: false };

  constructor(client: Parameters<typeof appMessaging>[0], readonly stage: Stage, private readonly sounds: Sounds, me: () => number, private readonly isCalm: boolean) {
    this.messaging = appMessaging(client);
    this.heard.push(
      this.messaging.on(SkyBeatMessage, (beat) => {
        stage.setBeat(beat, me());
        [this.feastUntil, this.worldTime] = [beat.FeastUntil, beat.Time];
      }),
      this.messaging.on(SkyThingsMessage, (things) => {
        stage.setThings(things);
        if (this.isReady) return;
        this.isReady = true;
        stage.lens.begin(VILLAGE, isCalm);
        this.onReady();
      }),
      this.messaging.on(SkyCueMessage, (cue) => this.hear(cue)),
    );
    this.send('open');
  }

  close() {
    this.heard.forEach((h) => h.close());
  }

  awake() {
    this.send('awake');
  }

  /** The person moved the camera, so it stays where they put it for a while. */
  touch() {
    this.movedAt = air.uTime.value;
    this.following = 0;
  }

  frame(dt: number, width: number, height: number) {
    const now = air.uTime.value;
    if (this.held) this.stage.carry(this.held.id, this.held.at);
    const followed = this.stage.people.all.get(this.following);
    if (followed) this.stage.lens.flyTo(followed.dir, null, this.isCalm ? 40 : 2.2);
    this.stage.draw(dt);

    if (this.bubble && now > this.bubbleUntil) this.show(null);
    for (const f of this.stage.people.all.values()) {
      f.isSpoken = this.bubble?.who === f.data.id;
      f.isSpeaking = f.isSpoken && this.bubble!.color < 0 && now < this.speaksUntil;
    }

    if (now - this.lookedAt > 0.8) {
      this.lookedAt = now;
      const nearest = this.bubble?.who || this.following || this.nearestPerson(width / 2, height * 0.45, width, height, Infinity);
      if (nearest !== this.focus) this.send('look', undefined, (this.focus = nearest));
    }

    const lens = this.stage.lens;
    const rain = Math.max(0, ...[...this.stage.clouds.all.values()].filter((c) => c.rains).map((c) => 1 - c.dir.angleTo(lens.focus) / 0.9));
    this.sounds.live(this.stage.night, rain, lens.closeness, this.worldTime < this.feastUntil);
    this.watchSpeed(dt, width, height);
  }

  /** What a finger on the screen would take hold of: a person, a sheep, a rock or a cloud. */
  under(x: number, y: number, width: number, height: number): { id: number; isPerson: boolean; isCloud: boolean } | null {
    const reach = 20 + 34 * this.stage.lens.closeness;
    const person = this.nearestPerson(x, y, width, height, reach);
    if (person) return { id: person, isPerson: true, isCloud: false };
    let best: { id: number; isPerson: boolean; isCloud: boolean } | null = null;
    let near = reach * 0.9;
    const look = (id: number, at: THREE.Vector3, isCloud: boolean, wide: number) => {
      const p = this.stage.project(at, width, height);
      const off = Math.hypot(p.x - x, (p.y - y) * (isCloud ? 1.6 : 1)) / wide;
      if (p.isSeen && off < near) [best, near] = [{ id, isPerson: false, isCloud }, off];
    };
    if (this.stage.lens.closeness > 0.3) {
      for (const [id, s] of this.stage.flock.all) look(id, s.group.position.clone().addScaledVector(s.dir, 0.2), false, 1);
      for (const [id, t] of this.stage.things.all) if (t.kind === 'rock' || t.kind === 'stones' || t.kind === 'fish') look(id, t.group.position.clone().addScaledVector(t.home, 0.2), false, 1);
    }
    for (const [id, c] of this.stage.clouds.all) look(id, c.group.position, true, 1.5);
    return best;
  }

  grab(id: number, isCloud: boolean, x: number, y: number) {
    const at = this.stage.reach(x, y, isCloud ? CLOUD_HEIGHT : 0);
    if (!at) return;
    this.held = { id, isCloud, at };
    this.send('grab', at, id);
    this.sounds.lift();
  }

  /** Follows the hand. x and y: -1 to 1. */
  move(x: number, y: number) {
    const at = this.stage.reach(x, y, this.held?.isCloud ? CLOUD_HEIGHT : 0);
    if (this.held && at) this.held.at.copy(at);
    const now = performance.now();
    if (now - this.sentAt < 100) return;
    this.sentAt = now;
    if (this.held) this.send('move', this.held.at);
    else this.send('hover', at ?? NOWHERE);
  }

  leave() {
    this.send('hover', NOWHERE);
  }

  letGo() {
    if (!this.held) return;
    this.send('move', this.held.at);
    this.send('letGo');
    this.held = null;
    this.sounds.drop();
  }

  get isHolding() {
    return this.held !== null;
  }

  /** Puts something from the tray into the world. Returns false when there is nothing under the hand. */
  use(tool: Tool, x: number, y: number): boolean {
    const at = tool === 'star' ? this.stage.skyAt(x, this.stage.reach(x, y, 0) ? 0.8 : y) : this.stage.reach(x, y, tool === 'rain' ? CLOUD_HEIGHT : 0);
    if (!at) return false;
    this.send(tool, at);
    if (tool === 'rain') this.sounds.thunder();
    else if (tool === 'fish') this.sounds.drop();
    return true;
  }

  goTo(who: number) {
    const figure = this.stage.people.all.get(who);
    if (figure) this.stage.lens.flyTo(figure.dir, Math.max(CLOSE, this.stage.lens.closeness), this.isCalm ? 40 : 2.2);
    this.following = who;
  }

  private hear(cue: SkyCue) {
    const now = air.uTime.value;
    const { effects, beams, ground } = this.stage;
    const dir = new THREE.Vector3(cue.X, cue.Y, cue.Z);
    const at = dir.lengthSq() > 0.5 ? ground.at(dir.normalize(), undefined, 0.05) : null;
    const tint = cue.Color >= 0 ? godColor(cue.Color) : '#ffd9a0';
    const boom = (color: string, count: number, options: Parameters<typeof effects.burst>[4]) => at && effects.burst(dir, at, color, count, options);
    switch (CUE[cue.Kind]) {
      case 'say':
        this.show({ no: ++this.no, who: cue.Who, words: cue.Words, color: -1, asks: cue.Asks }, cue.Asks ? cue.Seconds + 16 : cue.Seconds + 1.6);
        this.speaksUntil = now + cue.Seconds;
        // Whoever speaks is worth seeing, unless the person is looking at something else just now
        if (!this.held && (now - this.movedAt > LEAVE_ALONE || cue.Who === this.chosen)) this.goTo(cue.Who);
        break;
      case 'answered':
        beams.shine(cue.Who, tint, 4.5);
        this.show({ no: ++this.no, who: cue.Who, words: cue.Words, color: cue.Color, asks: false }, 9);
        this.sounds.answer();
        break;
      case 'splash': {
        const isSea = ground.height(dir.x, dir.y, dir.z) < 0.02;
        boom(isSea ? '#e6fbff' : '#d8c48a', isSea ? 46 : 16, isSea ? { fast: 1.1, size: 0.07, life: 0.9, up: 1.9 } : { fast: 0.8, size: 0.05, life: 0.6 });
        if (isSea) this.sounds.splash();
        else this.sounds.thunk();
        break;
      }
      case 'sprout':
        boom('#b8e56a', 34, { fast: 0.9, size: 0.05, life: 1.1, up: 1.2 });
        boom(tint, 14, { fast: 0.5, size: 0.06, life: 1.4, weight: -0.2, light: 1, up: 0.5 });
        this.sounds.sprout();
        break;
      case 'rise':
        boom('#e8d3b0', 24, { fast: 0.9, size: 0.11, life: 0.8, weight: 0.4, up: 0.4 });
        this.sounds.thunk();
        break;
      case 'spark':
        this.sounds.star();
        break;
      case 'bonk':
        boom('#ffe27a', 12, { fast: 1.4, size: 0.07, life: 0.8, light: 1, up: 1.4 });
        boom('#dff6ff', 18, { fast: 1.1, size: 0.05, life: 0.7, up: 1.2 });
        this.sounds.bonk();
        break;
      case 'harvest':
        boom('#ffd668', 26, { fast: 0.7, size: 0.045, life: 1.1, up: 1.3 });
        this.sounds.harvest();
        break;
      case 'feast':
        for (const color of ['#ff7a59', '#ffd34d', '#7ed6c5', '#c08bff']) effects.burst(VILLAGE, ground.at(VILLAGE, undefined, 0.4), color, 26, { fast: 1.5, size: 0.055, life: 2.2, up: 2, weight: 1.3 });
        this.sounds.sprout();
        break;
      default:
        break;
    }
  }

  private show(bubble: Bubble | null, seconds = 0) {
    this.bubble = bubble;
    this.bubbleUntil = air.uTime.value + seconds;
    this.onBubble(bubble);
  }

  private nearestPerson(x: number, y: number, width: number, height: number, reach: number): number {
    let [best, near] = [0, reach];
    const at = new THREE.Vector3();
    for (const f of this.stage.people.all.values()) {
      if (!f.visible) continue;
      const p = this.stage.project(at.copy(f.place).addScaledVector(f.dir, 0.35), width, height);
      const off = Math.hypot(p.x - x, p.y - y);
      if (p.isSeen && off < near) [best, near] = [f.data.id, off];
    }
    return best;
  }

  private send(kind: (typeof REACH)[number], at: THREE.Vector3 = NOWHERE, id = 0) {
    this.messaging.send(SkyReachMessage, { Kind: REACH.indexOf(kind), Id: id, X: at.x, Y: at.y, Z: at.z });
  }

  /** Draws fewer pixels when the machine can't keep up, and gives them back when that didn't help: some screens never show more than 30 pictures a second. */
  private watchSpeed(dt: number, width: number, height: number) {
    const { slow, stage } = this;
    if (slow.isSettled || ++slow.frames < 100) {
      slow.seconds += dt;
      return;
    }
    const pace = slow.seconds / slow.frames;
    if (slow.before > 0 && pace > slow.before * 0.93) {
      stage.sharpen(width, height);
      slow.isSettled = true;
    } else slow.before = pace > 1 / 38 && stage.ease(width, height) ? pace : 0;
    [slow.frames, slow.seconds] = [0, 0];
  }
}
