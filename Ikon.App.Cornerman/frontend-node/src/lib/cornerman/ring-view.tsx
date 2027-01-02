import './cornerman.css';

import { memo, type RefObject, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type CommandName, Game, type Hud } from './game';
import { QUALITY, Stage } from './scene/stage';
import { type CornerInfo, CORNERS } from './state';

const EMPTY: Hud = { moment: null, bubbles: [], hint: null, isWaiting: false };

/** The buttons, with a key for each. The first row saves the fighter, and the second one attacks. */
const PADS: { command: CommandName; label: string; key: string }[] = [
  { command: 'duck', label: 'Duck', key: 'D' },
  { command: 'jump', label: 'Jump', key: 'J' },
  { command: 'dodge', label: 'Dodge', key: 'S' },
  { command: 'behind', label: 'Behind', key: 'E' },
  { command: 'away', label: 'Rest', key: 'R' },
  { command: 'belly', label: 'Belly', key: 'B' },
  { command: 'grab', label: 'Throw', key: 'T' },
  { command: 'tickle', label: 'Tickle', key: 'K' },
  { command: 'pie', label: 'Pie', key: 'P' },
  { command: 'wait', label: 'Wait', key: 'W' },
];

const hasFinger = () => matchMedia('(pointer: coarse)').matches;

const RingNode = memo(function RingNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const { client } = context;
  const openId = String(props.openId ?? '');
  const cornersText = String(props.corners ?? '[]');
  const coachesText = String(props.coaches ?? '');
  const corners = useMemo(() => JSON.parse(cornersText) as CornerInfo[], [cornersText]);
  const coaches = useMemo(() => coachesText.split(' ').filter(Boolean).map(Number), [coachesText]);

  // The server starts the bout once the page can hear it
  const toldRef = useRef<unknown>(null);
  useEffect(() => {
    if (!client || !openId || toldRef.current === client) return;
    toldRef.current = client;
    context.dispatchAction(openId, 'open');
  }, [client, openId, context]);

  const isLettered = useLetters();
  if (!client || corners.length < 2 || !isLettered) return null;
  return <RingView client={client} corners={corners} coaches={coaches} side={Number(props.side ?? 0)} screen={String(props.screen)} isMenuOpen={props.isMenuOpen === true} />;
});

/** The name on the mat is drawn once, so it waits a moment for the letters to arrive. */
function useLetters() {
  const [isThere, setIsThere] = useState(false);
  useEffect(() => {
    const late = setTimeout(() => setIsThere(true), 1500);
    // Without them the name is drawn in the letters of the browser
    void Promise.allSettled([document.fonts.load('150px "Bagel Fat One"')]).then(() => setIsThere(true));
    return () => clearTimeout(late);
  }, []);
  return isThere;
}

interface RingProps {
  client: ConstructorParameters<typeof Game>[0];
  corners: CornerInfo[];
  coaches: number[];
  side: number;
  screen: string;
  isMenuOpen: boolean;
}

function RingView({ client, corners, coaches, side, screen, isMenuOpen }: RingProps) {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const gameRef = useRef<Game | null>(null);
  const headsRef = useRef<(HTMLDivElement | null)[]>([null, null]);
  const callRef = useRef<HTMLParagraphElement>(null);
  const [hud, setHud] = useState(EMPTY);
  const [isFailed, setIsFailed] = useState(false);
  const isPhone = screen === 'phone';

  useEffect(() => {
    const canvas = canvasRef.current;
    const isCalm = matchMedia('(prefers-reduced-motion: reduce)').matches;
    let stage: Stage | null = null;
    if (canvas) {
      try {
        stage = new Stage(canvas, hasFinger() ? QUALITY.light : QUALITY.full, isCalm);
      } catch (e) {
        // The names, the bars and the buttons work without the picture
        console.warn('The ring can not be drawn:', e);
        setIsFailed(true);
      }
    }
    const game = new Game(client, stage);
    game.onHud = setHud;
    gameRef.current = game;
    const fit = () => {
      if (!canvas) return;
      const isTall = canvas.clientWidth < 1200;
      stage?.resize(canvas.clientWidth, canvas.clientHeight, { top: isTall ? 0.12 : 0.06, bottom: screen === 'stage' ? 0 : isTall ? Math.min(0.4, 290 / canvas.clientHeight) : 0.1 });
    };
    const size = new ResizeObserver(fit);
    if (canvas) size.observe(canvas);
    fit();
    let last = performance.now();
    const spot = { x: 0, y: 0 };
    let frame = requestAnimationFrame(function tick() {
      frame = requestAnimationFrame(tick);
      const now = performance.now();
      const dt = Math.min(0.1, Math.max(0.001, (now - last) / 1000));
      last = now;
      game.frame(dt);
      if (!stage || !canvas) return;
      canvas.dataset.rate = stage.rate.toFixed(0);
      headsRef.current.forEach((head, who) => {
        if (!head) return;
        stage.above(who, spot);
        const [w, h] = [canvas.clientWidth, canvas.clientHeight];
        const half = Math.min(150, w * 0.32);
        const call = callRef.current;
        const top = stage.isInCorner ? 24 : call ? call.offsetTop + call.offsetHeight + 64 : 150;
        head.style.transform = `translate(${Math.min(w - half, Math.max(half, spot.x * w))}px, ${Math.min(h * 0.62, Math.max(top, spot.y * h))}px)`;
      });
    });
    const wake = () => game.sounds.wake();
    window.addEventListener('pointerdown', wake);
    window.addEventListener('keydown', wake);
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('keydown', wake);
      game.close();
      gameRef.current = null;
    };
  }, [client, screen]);

  useEffect(() => {
    gameRef.current?.set(corners, side, coaches);
  }, [client, screen, corners, side, coaches]);

  useKeys(gameRef, coaches, isMenuOpen, hud.isWaiting);

  const { moment } = hud;
  const isFighting = moment?.phase === 'fight';
  const count = coaches.length;
  return (
    <div className="corner" data-screen={screen} data-phase={moment?.phase}>
      {!isPhone && <canvas ref={canvasRef} className="corner-canvas" role="img" aria-label={`${corners[0].name} wrestles ${corners[1].name}`} />}
      {isPhone && moment && (
        <div className="corner-own" style={{ background: CORNERS[coaches[0] ?? side].dark }}>
          <img src={`/cast/${corners[coaches[0] ?? side].kind}.webp`} alt="" />
          <p>{corners[coaches[0] ?? side].name}</p>
        </div>
      )}
      {isFailed && <p className="corner-broken">This browser can not draw the ring. Try another browser.</p>}
      {moment && !isPhone && <Board hud={hud} corners={corners} side={side} />}
      {!isPhone &&
        [0, 1].map((who) => (
          <div
            key={who}
            ref={(head) => {
              headsRef.current[who] = head;
            }}
            className="corner-head"
          >
            {hud.bubbles.filter((b) => b.of === 'fighter' && b.who === who).map((b) => (
              <p key={b.id} className="corner-bubble">{b.words}</p>
            ))}
          </div>
        ))}
      {hud.bubbles.filter((b) => b.of === 'coach').map((b) => (
        <p key={b.id} className="corner-shout" data-own={count > 0 ? coaches.includes(b.who) : b.who === side} data-good={b.isGood} style={{ background: CORNERS[b.who].color }}>
          {b.words}
        </p>
      ))}
      {!isPhone && moment?.phase !== 'over' && hud.bubbles.filter((b) => b.of === 'announcer').map((b) => <p key={b.id} ref={callRef} className="corner-call">{b.words}</p>)}
      {isFighting && moment.pace < 0.9 && <div className="corner-hush" />}
      {isFighting && !isMenuOpen && coaches.map((who) => <Pads key={who} who={who} count={count} hud={hud} game={gameRef} />)}
    </div>
  );
}

/** One key for each button. Two coaches at one keyboard share it: the second one has the number keys. */
function useKeys(game: RefObject<Game | null>, coaches: number[], isMenuOpen: boolean, isWaiting: boolean) {
  useEffect(() => {
    if (isMenuOpen || coaches.length === 0) return;
    const press = (e: KeyboardEvent) => {
      const isTyping = e.target instanceof HTMLElement && e.target.closest('input, textarea, [contenteditable="true"]');
      if (e.repeat || e.ctrlKey || e.metaKey || e.altKey || isTyping) return;
      const at = PADS.findIndex((p) => p.key === e.key.toUpperCase());
      const digit = coaches.length > 1 && /^\d$/.test(e.key) ? (Number(e.key) + 9) % 10 : -1;
      const pad = PADS[at >= 0 ? at : digit];
      if (pad) game.current?.shout(at >= 0 ? coaches[0] : coaches[1], pad.command === 'wait' && isWaiting ? 'now' : pad.command);
    };
    window.addEventListener('keydown', press);
    return () => window.removeEventListener('keydown', press);
  }, [game, coaches, isMenuOpen, isWaiting]);
}

function Pads({ who, count, hud, game }: { who: number; count: number; hud: Hud; game: RefObject<Game | null> }) {
  return (
    <div className="corner-pads" data-who={count > 1 ? who : undefined} role="group" aria-label="Quick shouts">
      {PADS.map(({ command, label, key }, i) => {
        const isNow = command === 'wait' && hud.isWaiting;
        return (
          <button
            key={command}
            type="button"
            className="corner-pad"
            data-hint={count === 1 && hud.hint === command}
            data-now={isNow}
            data-half={i % 5 < 5 && i < 5 ? 'save' : 'strike'}
            style={count > 1 ? { color: CORNERS[who].dark } : undefined}
            onPointerDown={(e) => {
              e.preventDefault();
              game.current?.shout(who, isNow ? 'now' : command);
            }}
            onKeyDown={(e) => (e.key === 'Enter' || e.key === ' ') && !e.repeat && game.current?.shout(who, isNow ? 'now' : command)}
          >
            {isNow ? 'NOW!' : label}
            <kbd>{count > 1 && who === 1 ? (i + 1) % 10 : key}</kbd>
          </button>
        );
      })}
    </div>
  );
}

function Board({ hud, corners, side }: { hud: Hud; corners: CornerInfo[]; side: number }) {
  const moment = hud.moment!;
  const isFight = moment.phase === 'fight';
  // The own corner is always on the left
  return (
    <div className="corner-board">
      {[side, 1 - side].map((who, at) => {
        const f = moment.fighters[who];
        const { name, coach } = corners[who];
        return (
          <div key={who} className="corner-plate" data-right={at === 1} style={{ ['--own' as string]: CORNERS[who].color }}>
            <p className="corner-name">
              {name}
              <span aria-label={`${moment.rounds[who]} rounds won`}>
                {[0, 1].map((i) => (
                  <i key={i} data-won={moment.rounds[who] > i} />
                ))}
              </span>
            </p>
            <div className="corner-bar" data-low={f.balance < 30} role="meter" aria-label={`Balance of ${name}`} aria-valuenow={Math.round(f.balance)} aria-valuemin={0} aria-valuemax={100}>
              <i style={{ transform: `scaleX(${f.balance / 100})` }} />
              <b style={{ transform: `scaleX(${1 - f.ceiling / 100})` }} />
            </div>
            <div className="corner-breath" role="meter" aria-label={`Breath of ${name}`} aria-valuenow={Math.round(f.breath)} aria-valuemin={0} aria-valuemax={100}>
              <i style={{ transform: `scaleX(${f.breath / 100})` }} />
            </div>
            {coach && <p className="corner-coach">{coach}</p>}
          </div>
        );
      })}
      <p className="corner-clock" data-late={isFight && moment.left < 10}>
        {isFight || moment.phase === 'corner' ? Math.ceil(moment.left) : ''}
        <small>{moment.phase === 'over' ? '' : `Round ${moment.round}`}</small>
      </p>
    </div>
  );
}

export function createRingResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'cornerman-ring' ? RingNode : undefined);
}
