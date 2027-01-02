import { appMessaging } from '@ikonai/sdk';
import { DiveCueMessage } from '../../generated/protocol/dive-cue';
import { DiveStateMessage } from '../../generated/protocol/dive-state';
import { StationInputMessage } from '../../generated/protocol/station-input';
import type { Stage } from './scene/stage';
import { Sounds } from './sounds';
import { type ControlName, CONTROLS, cueName, type Moment, readMoment, turn } from './state';

/** The boat is drawn as it was this many milliseconds ago, so that a late message does not show. */
const BEHIND = 70;

/** After a hand moves a lever, its page shows that value for this many milliseconds, and then the server's again. */
const OWN = 450;

/** A lever that is dragged tells the server this often, in milliseconds. */
const EVERY = 45;

export interface Line {
  id: number;
  station: number;
  words: string;
  until: number;
}

export interface Hud {
  moment: Moment | null;
  line: Line | null;
  /** Something that has just happened, for the panels to flash for a moment: the name of a cue. */
  flash: string;
  /** Where each lever stands: where this hand has just put it, or else where the server says it is. */
  levers: Record<ControlName, number>;
}

const FLASH = 1400;

/** Runs a page's view of the dive: hears the server, draws, and sends what the hands do. */
export class Game {
  onHud: (hud: Hud) => void = () => undefined;
  readonly sounds = new Sounds();
  /** The station whose panel is open, or -1. Its sounds are played. */
  station = -1;
  private readonly messaging: ReturnType<typeof appMessaging>;
  private readonly heard: { close(): void }[];
  private moments: { at: number; moment: Moment }[] = [];
  private dive = -1;
  private line: Line | null = null;
  private flash: { name: string; at: number } | null = null;
  private readonly own = new Map<ControlName, { value: number; at: number }>();
  private readonly sent = new Map<ControlName, { at: number; waiting: number | null }>();
  private nextId = 1;
  private toldHud = 0;
  private wasOver = false;
  /** Milliseconds from a hand's move to the server's answer with it, for whoever measures. */
  delay = 0;
  private asked: { control: ControlName; value: number; at: number } | null = null;
  readonly seen: Partial<Record<ControlName, string>> = {};
  readonly told: Partial<Record<ControlName, string>> = {};

  constructor(client: Parameters<typeof appMessaging>[0], private readonly stage: Stage | null) {
    this.messaging = appMessaging(client);
    this.heard = [
      this.messaging.on(DiveStateMessage, (m) => {
        if (m.Dive !== this.dive) {
          this.dive = m.Dive;
          this.moments = [];
          this.line = null;
          this.own.clear();
          this.wasOver = false;
          this.stage?.begin();
        }
        const moment = readMoment(m.Time, m.Ending, m.Values);
        const last = this.moments.at(-1);
        // Messages can arrive in the wrong order
        if (!moment || (last && moment.time < last.moment.time)) return;
        this.watch(last?.moment, moment);
        this.moments.push({ at: performance.now(), moment });
        if (this.moments.length > 10) this.moments.shift();
      }),
      this.messaging.on(DiveCueMessage, (m) => this.cue(cueName(m.Kind), m)),
    ];
  }

  get now(): Moment | null {
    return this.moments.at(-1)?.moment ?? null;
  }

  /** Where a lever stands: where this hand has just put it, or else where the server says it is. */
  lever(control: ControlName): number {
    const own = this.own.get(control);
    if (own && performance.now() - own.at < OWN) return own.value;
    return this.now?.levers[control] ?? 0;
  }

  /** A hand moves a control. It shows at once here, and the server is told, at most every 45 milliseconds for each control. */
  move(control: ControlName, value: number) {
    if (this.dive < 0) return;
    const at = performance.now();
    this.sounds.wake();
    this.own.set(control, { value, at });
    const sent = this.sent.get(control) ?? { at: 0, waiting: null };
    this.sent.set(control, sent);
    if (sent.waiting !== null) clearTimeout(sent.waiting);
    const send = () => {
      sent.at = performance.now();
      sent.waiting = null;
      this.asked = { control, value, at: sent.at };
      this.told[control] = `${value.toFixed(3)}@${Date.now()}`;
      void this.messaging.send(StationInputMessage, { Dive: this.dive, Control: CONTROLS.indexOf(control), Value: value });
    };
    if (at - sent.at >= EVERY) send();
    else sent.waiting = window.setTimeout(send, EVERY - (at - sent.at));
  }

  frame(dt: number) {
    const at = performance.now();
    const newest = this.moments.at(-1);
    if (newest) {
      const { moment } = newest;
      this.stage?.frame(dt, this.drawn(at - BEHIND));
      const isOver = moment.ending !== 'none';
      this.sounds.engine(moment.speed, isOver);
      const heard = this.station === 2 && !isOver ? moment.contacts[moment.listened] : undefined;
      this.sounds.listen(heard ? heard.kind : -1, heard ? Math.min(1, heard.signal / 25) : 0);
      if (isOver && !this.wasOver) {
        this.wasOver = true;
        if (moment.ending === 'surfaced') this.sounds.sunlight();
        else if (moment.ending === 'outOfTime') this.sounds.bad();
        else this.sounds.crush();
      }
    }
    if (at - this.toldHud > 50) {
      this.toldHud = at;
      if (this.line && this.line.until < at) this.line = null;
      const levers = {} as Record<ControlName, number>;
      for (const control of CONTROLS) levers[control] = this.lever(control);
      this.onHud({ moment: newest?.moment ?? null, line: this.line, flash: this.flash && at - this.flash.at < FLASH ? this.flash.name : '', levers });
    }
  }

  close() {
    this.heard.forEach((h) => h.close());
    this.sent.forEach((s) => s.waiting !== null && clearTimeout(s.waiting));
    this.sounds.close();
    this.stage?.close();
  }

  /** Notes when a lever's new place arrives, for whoever measures the delay between two pages. */
  private watch(before: Moment | undefined, moment: Moment) {
    for (const control of CONTROLS) {
      const value = moment.levers[control];
      if (before && before.levers[control] !== value) this.seen[control] = `${value.toFixed(3)}@${Date.now()}`;
    }
    const asked = this.asked;
    if (asked && Math.abs(moment.levers[asked.control] - asked.value) < 0.002) {
      this.delay = performance.now() - asked.at;
      this.asked = null;
    }
  }

  /** The boat between two messages, so that it moves smoothly at any frame rate. */
  private drawn(at: number): Moment {
    const { moments } = this;
    let i = moments.length - 1;
    while (i > 0 && moments[i - 1].at > at) i--;
    if (i === 0) return moments[0].moment;
    const [a, b] = [moments[i - 1], moments[i]];
    const t = Math.min(1, Math.max(0, (at - a.at) / Math.max(1, b.at - a.at)));
    const [p, q] = [a.moment, b.moment];
    const mix = (from: number, to: number) => from + (to - from) * t;
    return { ...q, x: mix(p.x, q.x), y: mix(p.y, q.y), depth: mix(p.depth, q.depth), pitch: mix(p.pitch, q.pitch), roll: mix(p.roll, q.roll), heading: p.heading + turn(p.heading, q.heading) * t, repairsAt: mix(p.repairsAt, q.repairsAt) };
  }

  private cue(name: ReturnType<typeof cueName>, m: { Dive: number; Where: number; Value: number; Words: string; Seconds: number }) {
    if (!name || (this.dive >= 0 && m.Dive !== this.dive)) return;
    const { sounds, stage } = this;
    stage?.cue(name, m.Where, m.Value);
    if (name !== 'captain') this.flash = { name, at: performance.now() };
    switch (name) {
      case 'captain':
        this.line = { id: this.nextId++, station: m.Where, words: m.Words, until: performance.now() + Math.max(1800, m.Seconds * 1000 + 900) };
        break;
      case 'leakSprung':
        sounds.spray();
        sounds.alarm();
        break;
      case 'fireStarted':
      case 'scram':
      case 'flooded':
      case 'heard':
        sounds.alarm();
        break;
      case 'leakPatched':
      case 'fireOut':
      case 'namedRight':
      case 'shaken':
      case 'legDone':
        sounds.good();
        break;
      case 'namedWrong':
        sounds.bad();
        break;
      case 'pinged':
        sounds.ping();
        break;
      case 'charge':
      case 'rockHit':
      case 'bottomHit':
        sounds.boom(m.Value);
        break;
      case 'hullGroan':
        sounds.groan(m.Value);
        break;
      case 'stormBegan':
        sounds.whoosh();
        break;
    }
  }
}
