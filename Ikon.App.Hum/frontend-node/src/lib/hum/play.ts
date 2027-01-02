import { appMessaging } from '@ikonai/sdk';
import type { UiComponentRendererProps } from '@ikonai/sdk-react-ui';
import { HumCueMessage } from '../../generated/protocol/hum-cue';
import { HumTapMessage } from '../../generated/protocol/hum-tap';
import { HumTuneMessage } from '../../generated/protocol/hum-tune';
import { HumVoiceMessage } from '../../generated/protocol/hum-voice';
import type { BandInfo } from './band';
import { Clock } from './clock';
import { beginOf, padNotes, readCue, ticksAt, TICKS_PER_BEAT, type Cue } from './cue';
import { Ear, type EarProblem } from './ear';
import type { Frame } from './hearing/pitch';
import { hearPart, hearTune, type TuneNote } from './hearing/tune';
import { PEOPLE } from './players';
import type { Stage } from './scene/stage';
import { Live, toMuLaw, type Hit } from './sound/live';

type Client = NonNullable<UiComponentRendererProps['context']['client']>;

/** What came out of a hum. */
type Heard = 'tune' | 'part' | 'nothing';

/** The hand of a drummer starts to move this much before the sound. */
const PREPARE_MS = 110;
const STEPS_PER_BEAT = 4;
/** A press just before a sixteenth waits for it. The wait is too short to feel. */
const LONGEST_WAIT_MS = 70;
const QUIET_DB = -52;

/** Connects the clock, the sound, the stage and the ear of one page. */
export class Play {
  onSound: ((isOn: boolean) => void) | null = null;
  /** The hum reached its longest, or whoever hummed has been quiet for a while. */
  onHumOver: (() => void) | null = null;
  /** This machine can not keep up with the picture. */
  onSlow: (() => void) | null = null;
  readonly clock: Clock;
  readonly live: Live;
  private readonly messaging;
  private readonly subscriptions: { close: () => void }[];
  private hits: (Hit & { isPrepared?: boolean })[] = [];
  private band: BandInfo | null = null;
  private ear: Ear | null = null;
  private humming: 'tune' | 'part' | null = null;
  private lastLoudAt = 0;
  private level = 0;
  /** The recordings of the last hums, by their number. An undo can bring an earlier tune back, and its own humming belongs to it. */
  private readonly voices = new Map<number, Float32Array>();
  /** The number of the last hum that became a tune. */
  take = 0;
  private lastFrame = 0;
  private slow = 0;
  private lastNumber = 0;

  constructor(client: Client, readonly stage: Stage) {
    this.messaging = appMessaging(client);
    this.clock = new Clock(this.messaging);
    this.live = new Live(this.clock);
    this.live.onHit = (hit) => {
      this.hits.push(hit);
      this.hits.sort((a, b) => a.at - b.at);
    };
    this.live.onSound = (isOn) => this.onSound?.(isOn);
    this.subscriptions = [
      this.messaging.on(HumCueMessage, (m) => {
        const cue = readCue(m);
        const begin = beginOf(cue);
        this.hits = this.hits.filter((h) => h.at < begin || h.who !== 0);
        this.live.setCue(cue);
      }),
      this.messaging.on(HumTapMessage, (m) => {
        const cue = this.live.cueAt(m.At);
        if (cue) this.live.plan(m.Player, padNotes(cue, m.At, m.Player, m.Pad), m.At, m.Loud, m.Who);
      }),
      this.messaging.on(HumVoiceMessage, (m) => this.live.setVoice(m.Sound.slice(), Ear.rate)),
    ];
  }

  setBand(band: BandInfo) {
    this.band = band;
    this.stage.setPlayers(band.players.map((p) => ({ sound: p.sound, isOut: p.isOut && !p.takenBy })));
    if (this.lastNumber && band.number !== this.lastNumber && !band.isGuestTune && !this.humming) this.stage.cheer();
    this.lastNumber = band.number;
    this.setMode();
  }

  /** The cue that is heard now. */
  get cue(): Cue | null {
    return this.live.cueAt(this.clock.now);
  }

  /** Sixteenths of the tune at this moment. Below 0 while the band counts. */
  get step(): number {
    const cue = this.cue;
    return cue ? (ticksAt(cue, this.clock.now) / TICKS_PER_BEAT) * STEPS_PER_BEAT : 0;
  }

  get frames(): readonly Frame[] {
    return this.ear?.frames ?? [];
  }

  // Humming

  async startHum(what: 'tune' | 'part'): Promise<EarProblem | null> {
    this.stopEar();
    this.humming = what;
    this.setMode();
    const ear = new Ear(this.live.context);
    this.ear = ear;
    this.lastLoudAt = 0;
    ear.onFrames = (frames) => {
      const loud = Math.max(...frames.map((f) => f.loud));
      this.level = Math.min(1, Math.max(0, (loud + 55) / 40));
      const now = performance.now();
      if (loud > QUIET_DB && frames.some((f) => f.pitch > 0)) this.lastLoudAt = now;
      const isDone = ear.isFull || (this.lastLoudAt > 0 && now - this.lastLoudAt > 2600);
      if (isDone) this.onHumOver?.();
    };
    const problem = await ear.open(what === 'part');
    if (problem && this.ear === ear) this.cancelHum();
    return problem;
  }

  /** Ends the hum and sends what was heard, as notes. */
  finishHum(): Heard {
    const { ear, humming } = this;
    const cue = this.cue;
    this.stopEar();
    if (!ear || !humming || ear.frames.length === 0) {
      this.setMode();
      return 'nothing';
    }
    let heard: Heard = 'nothing';
    if (humming === 'part' && cue) {
      const startedAt = this.clock.now - (performance.now() - ear.startedAt);
      const stepMs = (cue.tickMs * TICKS_PER_BEAT) / STEPS_PER_BEAT;
      const start = (cue.fromBar * cue.barTicks) / (TICKS_PER_BEAT / STEPS_PER_BEAT) + (startedAt - cue.startsAt) / stepMs;
      const notes = hearPart(ear.frames, (stepMs * STEPS_PER_BEAT) / 1000, start);
      if (notes?.length) {
        this.messaging.send(HumTuneMessage, { ...EMPTY, IsPart: true, Notes: flat(notes) });
        heard = 'part';
      }
    } else {
      const tune = hearTune(ear.frames);
      if (tune) {
        this.messaging.send(HumTuneMessage, {
          IsPart: false,
          Tempo: tune.tempo,
          Meter: tune.meter,
          Tonic: tune.tonic,
          IsMinor: tune.isMinor,
          Bars: tune.bars,
          IsSwung: tune.isSwung,
          IsTapped: tune.isTapped,
          Notes: flat(tune.notes),
          Take: ++this.take,
        });
        this.voices.set(this.take, trimmed(ear));
        this.voices.delete(this.take - TAKES_HELD);
        heard = 'tune';
      }
    }
    // The band stays quiet until the new cue begins
    if (heard === 'tune') this.waitForCue(cue?.number ?? 0);
    else this.setMode();
    return heard;
  }

  cancelHum() {
    this.stopEar();
    this.setMode();
  }

  get isHumming() {
    return this.humming !== null;
  }

  /** Sends the voice of one hum. Called only after the singer chose to keep it with the song that came from that hum. */
  sendVoice(song: string, take: number) {
    const voice = this.voices.get(take);
    if (voice) this.messaging.send(HumVoiceMessage, { Song: song, Sound: toMuLaw(voice) });
  }

  // Playing along

  press(player: number, pad: number, loud: number) {
    this.live.wake();
    const cue = this.cue;
    if (!cue) return;
    const now = this.clock.now;
    const stepMs = (cue.tickMs * TICKS_PER_BEAT) / STEPS_PER_BEAT;
    const steps = (now - cue.startsAt) / stepMs;
    const nearest = cue.startsAt + Math.round(steps) * stepMs;
    const wait = nearest - now;
    if (wait > 0 && wait <= LONGEST_WAIT_MS) this.live.plan(player, padNotes(cue, nearest, player, pad), nearest, loud, -1);
    else {
      const notes = padNotes(cue, now, player, pad);
      this.live.press(player, notes, loud);
      this.hits.unshift({ at: now, long: 400, player, pitch: notes[0] ?? 60, loud, who: -1 });
    }
    // The others hear it at the same place one bar later, where everybody's clock agrees
    this.messaging.send(HumTapMessage, { Player: player, Pad: pad, At: nearest + cue.barTicks * cue.tickMs, Loud: loud, Who: 0 });
  }

  /** Lets a note of the tune be heard while it is moved. */
  tryNote(pitch: number) {
    const lead = this.band?.players.findIndex((p) => p.isLead) ?? -1;
    if (lead > 0) this.live.press(lead, [Math.max(48, Math.min(84, pitch))], 0.8, 0.3);
  }

  frame(dt: number) {
    const now = this.clock.now;
    while (this.hits.length && this.hits[0].at <= now) {
      const hit = this.hits.shift()!;
      const person = this.band?.people.find((p) => p.client === hit.who);
      if (now - hit.at < 250 && !this.isStill) this.stage.hit(hit.player, hit.pitch, hit.loud, hit.long / 1000, person && PEOPLE[person.color]?.color);
    }
    for (const hit of this.hits) {
      if (hit.at > now + PREPARE_MS) break;
      if (!hit.isPrepared && !this.isStill) this.stage.prepare(hit.player, hit.pitch);
      hit.isPrepared = true;
    }
    const { cue } = this;
    if (cue) this.stage.setLead(cue.leads[Math.floor((Math.max(0, ticksAt(cue, now)) / cue.loopTicks) * cue.rounds)] ?? cue.leads[0]);
    const isPlaying = !this.isStill && this.clock.isSet && cue !== null;
    this.stage.frame(dt, { beat: this.step / STEPS_PER_BEAT, isPlaying, isListening: this.humming !== null, hum: this.level });
    this.level *= Math.exp(-dt * 3);
    this.keepUp(dt);
  }

  close() {
    this.stopEar();
    this.subscriptions.forEach((s) => s.close());
    this.clock.close();
    this.live.close();
    this.stage.close();
  }

  private get isStill() {
    return this.humming === 'tune' || this.band?.isWaiting === true;
  }

  private keepUp(dt: number) {
    if (document.hidden) return;
    this.lastFrame += 1;
    this.slow += dt > 0.045 ? 1 : 0;
    if (this.lastFrame < 120) return;
    if (this.slow > 72) this.onSlow?.();
    this.lastFrame = 0;
    this.slow = 0;
  }

  private setMode() {
    if (this.humming) this.live.setMode(this.humming === 'tune' ? 'silent' : 'beat');
    else if (this.band?.isWaiting) this.live.setMode('silent');
    else this.live.setMode(this.band?.isGuestTune && this.band.number === 1 ? 'soft' : 'full');
  }

  private waitForCue(number: number) {
    this.humming = null;
    this.live.setMode('silent');
    const giveUpAt = performance.now() + 2500;
    const look = () => {
      if (this.humming) return;
      const next = this.live.latest;
      const isHere = next !== null && next.number > number && this.clock.now >= beginOf(next) - next.voiceMs - 60;
      if (isHere || performance.now() > giveUpAt) this.setMode();
      else window.setTimeout(look, 15);
    };
    look();
  }

  private stopEar() {
    this.ear?.close();
    this.ear = null;
    this.humming = null;
  }
}

const EMPTY = { IsPart: false, Tempo: 100, Meter: 4, Tonic: 0, IsMinor: false, Bars: 2, IsSwung: false, IsTapped: false, Take: 0 };

/** As many recordings as there are steps to undo, and the one that plays (TakesHeld in HumApp.Shelf.cs). */
const TAKES_HELD = 21;

const flat = (notes: TuneNote[]) => notes.flatMap((n) => [n.at, n.long, Math.round(n.pitch), Math.round(n.loud * 100)]);

/** The voice without the silence before and after it. */
function trimmed(ear: Ear): Float32Array {
  const isVoice = (f: Frame) => f.loud > QUIET_DB && f.pitch > 0;
  const first = Math.max(0, ear.frames.findIndex(isVoice) - 15);
  const last = Math.min(ear.frames.length, ear.frames.reduce((at, f, i) => (isVoice(f) ? i : at), 0) + 30);
  const sound = ear.sound.slice(first * (Ear.rate / 100), last * (Ear.rate / 100));
  const top = sound.reduce((a, b) => Math.max(a, Math.abs(b)), 0.01);
  const edge = Ear.rate * 0.03;
  return sound.map((s, i) => ((s * 0.7) / top) * Math.min(1, i / edge, (sound.length - i) / edge));
}
