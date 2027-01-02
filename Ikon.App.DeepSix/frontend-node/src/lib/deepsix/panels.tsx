import { type PointerEvent as ReactPointerEvent, useRef } from 'react';
import type { Hud } from './game';
import { Breaker, Gauge, Hold, Lever, Pump, Tap, Telegraph, Tiller, Wheel } from './controls';
import { bearingTo, type ControlName, KINDS, LEGS, type Moment, SPACES, STATION_COLORS, turn } from './state';

interface PanelProps {
  /** A hand moves a control. */
  move: (control: ControlName, value: number) => void;
  /** Something heavy falls into a notch. */
  onNotch: () => void;
  /** Something small clicks. */
  onTick: () => void;
  hud: Hud;
  m: Moment;
  /** Somebody else has this station, so its controls are only to look at. */
  isOff: boolean;
}

const BELLS = ['Stop', 'Slow', 'Half', 'Full', 'Flank'];

/** Depth and heading: the telegraph, the depth wheel, the tiller and the ballast. */
export function HelmPanel({ move, onNotch, onTick, hud, m, isOff }: PanelProps) {
  const { levers } = hud;
  const course = m.waypointKnown > 0 && LEGS[m.legKind] !== 'snorkel' && LEGS[m.legKind] !== 'surface' ? bearingTo(m.x, m.y, m.legX, m.legY) : null;
  return (
    <div className="six-panel" data-station="helm">
      <div className="six-row">
        <Gauge label="Depth" value={m.depth} max={320} red={m.safeDepth} band={m.depthMax > 0 ? [m.depthMin, m.depthMax] : undefined} unit=" m" size={128} />
        <div className="six-compass" role="img" aria-label={`Heading ${Math.round(m.heading)}`}>
          <svg viewBox="0 0 100 100" width="128" height="128">
            <circle cx="50" cy="50" r="48" className="six-rim" />
            <circle cx="50" cy="50" r="42" className="six-face" />
            <g style={{ transform: `rotate(${-m.heading}deg)`, transformOrigin: '50px 50px' }}>
              {['N', 'E', 'S', 'W'].map((point, i) => (
                <text key={point} x="50" y="21" className="six-point" transform={`rotate(${i * 90} 50 50)`}>
                  {point}
                </text>
              ))}
              {Array.from({ length: 12 }, (_, i) => (
                <line key={i} x1="50" y1="9" x2="50" y2={i % 3 ? 12 : 13} className="six-tick" transform={`rotate(${i * 30} 50 50)`} />
              ))}
              {course !== null && <path d="M50 24 L56 36 L44 36 Z" className="six-course" transform={`rotate(${course} 50 50)`} />}
              {m.contacts.map((c) => (c.named || c.ranged > 0) && <circle key={c.id} cx="50" cy="32" r="3.2" className="six-blip" data-kind={c.named ? c.kind : -1} transform={`rotate(${c.bearing} 50 50)`} />)}
            </g>
            <path d="M50 30 L55 58 L50 54 L45 58 Z" className="six-ship" />
            <text x="50" y="80" className="six-number">
              {Math.round(m.heading)}°
            </text>
          </svg>
          <p>{course === null ? 'Heading' : Math.abs(turn(m.heading, course)) < 8 ? 'On course' : turn(m.heading, course) > 0 ? 'Turn right' : 'Turn left'}</p>
        </div>
      </div>
      <Tiller label="Rudder" value={levers.rudder} marks={['Left', 'Right']} isOff={isOff} onMove={(v) => move('rudder', v)} />
      <div className="six-row" data-tall>
        <Telegraph label="Engines" value={levers.telegraph} marks={BELLS} isOff={isOff} onMove={(v) => move('telegraph', v)} onClick={onNotch} />
        <Wheel label={levers.planes < -0.05 ? 'Diving' : levers.planes > 0.05 ? 'Rising' : 'Level'} value={-levers.planes} isOff={isOff} onMove={(v) => move('planes', -v)} onClick={onTick} marks={['Rise', 'Dive']} size={126}>
          <svg viewBox="0 0 100 100" className="six-helm">
            <circle cx="50" cy="50" r="38" />
            {Array.from({ length: 6 }, (_, i) => (
              <line key={i} x1="50" y1="12" x2="50" y2="50" transform={`rotate(${i * 60} 50 50)`} />
            ))}
            <circle cx="50" cy="50" r="10" className="six-hub" />
            <circle cx="50" cy="11" r="7" className="six-nub" />
          </svg>
        </Wheel>
        <Lever label="Ballast" value={-levers.ballast} min={-1} max={1} isSprung color="#FBF3DF" isOff={isOff} onMove={(v) => move('ballast', -v)} marks={['Blow', '', 'Flood']} />
      </div>
      <p className="six-read">
        <b>{m.speed.toFixed(1)}</b> knots <i /> <b>{m.sink > 0.05 ? '▼' : m.sink < -0.05 ? '▲' : '■'}</b> {Math.abs(m.sink).toFixed(1)} m/s
      </p>
    </div>
  );
}

/** Power: how hard the reactor runs, and who gets what it makes. */
export function EnginePanel({ move, onTick, hud, m, isOff }: PanelProps) {
  const { levers } = hud;
  const shares: [ControlName, string, number, number][] = [['motors', 'Motors', m.motorPower, 60], ['pumps', 'Pumps', m.pumpPower, 25], ['hydrophones', 'Sonar', m.sonarPower, 10], ['air', 'Air', m.airPower, 15]];
  const isTripped = m.scramLeft > 0;
  return (
    <div className="six-panel" data-station="engine">
      <div className="six-row">
        <Gauge label={isTripped ? `Tripped ${Math.ceil(m.scramLeft)} s` : 'Heat'} value={m.heat} max={110} red={85} size={156} />
        <div className="six-stack">
          <Gauge label="Battery" value={m.battery} max={100} red={15} isLowBad unit="%" size={104} />
          <p className="six-read" data-quiet={m.noise < 32}>
            Noise <b>{Math.round(m.noise)}</b>
          </p>
        </div>
      </div>
      <div className="six-power" role="img" aria-label={`The reactor makes ${Math.round(m.output)} and the boat asks for ${Math.round(m.demand)}`}>
        <i style={{ width: `${Math.min(100, m.output)}%` }} />
        <b style={{ left: `${Math.min(100, m.demand)}%` }} />
        <span>{m.demand > m.output + 1 ? (m.battery > 0 ? 'Draining the battery' : 'Not enough power') : 'Charging'}</span>
      </div>
      <div className="six-row" data-tall>
        <Lever label="Rods" value={levers.rods} color="#E2452F" isOff={isOff || isTripped} onMove={(v) => move('rods', v)} marks={['Hot', '', 'Cold']} />
        <div className="six-board">
          {shares.map(([control, label, got, most]) => (
            <Breaker key={control} label={label} value={levers[control]} lamp={got / most} isOff={isOff} onMove={(v) => move(control, v)} onClick={onTick} />
          ))}
        </div>
        <Hold label="Vent" color="#3E8FD6" isOff={isOff} onHold={(isHeld) => move('vent', isHeld ? 1 : 0)} shape="dome" />
      </div>
    </div>
  );
}

/** The trace of what the hydrophone hears, so that it can be told apart with the sound off too. */
function trace(kind: number, strength: number, time: number): string {
  const points: string[] = [];
  for (let i = 0; i <= 60; i++) {
    const x = i / 60;
    const t = time * 1.2 + x * 6;
    const wave =
      kind === 0 ? (Math.sin(t * 6.5) > 0.2 ? 0.9 : 0.1) * Math.sin(t * 40)
      : kind === 1 ? Math.sin(t * 1.3) * Math.sin(t * 0.37 + 1) * 0.9
      : kind === 2 ? (Math.sin(t * 2.1) > 0.93 ? 0.9 : 0.04) * Math.sin(t * 60)
      : kind === 3 ? Math.sin(t * 91) * Math.sin(t * 57) * 0.6
      : Math.sin(t * 13) * 0.03;
    points.push(`${(x * 200).toFixed(1)},${(20 - wave * 18 * (kind < 0 ? 1 : 0.35 + strength * 0.65)).toFixed(1)}`);
  }
  return points.join(' ');
}

/** A small picture of each kind's sound, for the button that names it. */
function glyph(kind: number): string {
  const points: string[] = [];
  for (let i = 0; i <= 30; i++) {
    const t = i / 30;
    const wave = kind === 0 ? (i % 6 < 3 ? 0.9 : 0.15) * (i % 2 ? 1 : -1) : kind === 1 ? Math.sin(t * 7) * 0.9 : kind === 2 ? (i % 10 === 5 ? 1 : i % 10 === 6 ? -1 : 0.05 * (i % 2 ? 1 : -1)) : Math.sin(i * 2.4) * Math.sin(i * 1.3) * 0.8;
    points.push(`${(t * 60).toFixed(1)},${(8 - wave * 6).toFixed(1)}`);
  }
  return points.join(' ');
}

/** How far from the middle of the scope a contact is drawn: the better it is heard, the nearer. */
const reach = (signal: number) => 41 - Math.min(1, Math.max(0, signal / 30)) * 27;

/** Ears: tap what the scope shows, listen, and say what it is. */
export function SonarPanel({ move, onTick, hud, m, isOff }: PanelProps) {
  const scopeRef = useRef<SVGSVGElement>(null);
  const heard = m.contacts[m.listened];
  const canName = heard !== undefined && !heard.named && m.sonarLock <= 0;
  const bearing = hud.levers.bearing;
  const point = (e: ReactPointerEvent, isTap: boolean) => {
    const box = scopeRef.current!.getBoundingClientRect();
    let to = ((Math.atan2(e.clientX - (box.left + box.width / 2), -(e.clientY - (box.top + box.height / 2))) * 180) / Math.PI + 360) % 360;

    // A tap near a dot means the dot
    if (isTap) {
      const near = m.contacts.filter((c) => c.signal > 0 && Math.abs(turn(to, c.bearing)) < 20).sort((a, b) => Math.abs(turn(to, a.bearing)) - Math.abs(turn(to, b.bearing)))[0];
      if (near) {
        to = near.bearing;
        onTick();
      }
    }
    move('bearing', Math.round(to));
  };
  return (
    <div className="six-panel" data-station="sonar" data-flash={hud.flash}>
      <div className="six-scopebox" data-off={isOff}>
        <svg
          ref={scopeRef}
          viewBox="0 0 100 100"
          className="six-scope"
          role="slider"
          tabIndex={0}
          aria-label="Hydrophone"
          aria-valuemin={0}
          aria-valuemax={359}
          aria-valuenow={Math.round(bearing)}
          onPointerDown={(e) => {
            if (isOff) return;
            e.currentTarget.setPointerCapture(e.pointerId);
            point(e, true);
          }}
          onPointerMove={(e) => e.currentTarget.hasPointerCapture(e.pointerId) && point(e, false)}
          onKeyDown={(e) => {
            const step = e.key === 'ArrowRight' ? 5 : e.key === 'ArrowLeft' ? -5 : 0;
            if (step && !isOff) move('bearing', (bearing + step + 360) % 360);
          }}
        >
          <circle cx="50" cy="50" r="49" className="six-rim" />
          <circle cx="50" cy="50" r="44" className="six-sea" />
          {[14, 28, 42].map((r) => (
            <circle key={r} cx="50" cy="50" r={r} className="six-ring" />
          ))}
          <path d="M50 6 V94 M6 50 H94" className="six-ring" />
          <g className="six-sweep">
            <path d="M50 50 L50 6 A44 44 0 0 0 19 19 Z" />
          </g>
          <path d="M50 50 L41 7 A44 44 0 0 1 59 7 Z" className="six-ear" transform={`rotate(${bearing} 50 50)`} />
          {m.contacts.map((c) =>
            c.signal > 0 ? (
              <g key={c.id} transform={`rotate(${c.bearing} 50 50)`}>
                <circle cx="50" cy={50 - reach(c.signal)} r={c.id === m.listened ? 4.6 : 3.6} className="six-echo" data-kind={c.named ? c.kind : -1} data-heard={c.id === m.listened} />
                {c.named && (
                  <text x="50" y={50 - reach(c.signal) + 9.5} className="six-tag" transform={`rotate(${-c.bearing} 50 ${50 - reach(c.signal) + 8})`}>
                    {KINDS[c.kind]}
                  </text>
                )}
              </g>
            ) : null,
          )}
          <path d="M50 44 L53.5 55 L50 53 L46.5 55 Z" className="six-own" transform={`rotate(${m.heading} 50 50)`} />
          <text x="50" y="5.2" className="six-north">
            N
          </text>
          <path d="M50 1 L54 8 L46 8 Z" className="six-pointer" transform={`rotate(${bearing} 50 50)`} />
        </svg>
      </div>
      <p className="six-label" data-live>
        {m.sonarLock > 0 ? `Wrong. Listen again in ${Math.ceil(m.sonarLock)} s` : heard ? (heard.named ? KINDS[heard.kind] : 'Something there. What is it?') : m.noise > 45 ? 'The boat is too loud to hear much' : 'Tap a dot to listen'}
      </p>
      <svg viewBox="0 0 200 40" className="six-trace" role="img" aria-label="What the hydrophone hears">
        <polyline points={trace(heard ? heard.kind : -1, heard ? Math.min(1, heard.signal / 25) : 0, m.time)} />
      </svg>
      <div className="six-grid">
        {KINDS.map((kind, i) => (
          <Tap key={kind} label={kind} color={STATION_COLORS[2]} isOff={isOff || !canName} onTap={() => move('name', i)}>
            <svg viewBox="0 0 60 16" className="six-glyph" aria-hidden>
              <polyline points={glyph(i)} />
            </svg>
          </Tap>
        ))}
      </div>
      <div className="six-row">
        <Tap label="Ping" color="#E2452F" isOff={isOff || m.pingLeft > 0} onTap={() => move('ping', 1)} />
        <p className="six-read" data-quiet={m.noise < 32}>
          Noise <b>{Math.round(m.noise)}</b>
        </p>
      </div>
    </div>
  );
}

/** Hands: go where it leaks or burns, patch, douse and pump. */
export function RepairsPanel({ move, onNotch, onTick, hud, m, isOff }: PanelProps) {
  const { levers } = hud;
  const goTo = Math.round(levers.goTo);
  const pumpAt = Math.round(levers.pumpAt);
  const here = m.spaces[goTo];
  const isThere = m.repairsThere > 0;
  return (
    <div className="six-panel" data-station="repairs">
      <div className="six-hull" role="group" aria-label="Where to go">
        {[3, 2, 1, 0].map((space) => {
          const s = m.spaces[space];
          return (
            <button key={space} type="button" className="six-space" data-here={goTo === space} data-leak={s.leak > 0} data-fire={s.fire > 0} disabled={isOff} onPointerDown={() => move('goTo', space)} aria-label={`Go to the ${SPACES[space]}`}>
              <i className="six-level" style={{ height: `${s.water * 100}%` }} />
              {s.fire > 0 && <em className="six-flame" />}
              {s.leak > 0 && <em className="six-drip" />}
              <span>{SPACES[space]}</span>
              <small>{s.water > 0.02 ? `${Math.round(s.water * 100)}%` : ''}</small>
            </button>
          );
        })}
        <b className="six-hand" style={{ left: `${((3 - m.repairsAt) / 4) * 100 + 12.5}%` }} />
      </div>
      <div className="six-pipes" role="radiogroup" aria-label="Pump from" data-off={isOff} data-flow={m.pumpPower > 0.5}>
        {[3, 2, 1, 0].map((space) => (
          <button
            key={space}
            type="button"
            role="radio"
            aria-checked={pumpAt === space}
            aria-label={`Pump from the ${SPACES[space]}`}
            className="six-cock"
            onPointerDown={(e) => {
              e.preventDefault();
              if (isOff || pumpAt === space) return;
              onTick();
              move('pumpAt', space);
            }}
            onKeyDown={(e) => (e.key === ' ' || e.key === 'Enter') && !isOff && move('pumpAt', space)}
          >
            <i />
          </button>
        ))}
      </div>
      <p className="six-read" data-quiet={m.pumpPower > 12 || m.spaces[pumpAt].water < 0.02}>
        Pump from the {SPACES[pumpAt]} <i /> power <b>{Math.round((m.pumpPower / 25) * 100)}%</b>
      </p>
      <div className="six-row" data-works>
        <Hold label={here?.leak > 0 ? (isThere ? 'Patch' : 'On the way') : 'No leak here'} color="#1F9D8B" isOff={isOff || !isThere || !(here?.leak > 0)} progress={m.patched} onHold={(isHeld) => move('patch', isHeld ? 1 : 0)} shape="wheel" />
        <Hold label={here?.fire > 0 ? (isThere ? 'Douse' : 'On the way') : 'No fire here'} color="#E2452F" isOff={isOff || !isThere || !(here?.fire > 0)} progress={here?.fire > 0 ? 1 - here.fire : 0} onHold={(isHeld) => move('douse', isHeld ? 1 : 0)} shape="wheel" />
        <Pump
          label="Hand pump"
          isOff={isOff}
          onStroke={() => {
            onNotch();
            move('crank', 1);
          }}
        />
      </div>
    </div>
  );
}
