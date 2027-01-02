import { appMessaging } from '@ikonai/sdk';
import { BoutCueMessage } from '../../generated/protocol/bout-cue';
import { BoutStateMessage } from '../../generated/protocol/bout-state';
import { CoachInputMessage } from '../../generated/protocol/coach-input';
import { DESIGNS } from './scene/creatures';
import type { Stage } from './scene/stage';
import { Sounds } from './sounds';
import { type CornerInfo, cueName, type Moment, MOVES, PHASES, readFighters } from './state';

/** Command in Rules/Moves.cs, for the buttons and the keys. */
export const COMMANDS = ['duck', 'jump', 'dodge', 'brace', 'behind', 'away', 'wait', 'now', 'belly', 'grab', 'tickle', 'pie', 'roll'] as const;
export type CommandName = (typeof COMMANDS)[number];

/** What to shout when an attack comes, as Moves.Answer has it. */
const ANSWERS: Partial<Record<(typeof MOVES)[number], CommandName>> = { belly: 'dodge', grab: 'dodge', pie: 'duck', roll: 'jump' };

/** The right button lights up this many times for each attack. After that a coach knows it. */
const LESSONS = 2;

/** The fighters are drawn as they were this many milliseconds ago, so that a late message does not show. */
const BEHIND = 80;

export interface Bubble {
  id: number;
  /** Over the head of a fighter, or beside the name of their coach. */
  of: 'fighter' | 'coach' | 'announcer';
  who: number;
  words: string;
  until: number;
  isGood: boolean;
}

export interface Hud {
  moment: Moment | null;
  bubbles: Bubble[];
  /** The button that would save the fighter now. */
  hint: CommandName | null;
  isWaiting: boolean;
}

/** Runs a page's view of the bout: hears the server, draws, and sends what the coach presses. */
export class Game {
  onHud: (hud: Hud) => void = () => undefined;
  readonly sounds = new Sounds();
  private readonly messaging: ReturnType<typeof appMessaging>;
  private readonly heard: { close(): void }[];
  private moments: { at: number; moment: Moment }[] = [];
  private bubbles: Bubble[] = [];
  private bout = -1;
  private corners: CornerInfo[] = [];
  private coaches: number[] = [];
  private readonly taught = new Map<string, number>();
  private threat: { since: number; answer: CommandName | null } = { since: -1, answer: null };
  private nextId = 1;
  private toldHud = 0;

  constructor(client: Parameters<typeof appMessaging>[0], private readonly stage: Stage | null) {
    this.messaging = appMessaging(client);
    this.heard = [
      this.messaging.on(BoutStateMessage, (m) => {
        if (m.Bout !== this.bout) {
          this.bout = m.Bout;
          this.moments = [];
          this.bubbles = [];
        }
        const moment: Moment = { time: m.Time, phase: PHASES[m.Phase] ?? 'fight', round: m.Round, rounds: [m.Blue, m.Red], winner: m.Winner, left: m.Left, pace: m.Pace, fighters: readFighters(m.Fighters) };
        const last = this.moments.at(-1);
        // Messages can arrive in the wrong order
        if (last && moment.time < last.moment.time) return;
        this.moments.push({ at: performance.now(), moment });
        if (this.moments.length > 12) this.moments.shift();
      }),
      this.messaging.on(BoutCueMessage, (m) => this.cue(cueName(m.Kind), m)),
    ];
  }

  get now(): Moment | null {
    return this.moments.at(-1)?.moment ?? null;
  }

  set(corners: CornerInfo[], side: number, coaches: number[]) {
    this.corners = corners;
    this.coaches = coaches;
    this.stage?.set(corners, side);
  }

  shout(corner: number, command: CommandName) {
    this.sounds.wake();
    this.sounds.tap();
    void this.messaging.send(CoachInputMessage, { Corner: corner, Command: COMMANDS.indexOf(command) });
  }

  cheer(corner: number) {
    this.sounds.wake();
    this.sounds.cheer(0.1);
    this.stage?.hearts(corner);
    void this.messaging.send(CoachInputMessage, { Corner: corner, Command: -1 });
  }

  frame(dt: number) {
    const at = performance.now();
    const newest = this.moments.at(-1);
    if (newest) {
      const { moment } = newest;
      this.stage?.frame(dt, moment, this.placeAt(at - BEHIND), Math.min(0.25, (at - newest.at) / 1000));
      this.sounds.hall(Math.max(moment.fighters[0].cheer, moment.fighters[1].cheer, moment.phase === 'over' || moment.phase === 'roundOver' ? 0.8 : 0), moment.phase === 'corner');
      this.watch(moment);
    }
    if (at - this.toldHud > 60) {
      this.toldHud = at;
      this.bubbles = this.bubbles.filter((b) => b.until > at);
      this.onHud({ moment: newest?.moment ?? null, bubbles: this.bubbles, hint: this.threat.answer, isWaiting: this.coaches.length === 1 && newest !== undefined && MOVES[newest.moment.fighters[this.coaches[0]].move] === 'coil' });
    }
  }

  close() {
    this.heard.forEach((h) => h.close());
    this.sounds.close();
    this.stage?.close();
  }

  private placeAt(at: number): Moment {
    const { moments } = this;
    let i = moments.length - 1;
    while (i > 0 && moments[i - 1].at > at) i--;
    if (i === 0) return moments[0].moment;
    const [a, b] = [moments[i - 1], moments[i]];
    const t = Math.min(1, Math.max(0, (at - a.at) / Math.max(1, b.at - a.at)));
    const mix = (who: number) => {
      const [p, q] = [a.moment.fighters[who], b.moment.fighters[who]];
      const turn = Math.atan2(Math.sin(q.facing - p.facing), Math.cos(q.facing - p.facing));
      return { ...q, x: p.x + (q.x - p.x) * t, z: p.z + (q.z - p.z) * t, facing: p.facing + turn * t };
    };
    return { ...b.moment, fighters: [mix(0), mix(1)] };
  }

  /** Shows a new coach the right button for the first attacks. */
  private watch(moment: Moment) {
    if (this.coaches.length !== 1 || moment.phase !== 'fight') {
      this.threat.answer = null;
      return;
    }
    const other = moment.fighters[1 - this.coaches[0]];
    const move = MOVES[other.move];
    const since = moment.time - other.age;
    const answer = ANSWERS[move];
    if (!answer || other.age > other.windup + 0.1) {
      this.threat.answer = null;
    } else if (Math.abs(since - this.threat.since) > 0.3) {
      const taught = this.taught.get(answer) ?? 0;
      this.taught.set(answer, taught + 1);
      this.threat = { since, answer: taught < LESSONS ? answer : null };
    }
  }

  private say(of: Bubble['of'], who: number, words: string, seconds: number, isGood = false) {
    if (!words) return;
    this.bubbles = this.bubbles.filter((b) => b.of !== of || (of !== 'announcer' && b.who !== who));
    this.bubbles.push({ id: this.nextId++, of, who, words, until: performance.now() + Math.max(1100, seconds * 1000 + 350), isGood });
  }

  private cue(name: ReturnType<typeof cueName>, m: { Bout: number; Who: number; Move: number; Power: number; Words: string; Seconds: number; Good: boolean }) {
    if (!name || (this.bout >= 0 && m.Bout < this.bout)) return;
    const { sounds, stage } = this;
    const tone = (who: number) => DESIGNS[this.corners[who]?.kind]?.tone ?? 1;
    const move = MOVES[m.Move];
    stage?.cue(name, m.Who, m.Power);
    switch (name) {
      case 'fighter':
        this.say('fighter', m.Who, m.Words, m.Seconds);
        stage?.talks(m.Who, m.Seconds);
        break;
      case 'coach':
        this.say('coach', m.Who, m.Words, m.Seconds, m.Good);
        stage?.hears(m.Who);
        break;
      case 'voice':
        stage?.hears(m.Who);
        break;
      case 'announcer':
        this.say('announcer', -1, m.Words, m.Seconds);
        break;
      case 'crowd':
        stage?.hearts(m.Who);
        sounds.cheer(0.15);
        break;
      case 'bell':
        sounds.bell(1);
        break;
      case 'windup':
        sounds.squeak(tone(m.Who), 'effort');
        if (move !== 'tickle') sounds.gasp();
        break;
      case 'hit':
        if (move === 'tickle') sounds.squeak(tone(1 - m.Who), 'giggle');
        else {
          sounds.thud(m.Power);
          sounds.boing(tone(1 - m.Who));
          sounds.squeak(tone(1 - m.Who), 'hurt');
        }
        sounds.cheer(Math.min(1, m.Power));
        break;
      case 'clash':
        sounds.thud(1);
        sounds.boing(0.7);
        break;
      case 'blocked':
        sounds.thud(0.2);
        sounds.boing(1.4);
        break;
      case 'splat':
        sounds.splat();
        sounds.cheer(0.5);
        break;
      case 'evaded':
        sounds.whoosh();
        sounds.cheer(0.5);
        sounds.squeak(tone(m.Who), 'happy');
        break;
      case 'missed':
        sounds.whoosh(false);
        break;
      case 'ropes':
        sounds.boing(1.8);
        break;
      case 'dizzy':
        sounds.dizzy();
        sounds.thud(1);
        break;
      case 'roundEnd':
        sounds.bell(3);
        sounds.cheer(1);
        break;
      case 'boutEnd':
        sounds.cheer(1);
        break;
      case 'obeyed':
        if (this.coaches.includes(m.Who)) sounds.yes();
        break;
      case 'refused':
      case 'sulked':
        if (this.coaches.includes(m.Who)) sounds.no();
        break;
    }
  }
}
