import './cheatcode.css';

import { memo, useEffect, useMemo, useRef, useState, type PointerEvent as Press } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Sandbox, type Cheat, type Frame } from './sandbox';
import { Sounds } from './sounds';
import { Stage } from './stage';

const KEYS: Record<string, [number, number]> = { KeyW: [0, 1], ArrowUp: [0, 1], KeyS: [0, -1], ArrowDown: [0, -1], KeyA: [-1, 0], ArrowLeft: [-1, 0], KeyD: [1, 0], ArrowRight: [1, 0] };
const STICK = 52;

const isTyping = () => {
  const at = document.activeElement;
  return at instanceof HTMLElement && (at.isContentEditable || at.tagName === 'INPUT' || at.tagName === 'TEXTAREA');
};
const isOnButton = () => document.activeElement instanceof HTMLButtonElement;

interface Events {
  star: (count: number) => void;
  broken: (cheat: string) => void;
}

/** Runs the rules, the drawing and the player's input together. */
class Play {
  readonly stage: Stage;
  readonly sounds = new Sounds();
  readonly keys = new Set<string>();
  stick = { x: 0, y: 0 };
  jump = false;
  pressed: number[] = [];
  private readonly sandbox: Sandbox;
  private frame = 0;
  private last = performance.now();
  private since = 0;

  constructor(host: HTMLElement, rules: string, private readonly on: { frame: (f: Frame, fresh: boolean) => void; stuck: (cheat: string) => void }) {
    this.stage = new Stage(host);
    this.sandbox = new Sandbox(rules, this.onFrame, this.on.stuck);
    this.frame = requestAnimationFrame(this.tick);
  }

  set(cheats: Cheat[], anew: boolean) {
    this.sandbox.set(cheats, anew);
  }

  close() {
    cancelAnimationFrame(this.frame);
    this.sandbox.close();
    this.stage.close();
    this.sounds.close();
  }

  private readonly onFrame = (f: Frame, fresh: boolean) => {
    if (fresh) this.stage.clear();
    this.stage.show(f, 1 / 60);
    for (const e of f.events) {
      if (e.type === 'sound') this.sounds.play(e.name);
      else if (e.type === 'land' && e.hard > 0.35) this.sounds.play('land', e.hard);
    }
    this.on.frame(f, fresh);
  };

  private readonly tick = (now: number) => {
    this.frame = requestAnimationFrame(this.tick);
    const dt = Math.min(0.1, (now - this.last) / 1000);
    if (now - this.last > 700) this.sandbox.rest();
    this.last = now;
    this.since += dt;

    let x = this.stick.x;
    let y = this.stick.y;
    for (const key of this.keys) {
      x += KEYS[key]?.[0] ?? 0;
      y += KEYS[key]?.[1] ?? 0;
    }
    const far = Math.hypot(x, y);
    if (far > 1) {
      x /= far;
      y /= far;
    }
    const turn = this.stage.heading;
    const moves = { x: Math.sin(turn) * y - Math.cos(turn) * x, z: Math.cos(turn) * y + Math.sin(turn) * x, jump: this.jump || this.keys.has('Space'), pressed: this.pressed };
    // Walking to a side slowly brings the camera round, so that a phone needs only one thumb
    if (far > 0.1) this.stage.yaw -= x * dt * 0.75;
    if (this.sandbox.step(Math.min(0.05, this.since), moves)) {
      this.since = 0;
      this.pressed = [];
    }
    this.stage.draw(dt);
  };
}

// The rules (sim.js) limit how long a text is and how many buttons there are. A cheat can replace the rules in its worker, so the page applies the same limits itself
const MOST_SAID = 90;
const MOST_BUTTONS = 4;
const MOST_LABEL = 14;
const labels = (buttons: unknown): string[] => (Array.isArray(buttons) ? buttons.slice(0, MOST_BUTTONS).map((label) => String(label).slice(0, MOST_LABEL)) : []);

const readCheats = (json: unknown): Cheat[] => (typeof json === 'string' ? (JSON.parse(json) as Cheat[]) : []);

// The game (GameNodes.cs). The rules and the cheats come from the server and run here, in a sandbox.
const GameView = memo(function GameView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const hostRef = useRef<HTMLDivElement>(null);
  const playRef = useRef<Play | null>(null);
  const [failed, setFailed] = useState(false);
  const [count, setCount] = useState(0);
  const [says, setSays] = useState<{ text: string; id: number } | null>(null);
  const [buttons, setButtons] = useState<string[]>([]);
  const [thumb, setThumb] = useState<{ x: number; y: number; dx: number; dy: number } | null>(null);
  const [touch, setTouch] = useState(false);

  const rules = String(node?.props['rules'] ?? '');
  const cheatsJson = node?.props['cheats'];
  const cheats = useMemo(() => readCheats(cheatsJson), [cheatsJson]);
  const round = Number(node?.props['round'] ?? 0);
  const roundRef = useRef(round);
  const busy = node?.props['busy'] === true;
  const total = Number(node?.props['total'] ?? 6);

  const eventsRef = useRef<Events>({ star: () => {}, broken: () => {} });
  eventsRef.current = {
    star: (stars) => context.dispatchAction?.(node?.props['starId'] as string, { stars }),
    broken: (cheat) => context.dispatchAction?.(node?.props['brokenId'] as string, { cheat }),
  };

  useEffect(() => {
    let quiet = 0;
    let play: Play;
    try {
      play = new Play(hostRef.current!, rules, {
        stuck: (cheat) => eventsRef.current.broken(cheat),
        frame: (f, fresh) => {
          if (f.buttons) setButtons(labels(f.buttons));
          for (const e of f.events) {
            if (e.type === 'broken') eventsRef.current.broken(String(e.cheat).slice(0, 16));
            else if (e.type === 'say') {
              setSays({ text: String(e.text).slice(0, MOST_SAID), id: performance.now() });
              clearTimeout(quiet);
              quiet = window.setTimeout(() => setSays(null), Math.min(8, Math.max(0.5, Number(e.seconds) || 2.5)) * 1000);
            } else if (e.type === 'star') {
              setCount(e.count);
              eventsRef.current.star(e.count);
              if (e.count === e.total) play.sounds.play('win');
            }
          }
          if (fresh && f.buttons === undefined) setButtons([]);
        },
      });
    } catch (error) {
      console.error('The game did not open', error);
      queueMicrotask(() => setFailed(true));
      return undefined;
    }
    playRef.current = play;
    return () => {
      clearTimeout(quiet);
      playRef.current = null;
      play.close();
    };
  }, [rules]);

  useEffect(() => {
    const anew = roundRef.current !== round;
    roundRef.current = round;
    if (anew) queueMicrotask(() => setCount(0));
    playRef.current?.set(cheats, anew);
  }, [cheats, round, rules]);

  // Writing a cheat takes the keys away from the game, and sending it gives them back
  useEffect(() => {
    if (busy && isTyping()) (document.activeElement as HTMLElement).blur();
  }, [busy]);

  const knownRef = useRef(cheats.length);
  useEffect(() => {
    if (cheats.length > knownRef.current) playRef.current?.sounds.play('cheat');
    knownRef.current = cheats.length;
  }, [cheats.length]);

  useEffect(() => {
    const down = (e: KeyboardEvent) => {
      const play = playRef.current;
      if (!play || isTyping() || e.metaKey || e.ctrlKey || e.altKey) return;
      play.sounds.wake();
      if (e.code in KEYS || (e.code === 'Space' && !isOnButton())) {
        play.keys.add(e.code);
        e.preventDefault();
      } else if (/^Digit[1-4]$/.test(e.code) && !e.repeat) play.pressed.push(Number(e.code.slice(5)) - 1);
    };
    const up = (e: KeyboardEvent) => playRef.current?.keys.delete(e.code);
    const loose = () => playRef.current?.keys.clear();
    window.addEventListener('keydown', down);
    window.addEventListener('keyup', up);
    window.addEventListener('blur', loose);
    return () => {
      window.removeEventListener('keydown', down);
      window.removeEventListener('keyup', up);
      window.removeEventListener('blur', loose);
    };
  }, []);

  const stickRef = useRef<{ id: number; x: number; y: number } | null>(null);
  const dragRef = useRef<{ id: number; x: number; y: number } | null>(null);
  const onDown = (e: Press<HTMLDivElement>) => {
    const play = playRef.current;
    if (!play || e.target !== hostRef.current?.querySelector('canvas')) return;
    play.sounds.wake();
    if (document.activeElement instanceof HTMLElement) document.activeElement.blur();
    e.currentTarget.setPointerCapture(e.pointerId);
    const box = e.currentTarget.getBoundingClientRect();
    const x = e.clientX - box.left;
    const y = e.clientY - box.top;
    if (e.pointerType === 'touch') setTouch(true);
    if (e.pointerType === 'touch' && !stickRef.current && x < box.width / 2) {
      stickRef.current = { id: e.pointerId, x, y };
      setThumb({ x, y, dx: 0, dy: 0 });
    } else {
      dragRef.current = { id: e.pointerId, x, y };
    }
  };
  const onMove = (e: Press<HTMLDivElement>) => {
    const play = playRef.current;
    if (!play) return;
    const box = e.currentTarget.getBoundingClientRect();
    const x = e.clientX - box.left;
    const y = e.clientY - box.top;
    if (stickRef.current?.id === e.pointerId) {
      const dx = x - stickRef.current.x;
      const dy = y - stickRef.current.y;
      const k = Math.min(1, STICK / (Math.hypot(dx, dy) || 1));
      play.stick = { x: (dx * k) / STICK, y: (-dy * k) / STICK };
      setThumb({ x: stickRef.current.x, y: stickRef.current.y, dx: dx * k, dy: dy * k });
    } else if (dragRef.current?.id === e.pointerId) {
      play.stage.yaw -= (x - dragRef.current.x) * 0.0062;
      play.stage.pitch = Math.min(1.35, Math.max(-0.35, play.stage.pitch + (y - dragRef.current.y) * 0.0045));
      dragRef.current = { id: e.pointerId, x, y };
    }
  };
  const onUp = (e: Press<HTMLDivElement>) => {
    if (stickRef.current?.id === e.pointerId) {
      stickRef.current = null;
      setThumb(null);
      if (playRef.current) playRef.current.stick = { x: 0, y: 0 };
    } else if (dragRef.current?.id === e.pointerId) dragRef.current = null;
  };
  const setJump = (on: boolean) => {
    if (!playRef.current) return;
    playRef.current.sounds.wake();
    playRef.current.jump = on;
  };

  return (
    <div ref={hostRef} className={`cheat-game ${className ?? ''}`} data-touch={touch || undefined} onPointerDown={onDown} onPointerMove={onMove} onPointerUp={onUp} onPointerCancel={onUp}>
      {failed && <p className="cheat-none">This browser can't show 3D.</p>}
      <div className="cheat-stars" role="status" aria-label={`${count} of ${total} stars`}>
        {Array.from({ length: total }, (_, i) => (
          <svg key={`star ${String(i)}`} viewBox="0 0 24 24" data-got={i < count || undefined} aria-hidden="true">
            <path d="M12 2.6l2.85 5.9 6.45.9-4.7 4.5 1.15 6.45L12 17.3l-5.75 3.05L7.4 13.9 2.7 9.4l6.45-.9z" />
          </svg>
        ))}
      </div>
      {says && (
        <p key={says.id} className="cheat-says" aria-live="polite">
          {says.text}
        </p>
      )}
      {thumb && (
        <div className="cheat-stick" style={{ left: thumb.x, top: thumb.y }} aria-hidden="true">
          <i style={{ transform: `translate(${thumb.dx}px, ${thumb.dy}px)` }} />
        </div>
      )}
      <div className="cheat-hands">
        {buttons.map((label, i) => (
          <button key={`${String(i)} ${label}`} type="button" onPointerDown={(e) => e.preventDefault()} onClick={() => playRef.current?.pressed.push(i)}>
            {label}
            <kbd>{i + 1}</kbd>
          </button>
        ))}
        <button type="button" className="cheat-jump" onPointerDown={(e) => { e.currentTarget.setPointerCapture(e.pointerId); setJump(true); }} onPointerUp={() => setJump(false)} onPointerCancel={() => setJump(false)}>
          Jump
        </button>
      </div>
    </div>
  );
});

export function createGameResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'cheat-game' ? GameView : undefined);
}
