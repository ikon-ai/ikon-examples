import './roundtable.css';

import { memo, useEffect, useMemo, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { Scene, type SeatInfo } from './scene';

const text = (v: unknown) => (typeof v === 'string' ? v : '');

function seatsOf(lines: string): SeatInfo[] {
  return lines
    .split('\n')
    .filter((line) => line.length > 0)
    .map((line) => {
      const [key, name, role, cloth] = line.split('|');
      return { key: key ?? '', name: name ?? '', role: role ?? '', cloth: cloth ?? '#F3E9D6' };
    });
}

/** The table from above. Everything it shows comes from the server as properties: it decides nothing. */
const TableView = memo(function TableView({ nodeId, context }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const sceneRef = useRef<Scene | null>(null);
  const beatRef = useRef<number | null>(null);
  const numberRef = useRef<number | null>(null);

  const props = node?.props ?? {};
  const stage = text(props.stage);
  const number = Number(props.number ?? 0);
  const card = text(props.card);
  const speaker = text(props.speaker);
  const to = text(props.to);
  const speaking = props.speaking === true;
  const listening = props.listening === true;
  const stancesText = text(props.stances);
  const hasStances = props.hasStances === true;
  const moveBeat = Number(props.moveBeat ?? 0);
  const mover = text(props.mover);
  const seatsText = text(props.seats);
  const samplesText = text(props.samples);
  const content = text(props.content);
  const stances = useMemo(() => stancesText.split(' ').map(Number), [stancesText]);
  const seats = useMemo(() => seatsOf(seatsText), [seatsText]);
  const samples = useMemo(() => samplesText.split('\n').filter(Boolean), [samplesText]);

  useEffect(() => {
    const scene = new Scene(canvasRef.current!);
    sceneRef.current = scene;
    let last = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const dt = Math.min(0.1, (now - last) / 1000);
      last = now;
      scene.draw(now / 1000, dt);
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, []);

  useEffect(() => {
    if (sceneRef.current) {
      sceneRef.current.heard = () => {
        const heard = context.client?.viseme?.getCurrentVisemeValues({ slot: 'table' });
        return heard ? Math.min(1, heard.mouthOpenY * 1.6) : null;
      };
    }
  }, [context]);

  useEffect(() => {
    if (sceneRef.current) {
      sceneRef.current.state = { stage, card, speaker, to, speaking, listening, stances, hasStances, seats, samples };
    }
  }, [stage, card, speaker, to, speaking, listening, stances, hasStances, seats, samples]);

  useEffect(() => {
    const before = beatRef.current;
    const sameTable = numberRef.current === number;
    beatRef.current = moveBeat;
    numberRef.current = number;
    // A page that comes in late, or a new decision, does not ring for what has been
    if (before === null || !sameTable || moveBeat <= before) return;
    sceneRef.current?.moved(mover, performance.now() / 1000);
  }, [moveBeat, mover, number]);

  return (
    <div className="roundtable">
      <canvas ref={canvasRef} role="img" aria-label={content} />
    </div>
  );
});

export function createTableResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'roundtable-table' ? TableView : undefined);
}
