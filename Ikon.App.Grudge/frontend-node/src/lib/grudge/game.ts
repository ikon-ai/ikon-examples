import { appMessaging } from '@ikonai/sdk';
import { FightInputMessage } from '../../generated/protocol/fight-input';
import { FightStateMessage } from '../../generated/protocol/fight-state';
import { Fight, type Scene } from './fight';
import { Controls } from './hands';
import * as K from './kit';
import type { Look, Person } from './look';
import { BOUNCE, DODGE, LEAP, type Hands } from './rules/move';
import type { Shot, Stage } from './scene/stage';
import { BEATEN, GLOATS, PREENS, readSnapshot, type Happening, type Snapshot } from './snapshot';
import { Sounds } from './sounds';

/** Three bytes for each step of the last ones. */
const REPEATS = 14;
/** Steps of the fight that the replay shows, how fast, and when it begins after the end. */
const REPLAY_STEPS = 190;
const REPLAY_SPEED = 0.55;
const REPLAY_AFTER = 70;

/** A word that jumps up where something has happened to this page's fighter. */
export interface Shout {
  id: number;
  text: string;
  kind: 'good' | 'bad';
}

export interface Hud {
  mode: number;
  health: number;
  falls: number;
  mostFalls: number;
  charge: number;
  damage: number;
  isIn: boolean;
  isReplay: boolean;
  /** Everything that was tried once needs no hint any more. */
  tried: string[];
  shout: Shout | null;
}

export const EMPTY: Hud = { mode: PREENS, health: 1, falls: 0, mostFalls: 5, charge: 0, damage: 0, isIn: false, isReplay: false, tried: [], shout: null };

/** Stands in for the server on a page that only shows a card. */
const CARD: Snapshot = { step: 0, boss: { mode: BEATEN, modeAt: -200, x: 0, z: 0, facing: 0.55, health: 0 }, pillars: 7, falls: 0, mostFalls: 5, fighters: [], attacks: [], thrown: [], happenings: [] };

/** Runs the arena on a page: hears the server, tells it what this fighter does, and shows it all. */
export class Game {
  onHud: (hud: Hud) => void = () => undefined;
  readonly controls: Controls;
  readonly sounds = new Sounds();
  private readonly messaging: ReturnType<typeof appMessaging>;
  private readonly heard: { close(): void };
  private readonly fight = new Fight();
  private people: Person[] = [];
  private me = 0;
  private isCard = false;
  private isTalking = false;
  private sentStep = 0;
  private toldHud = 0;
  private overAt = -1;
  private replayAt = -1;
  private told = new Set<number>();
  private warned = new Set<string>();
  private wasOwn = { mode: 0, charge: 0, throwAt: 0 };
  private shout: Shout | null = null;
  private shoutUntil = 0;

  constructor(client: Parameters<typeof appMessaging>[0], private readonly stage: Stage) {
    this.controls = new Controls(stage.canvas);
    this.messaging = appMessaging(client);
    this.heard = this.messaging.on(FightStateMessage, ({ Step, World }) => this.fight.hear(readSnapshot(Step, World), this.seat, performance.now() / 1000));
  }

  private get seat() {
    return this.people.find((p) => p.client === this.me)?.seat ?? -1;
  }

  dress(look: Look) {
    this.stage.dress(look);
  }

  set(people: Person[], me: number, isCard: boolean, isTalking: boolean, isMenuOpen: boolean, isMuted: boolean) {
    this.people = people;
    this.me = me;
    if (this.isCard !== isCard) this.stage.cut();
    this.isCard = isCard;
    this.isTalking = isTalking;
    this.controls.isOff = isMenuOpen || isCard;
    this.sounds.mute(isMuted);
    this.stage.call(people);
  }

  frame(now: number, dt: number) {
    if (this.isCard) {
      this.stage.draw({ step: now * 60, now: CARD, bossX: 0, bossZ: 0, facing: 0.55, fighters: [] }, -1, dt, 'card', false);
      return;
    }
    const { fight, seat } = this;
    const hands = this.controls.read(this.stage.yaw);
    fight.advance(now, dt, seat, hands);
    this.send(hands, seat);
    const live = fight.scene(seat);
    if (!live) return;

    const { mode, modeAt } = live.now.boss;
    const shot = this.replay(live, dt);
    const scene = shot === 'replay' ? fight.at(this.replayAt) : live;
    for (const h of scene.now.happenings) {
      // In the replay it all happens again, but the words don't
      if (h.step > scene.step + 2 && shot === 'replay') continue;
      const key = shot === 'replay' ? -h.id : h.id;
      if (this.told.has(key)) continue;
      this.told.add(key);
      if (this.told.size > 400) this.told.delete(this.told.values().next().value!);
      this.stage.tell(h, scene, seat);
      this.hearHappening(h, seat, shot === 'replay', now);
    }
    this.stage.draw(scene, seat, dt, shot, this.isTalking);
    this.listen(scene, seat, shot);
    const mine = live.now.fighters.find((f) => f.seat === seat);
    if (now - this.toldHud < 1 / 20) return;
    this.toldHud = now;
    this.onHud({
      mode,
      health: live.now.boss.health,
      falls: live.now.falls,
      mostFalls: live.now.mostFalls,
      charge: mine?.charge ?? 0,
      damage: mine?.damage ?? 0,
      isIn: !!mine,
      isReplay: shot === 'replay' || ((mode === BEATEN || mode === GLOATS) && live.step - modeAt < REPLAY_AFTER),
      tried: [...this.controls.tried],
      shout: now < this.shoutUntil ? this.shout : null,
    });
  }

  close() {
    this.heard.close();
    this.controls.close();
    this.sounds.end();
    this.stage.close();
  }

  private send(hands: Hands, seat: number) {
    const { fight } = this;
    if (seat < 0 || fight.step - this.sentStep < 2) {
      if (fight.step < this.sentStep) this.sentStep = 0;
      return;
    }
    this.sentStep = fight.step;
    const bytes: number[] = [];
    for (let at = fight.step - REPEATS + 1; at <= fight.step; at++) {
      const did = fight.done.get(at) ?? (bytes.length > 0 ? hands : null);
      if (did) bytes.push(Math.round(did.x * 100) & 255, Math.round(did.z * 100) & 255, did.buttons);
    }
    if (bytes.length > 0) this.messaging.send(FightInputMessage, { Step: fight.step, Inputs: Uint8Array.from(bytes) });
  }

  /** After the end everybody sees the last seconds once more, slowly. */
  private replay(live: Scene, dt: number): Shot {
    const { mode, modeAt } = live.now.boss;
    if (mode !== BEATEN && mode !== GLOATS) {
      this.overAt = this.replayAt = -1;
      return 'fight';
    }
    if (this.overAt !== modeAt) {
      this.overAt = modeAt;
      this.replayAt = -1;
    }
    const since = live.step - modeAt;
    if (since < REPLAY_AFTER || this.replayAt >= modeAt + 40) return since < REPLAY_AFTER ? 'fight' : 'card';
    if (this.replayAt < 0) {
      // Somebody who came in the middle of it has nothing to look back at
      if (since > 400 || this.fight.oldest > modeAt - 60) {
        this.replayAt = modeAt + 40;
        return 'card';
      }
      this.replayAt = Math.max(this.fight.oldest, modeAt - REPLAY_STEPS);
      this.told.forEach((id) => id < 0 && this.told.delete(id));
      this.stage.cut();
    }
    this.replayAt += dt * 60 * REPLAY_SPEED;
    if (this.replayAt >= modeAt + 40) this.stage.cut();
    return 'replay';
  }

  private say(text: string, kind: Shout['kind'], id: number, now: number) {
    this.shout = { id, text, kind };
    this.shoutUntil = now + 0.9;
  }

  private hearHappening(h: Happening, seat: number, isReplay: boolean, now: number) {
    const isMine = h.seat === seat;
    const { sounds } = this;
    if (h.kind === 'splat') sounds.splat(isMine ? 1 : 0.35, h.power > 24);
    else if (h.kind === 'yank') sounds.yank();
    else if (h.kind === 'returned' && isMine) sounds.sentBack();
    else if (h.kind === 'flung' && isMine) sounds.flung();
    else if (h.kind === 'close' && isMine) sounds.close();
    else if (h.kind === 'helped' && (isMine || h.other === seat)) sounds.help();
    else if (h.kind === 'began' && !isReplay) sounds.began();
    else if (h.kind === 'won' && !isReplay) sounds.won();
    else if (h.kind === 'lost' && !isReplay) sounds.lost();
    if (isReplay) return;
    if (h.kind === 'close' && isMine) this.say('So close!', 'good', h.id, now);
    else if (h.kind === 'returned' && isMine) this.say('Return to sender', 'bad', h.id, now);
    else if (h.kind === 'helped' && h.other === seat) this.say(`Thanks, ${this.people.find((p) => p.seat === h.seat)?.name ?? 'friend'}!`, 'good', h.id, now);
    else if (h.kind === 'splat' && isMine && h.power > 24) this.say('Double splat!', 'good', h.id, now);
  }

  private listen(scene: Scene, seat: number, shot: Shot) {
    const { sounds } = this;
    const mine = scene.fighters.find((f) => f.seat === seat);
    const { boss, attacks } = scene.now;
    let spray = 0;
    for (const a of attacks) {
      const near = mine ? Math.max(0, 1 - Math.hypot(mine.x - a.x, mine.z - a.z) / 20) : 0.4;
      const t = scene.step - K.strikesAt(a);
      const once = (key: string, make: () => void) => {
        if (this.warned.has(key)) return;
        this.warned.add(key);
        if (this.warned.size > 80) this.warned.delete(this.warned.values().next().value!);
        make();
      };
      if (shot === 'fight' && t < 0) once(`${a.id} warn`, () => sounds.warn(a.kind, Math.max(0.1, -t / 60), near));
      if (t >= 0 && t < 20) once(`${a.id} strike`, () => sounds.strike(a.kind, near));
      if (a.kind === K.SLAP && a.side !== 0 && t >= K.secondSlap(a) && t < K.secondSlap(a) + 15) once(`${a.id} second`, () => sounds.strike(a.kind, near));
      if (a.kind === K.SPRAY && t >= 0) spray = 0.4 + near * 0.6;
    }
    const isOn = boss.mode !== PREENS && boss.mode !== BEATEN && boss.mode !== GLOATS;
    sounds.play(isOn, 1 - boss.health, this.isTalking, spray);
    if (!mine || shot !== 'fight') return;
    if (mine.mode === DODGE && this.wasOwn.mode !== DODGE) sounds.dodge();
    if (mine.mode === BOUNCE && this.wasOwn.mode !== BOUNCE && this.wasOwn.mode !== LEAP) sounds.bounce();
    if (mine.charge >= 1 && this.wasOwn.charge < 1) sounds.ready();
    if (mine.isThrowing && scene.step > this.wasOwn.throwAt) {
      sounds.toss();
      this.wasOwn.throwAt = scene.step + 25;
    }
    this.wasOwn.mode = mine.mode;
    this.wasOwn.charge = mine.charge;
  }
}
