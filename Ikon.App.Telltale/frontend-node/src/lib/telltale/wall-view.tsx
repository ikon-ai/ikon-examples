import './telltale.css';

import { memo, useEffect, useMemo, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { onPage, Readings } from './store';
import { type Finding, type LineState, type Scene, type Sensor, Wall } from './wall';

const text = (v: unknown) => (typeof v === 'string' ? v : '');
const whole = (v: unknown, otherwise: number) => (typeof v === 'number' && Number.isFinite(v) ? Math.trunc(v) : otherwise);

function parsed<T>(json: string, otherwise: T): T {
  try {
    return json ? (JSON.parse(json) as T) : otherwise;
  } catch {
    // A list that can't be read is an empty list: the wall then draws its readings without marks
    return otherwise;
  }
}

/** The wall. What it marks comes from the server as properties, and the readings come beside them as messages. */
const WallNode = memo(function WallNode({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const { client } = context;
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const wallRef = useRef<Wall | null>(null);

  const sensorsText = text(props.sensors);
  const linesText = text(props.lines);
  const findingsText = text(props.findings);
  const sensors = useMemo(() => parsed<Sensor[]>(sensorsText, []), [sensorsText]);
  const lines = useMemo(() => parsed<LineState[]>(linesText, []), [linesText]);
  const findings = useMemo(() => parsed<Finding[]>(findingsText, []), [findingsText]);
  const line = whole(props.line, 0);
  const speaking = whole(props.speaking, 0);
  const litLine = whole(props.litLine, -1);
  const litGauge = whole(props.litGauge, -1);
  const scene = useMemo<Scene>(() => ({ sensors, lines, findings, line, speaking, litLine, litGauge }), [sensors, lines, findings, line, speaking, litLine, litGauge]);

  const openRef = useRef(() => {});
  openRef.current = () => context.dispatchAction(String(props.openId), 'open');

  useEffect(() => {
    if (!client) return;
    const canvas = canvasRef.current!;
    const readings = new Readings(client);
    onPage.readings = readings;
    const wall = new Wall(canvas, readings, matchMedia('(prefers-reduced-motion: reduce)').matches);
    wallRef.current = wall;
    const fit = () => wall.resize(canvas.clientWidth, canvas.clientHeight);
    const size = new ResizeObserver(fit);
    size.observe(canvas);
    window.addEventListener('resize', fit);
    fit();

    // The server sends the past once the page can hear it, and again when the page was away or the readings stopped coming
    openRef.current();
    let askedAt = performance.now();
    let last = askedAt;
    let frame = requestAnimationFrame(function tick() {
      frame = requestAnimationFrame(tick);
      const now = performance.now();
      const dt = Math.min(0.1, Math.max(0.001, (now - last) / 1000));
      last = now;
      if (readings.age > 3000 && now - askedAt > 5000 && !document.hidden) {
        askedAt = now;
        openRef.current();
      }
      wall.draw(now, dt);
    });
    const back = () => {
      if (!document.hidden && readings.age > 1500) {
        askedAt = performance.now();
        openRef.current();
      }
    };
    document.addEventListener('visibilitychange', back);

    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      window.removeEventListener('resize', fit);
      document.removeEventListener('visibilitychange', back);
      readings.close();
      if (onPage.readings === readings) onPage.readings = null;
      wallRef.current = null;
    };
  }, [client]);

  useEffect(() => {
    if (wallRef.current) wallRef.current.scene = scene;
    // The saved file names its columns as the server names its sensors
    if (onPage.readings) onPage.readings.gauges = sensors.map((sensor) => sensor.key);
  }, [client, scene, sensors]);

  return (
    <div className="tt-wall">
      <canvas ref={canvasRef} role="img" aria-label={text(props.content)} />
      <span className="tt-told">{text(props.content)}</span>
    </div>
  );
});

export function createWallResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'telltale-wall' ? WallNode : undefined);
}
