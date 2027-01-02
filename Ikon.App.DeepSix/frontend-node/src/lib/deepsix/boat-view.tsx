import './deepsix.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Game, type Hud } from './game';
import { keyDown, KEYS, keyUp } from './keys';
import { EnginePanel, HelmPanel, RepairsPanel, SonarPanel } from './panels';
import { QUALITY, Stage } from './scene/stage';
import { type ControlName, CONTROLS, LEGS, type Moment, STATION_COLORS, STATIONS } from './state';

const EMPTY: Hud = { moment: null, line: null, flash: '', levers: Object.fromEntries(CONTROLS.map((c) => [c, 0])) as Record<ControlName, number> };

/** A page this wide shows the boat beside the station. A narrower one, such as a phone, shows the station alone. */
const WIDE = 900;
const PANEL = 440;

const hasFinger = () => matchMedia('(pointer: coarse)').matches;

const BoatNode = memo(function BoatNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const { client } = context;
  const openId = String(props.openId ?? '');
  const letGoId = String(props.letGoId ?? '');
  const holdersText = String(props.holders ?? '0 0 0 0');
  const holders = useMemo(() => holdersText.split(' ').map(Number), [holdersText]);

  // The server starts the dive once the page can hear it
  const toldRef = useRef<unknown>(null);
  useEffect(() => {
    if (!client || !openId || toldRef.current === client) return;
    toldRef.current = client;
    context.dispatchAction(openId, 'open');
  }, [client, openId, context]);

  const isLettered = useLetters();
  if (!client || !isLettered) return null;
  return (
    <BoatView client={client} holders={holders} screen={String(props.screen)} mission={String(props.mission ?? '')} brief={String(props.brief ?? '')} number={Number(props.number ?? 0)} isMenuOpen={props.isMenuOpen === true}
      onLetGo={() => context.dispatchAction(letGoId, 'go')} />
  );
});

/** The name plates in the boat are first drawn when the picture is made, so the picture waits a moment for the letters to arrive. */
function useLetters() {
  const [isThere, setIsThere] = useState(false);
  useEffect(() => {
    const late = setTimeout(() => setIsThere(true), 1500);
    // If the font does not load, the plates are drawn in one of the browser's own fonts
    void Promise.allSettled([document.fonts.load('34px "Chango"')]).then(() => setIsThere(true));
    return () => clearTimeout(late);
  }, []);
  return isThere;
}

interface BoatProps {
  client: ConstructorParameters<typeof Game>[0];
  holders: number[];
  screen: string;
  mission: string;
  brief: string;
  number: number;
  isMenuOpen: boolean;
  onLetGo: () => void;
}

function BoatView({ client, holders, screen, mission, brief, number, isMenuOpen, onLetGo }: BoatProps) {
  const rootRef = useRef<HTMLDivElement>(null);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const gameRef = useRef<Game | null>(null);
  const stageRef = useRef<Stage | null>(null);
  const [hud, setHud] = useState(EMPTY);
  const [isFailed, setIsFailed] = useState(false);
  const [isWide, setIsWide] = useState(() => window.innerWidth >= WIDE);
  const [station, setStation] = useState(0);
  const isStage = screen === 'stage';
  const [isEnded, setIsEnded] = useState(false);

  // A phone shows its station alone, and the boat when the dive is over
  const hasPicture = isStage || isWide || isEnded;

  useEffect(() => {
    // A page that shows only its station draws no boat at all
    const canvas = hasPicture ? canvasRef.current : null;
    const isCalm = matchMedia('(prefers-reduced-motion: reduce)').matches;
    let stage: Stage | null = null;
    if (canvas) {
      try {
        stage = new Stage(canvas, hasFinger() ? QUALITY.light : QUALITY.full, isCalm);
      } catch (e) {
        // The stations work without the picture
        console.warn('The boat can not be drawn:', e);
        setIsFailed(true);
      }
    }
    stageRef.current = stage;
    const made = new Game(client, stage);
    made.onHud = (next) => {
      setHud(next);

      // A game that has just begun to listen knows no moment yet, and that says nothing about the dive
      if (next.moment) setIsEnded(next.moment.ending !== 'none');
    };
    made.station = stationRef.current;
    gameRef.current = made;
    const root = rootRef.current!;
    const fit = () => {
      const wide = root.clientWidth >= WIDE;
      setIsWide(wide);
      if (canvas && canvas.clientWidth > 0) stage?.resize(canvas.clientWidth, canvas.clientHeight, { right: isStage || !wide ? 0 : (PANEL + 24) / canvas.clientWidth, top: 0.08, bottom: isStage ? 0 : 0.06 });
    };
    const size = new ResizeObserver(fit);
    size.observe(root);
    fit();
    let last = performance.now();
    let frames = 0;
    let spent = 0;
    let since = last;
    let frame = requestAnimationFrame(function tick() {
      frame = requestAnimationFrame(tick);
      const now = performance.now();
      const dt = Math.min(0.1, Math.max(0.001, (now - last) / 1000));
      last = now;
      made.frame(dt);
      spent += performance.now() - now;
      frames++;
      if (now - since >= 1000) {
        root.dataset.cost = (spent / frames).toFixed(1);
        spent = 0;
        // For whoever measures: frames in the last second, and the delay of the last lever
        root.dataset.rate = String(Math.round((frames * 1000) / (now - since)));
        root.dataset.delay = made.delay.toFixed(0);
        root.dataset.seen = JSON.stringify(made.seen);
        root.dataset.told = JSON.stringify(made.told);
        frames = 0;
        since = now;
      }
    });
    const wake = () => made.sounds.wake();
    window.addEventListener('pointerdown', wake);
    window.addEventListener('keydown', wake);
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('keydown', wake);
      made.close();
      stageRef.current = null;
      gameRef.current = null;
    };
  }, [client, isStage, hasPicture]);

  useEffect(() => {
    stageRef.current?.setHolders(holders);
  }, [holders, client, isStage, hasPicture]);

  // The sounds of the station whose panel is open are played
  const stationRef = useRef(-1);
  useEffect(() => {
    stationRef.current = isStage ? -1 : station;
    if (gameRef.current) gameRef.current.station = stationRef.current;
  }, [station, isStage]);

  const move = useCallback((control: ControlName, value: number) => gameRef.current?.move(control, value), []);
  const notch = useCallback(() => gameRef.current?.sounds.clunk(), []);
  const tick = useCallback(() => gameRef.current?.sounds.click(), []);

  // The keys work the open station, for somebody alone at a computer. A key that is held is let go when the page looks away
  const canKey = !isStage && !isEnded && !isMenuOpen;
  useEffect(() => {
    if (!canKey) return;
    const held = new Set<string>();
    const isWriting = (e: KeyboardEvent) => e.target instanceof HTMLElement && (e.target.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(e.target.tagName));
    const down = (e: KeyboardEvent) => {
      const game = gameRef.current;
      if (!game?.now || isWriting(e) || e.metaKey || e.ctrlKey || e.altKey) return;
      const key = e.key.length === 1 ? e.key.toLowerCase() : e.key;
      if (key >= '1' && key <= '4') {
        setStation(Number(key) - 1);
        return;
      }
      const did = keyDown(stationRef.current, key, e.repeat, game.now, (control) => game.lever(control), move);
      if (!did) return;

      // The key is the station's, whichever control was touched last and so has the focus
      e.preventDefault();
      e.stopPropagation();
      if (did === 'held') held.add(key);
      else if (!e.repeat) game.sounds.click();
    };
    const letGo = (key: string) => {
      if (held.delete(key)) keyUp(stationRef.current, key, move);
    };
    const up = (e: KeyboardEvent) => letGo(e.key.length === 1 ? e.key.toLowerCase() : e.key);
    const away = () => [...held].forEach(letGo);
    window.addEventListener('keydown', down, true);
    window.addEventListener('keyup', up);
    window.addEventListener('blur', away);
    return () => {
      away();
      window.removeEventListener('keydown', down, true);
      window.removeEventListener('keyup', up);
      window.removeEventListener('blur', away);
    };
  }, [canKey, move, station]);

  const m = hud.moment;
  const isOver = isEnded;
  const mine = holders.filter((h) => h === 1).length;
  return (
    <div ref={rootRef} className="six" data-screen={screen} data-wide={isWide} data-over={isOver} data-ending={m?.ending} data-up={hasPicture && m !== null && m.depth < 2.5 && m.storm < 0.1}>
      <canvas ref={canvasRef} className="six-canvas" data-shown={hasPicture} role="img" aria-label="The submarine, cut open, with its crew at four stations" />
      {isFailed && hasPicture && <p className="six-broken">This browser can't draw the boat. The stations still work.</p>}
      {m && <Top m={m} mission={mission} brief={brief} number={number} hud={hud} />}
      {m && !isStage && !isOver && (
        <div className="six-station" style={{ ['--own' as string]: STATION_COLORS[station] }}>
          <div className="six-tabs" role="tablist" aria-label="Stations">
            {STATIONS.map((name, i) => (
              <button key={name} type="button" role="tab" aria-selected={station === i} className="six-tab" data-holder={holders[i]} style={{ ['--own' as string]: STATION_COLORS[i] }} onPointerDown={() => setStation(i)} onClick={() => setStation(i)}>
                {name}
                <small>{holders[i] === 1 ? 'You' : holders[i] === 2 ? 'Taken' : 'Computer'}</small>
              </button>
            ))}
          </div>
          <div className="six-plate" data-holder={holders[station]}>
            {station === 0 && <HelmPanel move={move} onNotch={notch} onTick={tick} hud={hud} m={m} isOff={holders[0] === 2} />}
            {station === 1 && <EnginePanel move={move} onNotch={notch} onTick={tick} hud={hud} m={m} isOff={holders[1] === 2} />}
            {station === 2 && <SonarPanel move={move} onNotch={notch} onTick={tick} hud={hud} m={m} isOff={holders[2] === 2} />}
            {station === 3 && <RepairsPanel move={move} onNotch={notch} onTick={tick} hud={hud} m={m} isOff={holders[3] === 2} />}
            <p className="six-keys" aria-hidden>
              {KEYS[station].map(([keys, does]) => (
                <span key={does}>
                  {keys.map((k) => (
                    <kbd key={k}>{k}</kbd>
                  ))}
                  {does}
                </span>
              ))}
            </p>
            <p className="six-who">
              {holders[station] === 1 ? (
                <button type="button" onClick={onLetGo}>
                  {mine > 1 ? 'Give my stations to the computer' : 'Give this station to the computer'}
                </button>
              ) : holders[station] === 2 ? (
                'Somebody else has this station'
              ) : (
                'The computer has this station. Touch a control to take over'
              )}
            </p>
          </div>
        </div>
      )}
    </div>
  );
}

/** Dive.Feel.Overtime in Rules/Dive.cs: the dive is called off this many seconds after the mission's time. */
const OVERTIME = 180;

function goal(m: Moment): string {
  // In the last minute the clock is what matters
  const left = m.par + OVERTIME - m.time;
  if (left < 60) return `Out of time in ${Math.max(0, Math.ceil(left))} s`;
  const far = Math.round(Math.hypot(m.legX - m.x, m.legY - m.y) / 10) * 10;
  switch (LEGS[m.legKind]) {
    case 'transit':
      return `Next point ${far} m`;
    case 'hold':
      return m.waypointKnown > 0 ? (m.held > 0 ? `Hold by the wreck ${Math.ceil(m.legSeconds - m.held)} s` : `Wreck ${far} m`) : 'Find the wreck';
    case 'snorkel':
      return m.depth < 3 ? `Charging ${Math.ceil(m.legSeconds - m.held)} s` : 'Surface to charge';
    default:
      return 'Surface';
  }
}

function Top({ m, mission, brief, number, hud }: { m: Moment; mission: string; brief: string; number: number; hud: Hud }) {
  const bars: [string, number, boolean][] = [['Hull', m.integrity, m.depth > m.safeDepth - 10], ['Air', (m.air - 10) / 11, m.air < 17.5], ['Battery', m.battery / 100, m.battery < 15]];
  return (
    <>
      <div className="six-top">
        <p className="six-depth">
          {Math.round(m.depth)}
          <small>m</small>
        </p>
        <div className="six-facts">
          <p className="six-mission">{mission}</p>
          <p className="six-goal">{goal(m)}</p>
          <div className="six-bars">
            {bars.map(([label, share, isBad]) => (
              <span key={label} data-bad={isBad} role="meter" aria-label={label} aria-valuenow={Math.round(share * 100)} aria-valuemin={0} aria-valuemax={100}>
                <i style={{ transform: `scaleX(${Math.min(1, Math.max(0, share))})` }} />
                {label}
              </span>
            ))}
          </div>
        </div>
        {m.suspicion > 0.05 && (
          <p className="six-heard" data-hunted={m.hunted > 0}>
            {m.hunted > 0 ? 'Hunted' : 'Listening'}
            <i style={{ transform: `scaleX(${Math.min(1, m.suspicion)})` }} />
          </p>
        )}
      </div>
      {m.time < 7 && m.ending === 'none' && (
        <p key={`brief${number}`} className="six-brief">
          {brief}
        </p>
      )}
      {hud.line && (
        <p key={`line${hud.line.id}`} className="six-line" style={{ ['--own' as string]: STATION_COLORS[hud.line.station] ?? '#FBF3DF' }}>
          <b>Captain</b>
          {hud.line.words}
        </p>
      )}
    </>
  );
}

export function createBoatResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'deepsix-boat' ? BoatNode : undefined);
}
