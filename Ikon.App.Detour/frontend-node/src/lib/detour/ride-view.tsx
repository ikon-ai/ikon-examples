import './detour.css';

import { memo, type MouseEvent as Click, useEffect, useMemo, useRef, useState, type PointerEvent as Press } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Found, Ride, type World } from './ride';

const KEYS: Record<string, 'left' | 'right' | 'pedal' | 'brake'> = { KeyA: 'left', ArrowLeft: 'left', KeyD: 'right', ArrowRight: 'right', KeyW: 'pedal', ArrowUp: 'pedal', KeyS: 'brake', ArrowDown: 'brake' };
const FULL_TURN = 62; // how far a finger moves for a full turn, in CSS pixels
const PULL = 46; // how far down it moves to brake

const isTyping = () => {
  const at = document.activeElement;
  return at instanceof HTMLElement && (at.isContentEditable || at.tagName === 'INPUT' || at.tagName === 'TEXTAREA');
};

const RideView = memo(function RideView({ nodeId, context, className }: UiComponentRendererProps) {
  const props = useUiNode(context.store, nodeId)?.props;
  const world = useMemo<World>(
    () => ({
      me: Number(props?.me),
      placement: JSON.parse(String(props?.placement)),
      riders: JSON.parse(String(props?.riders)),
      area: JSON.parse(String(props?.area)),
      found: JSON.parse(String(props?.found)),
      quiet: props?.quiet === true,
    }),
    [props?.me, props?.placement, props?.riders, props?.area, props?.found, props?.quiet],
  );
  const run = Number(props?.run);
  const isDone = props?.isDone === true;
  const hostRef = useRef<HTMLDivElement>(null);
  const mapRef = useRef<HTMLCanvasElement>(null);
  const rideRef = useRef<Ride | null>(null);
  const worldRef = useRef(world);
  const seenRef = useRef({ run, count: world.found.length });
  const fingerRef = useRef<{ id: number; x: number; y: number } | null>(null);
  const [state, setState] = useState<'opening' | 'riding' | 'failed'>('opening');
  const [hasMoved, setHasMoved] = useState(false);
  const [street, setStreet] = useState('');
  const [banner, setBanner] = useState<{ found: Found; by: string } | null>(null);
  const { client } = context;

  useEffect(() => {
    worldRef.current = world;
    rideRef.current?.set(world);
  }, [world]);

  useEffect(() => {
    if (!hostRef.current || !mapRef.current || !client) return;
    let isGone = false;
    Ride.open(hostRef.current, mapRef.current, client, worldRef.current, setStreet)
      .then((ride) => {
        if (isGone) return ride.close();
        rideRef.current = ride;
        ride.set(worldRef.current);
        setState('riding');
      })
      .catch((e: unknown) => {
        console.error('The ride could not start', e);
        if (!isGone) setState('failed');
      });
    return () => {
      isGone = true;
      rideRef.current?.close();
      rideRef.current = null;
    };
  }, [client]);

  // The next place was found while this page was riding
  useEffect(() => {
    const seen = seenRef.current;
    seenRef.current = { run, count: world.found.length };
    const found = world.found.at(-1);
    if (seen.run !== run || world.found.length <= seen.count || !found) return;
    rideRef.current?.cheer(found, isDone);
    const by = world.riders.length > 1 ? (found.rider === world.me ? 'You' : (world.riders.find((r) => r.id === found.rider)?.name ?? '')) : '';
    if (!isDone) setBanner({ found, by });
  }, [world, run, isDone]);

  useEffect(() => {
    if (!banner) return;
    const timer = setTimeout(() => setBanner(null), 3600);
    return () => clearTimeout(timer);
  }, [banner]);

  useEffect(() => {
    const held = new Set<string>();
    const steer = () => {
      const ride = rideRef.current;
      if (!ride) return;
      ride.controls.steer = Number(held.has('right')) - Number(held.has('left'));
      ride.controls.pedal = held.has('pedal');
      ride.controls.brake = held.has('brake');
    };
    const down = (e: KeyboardEvent) => {
      if (isTyping() || e.metaKey || e.ctrlKey || e.altKey) return;
      const ride = rideRef.current;
      const isOnButton = document.activeElement instanceof HTMLButtonElement && document.activeElement.matches(':focus-visible');
      if (KEYS[e.code]) held.add(KEYS[e.code]);
      else if (e.code === 'Space' && !isOnButton) {
        if (!e.repeat && ride) ride.controls.hop = true;
      } else if (e.code === 'KeyB' && !e.repeat) ride?.ring();
      else return;
      e.preventDefault();
      begin();
      steer();
    };
    const up = (e: KeyboardEvent) => {
      if (!KEYS[e.code]) return;
      held.delete(KEYS[e.code]);
      steer();
    };
    const drop = () => {
      held.clear();
      steer();
    };
    const wake = () => rideRef.current?.sounds.wake();
    const hide = () => rideRef.current?.sounds.quiet(worldRef.current.quiet);
    addEventListener('keydown', down);
    addEventListener('keyup', up);
    addEventListener('blur', drop);
    addEventListener('focusin', drop);
    // A finger counts as a touch only when it lifts
    addEventListener('pointerdown', wake);
    addEventListener('pointerup', wake);
    document.addEventListener('visibilitychange', hide);
    return () => {
      removeEventListener('keydown', down);
      removeEventListener('keyup', up);
      removeEventListener('blur', drop);
      removeEventListener('focusin', drop);
      removeEventListener('pointerdown', wake);
      removeEventListener('pointerup', wake);
      document.removeEventListener('visibilitychange', hide);
    };
  }, []);

  const begin = () => {
    const ride = rideRef.current;
    if (!ride) return;
    ride.sounds.wake();
    ride.hasStarted = true;
    setHasMoved(true);
  };

  // A finger acts when it comes down. The click that follows it has a count of presses, and one from the keyboard or a screen reader has none
  const press = (act: () => void) => ({
    onPointerDown: (e: Press<HTMLButtonElement>) => {
      e.preventDefault();
      act();
    },
    onClick: (e: Click<HTMLButtonElement>) => {
      if (e.detail === 0) act();
    },
  });
  const hop = () => {
    begin();
    if (rideRef.current) rideRef.current.controls.hop = true;
  };

  const onDown = (e: Press<HTMLDivElement>) => {
    if (fingerRef.current || !rideRef.current) return;
    if (isTyping()) (document.activeElement as HTMLElement).blur();
    e.currentTarget.setPointerCapture(e.pointerId);
    fingerRef.current = { id: e.pointerId, x: e.clientX, y: e.clientY };
    rideRef.current.controls.pedal = true;
    begin();
  };
  const onMove = (e: Press<HTMLDivElement>) => {
    const f = fingerRef.current;
    const ride = rideRef.current;
    if (!ride || f?.id !== e.pointerId) return;
    const dx = Math.max(-FULL_TURN, Math.min(FULL_TURN, e.clientX - f.x)) / FULL_TURN;
    // A small move steers a little, and the finger never has to come back further than it went
    f.x = Math.max(e.clientX - FULL_TURN, Math.min(e.clientX + FULL_TURN, f.x));
    f.y = Math.min(f.y, e.clientY);
    ride.controls.steer = Math.sign(dx) * Math.abs(dx) ** 1.3;
    ride.controls.brake = e.clientY - f.y > PULL;
    ride.controls.pedal = !ride.controls.brake;
  };
  const onUp = (e: Press<HTMLDivElement>) => {
    if (fingerRef.current?.id !== e.pointerId) return;
    fingerRef.current = null;
    if (rideRef.current) Object.assign(rideRef.current.controls, { steer: 0, pedal: false, brake: false });
  };

  return (
    <div className={`detour ${className ?? ''}`} data-state={state}>
      <div ref={hostRef} className="detour-ride" role="application" aria-label={String(props?.content ?? '')} onPointerDown={onDown} onPointerMove={onMove} onPointerUp={onUp} onPointerCancel={onUp} />
      {state === 'failed' && (
        <p className="detour-failed">
          The city did not open.
          <button type="button" onClick={() => location.reload()}>Try again</button>
        </p>
      )}
      {banner && (
        <div key={`${run}-${banner.found.name}`} className="detour-found" role="status">
          <strong>{banner.found.name}</strong>
          {banner.by && <span>{banner.by}</span>}
        </div>
      )}
      <div className="detour-map" aria-hidden="true">
        <canvas ref={mapRef} />
        {street && <span key={street}>{street}</span>}
      </div>
      {state === 'riding' && !hasMoved && (
        <p className="detour-keys">
          <span className="detour-keyboard"><kbd>A</kbd><kbd>D</kbd> steer <kbd>W</kbd> pedal <kbd>Space</kbd> hop <kbd>B</kbd> bell</span>
          <span className="detour-touch">Hold to pedal, slide to steer</span>
        </p>
      )}
      <div className="detour-hands">
        <button type="button" aria-label="Bell" {...press(() => rideRef.current?.ring())}>
          <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 16a8 8 0 0 1 16 0zM2.5 18.5h19M12 8V5M9.5 5h5" /></svg>
        </button>
        <button type="button" className="detour-hop" {...press(hop)}>
          Hop
        </button>
      </div>
    </div>
  );
});

export function createRideResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'city-ride' ? RideView : undefined);
}
