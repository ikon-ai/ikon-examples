import { memo, useEffect, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import type { AppMessaging } from '@ikonai/sdk';
import {
  CAR_LENGTH,
  CAR_WIDTH,
  CommandMessage,
  FrameBuffer,
  INTERSECTION_HALF,
  LANE_OFFSET,
  SnapshotMessage,
  axisPosition,
  decodeFrame,
  marginFor,
  messagingFor,
  roadScaleFor,
  spacingFor,
  type Frame,
} from './gridlock-stream';

const KIND_LENGTH = [1, 1.55, 0.85, 1];
const BLOCK = '#e3dccf';
const ROAD = '#fbf9f5';
const LANE = '#d8cfc1';
const GREEN = '#2f9e6b';
const RED = '#d9503f';
const LONG_QUEUE = 12;
const AMBER = '#e6a02c';

const GridlockCityRenderer = memo(function GridlockCityRenderer({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const client = context.client;
  const interactive = node?.props?.['interactive'] === true;

  const containerRef = useRef<HTMLDivElement | null>(null);
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const sizeRef = useRef({ w: 0, h: 0 });
  const bufferRef = useRef(new FrameBuffer());
  const messagingRef = useRef<AppMessaging | null>(null);
  const interactiveRef = useRef(interactive);
  interactiveRef.current = interactive;

  useEffect(() => {
    if (!client) {
      return;
    }

    const messaging = messagingFor(client);
    messagingRef.current = messaging;
    const subscription = messaging.on(SnapshotMessage, (snapshot) => {
      bufferRef.current.push(decodeFrame(snapshot));
    });

    return () => {
      subscription.close();
      messagingRef.current = null;
    };
  }, [client]);

  useEffect(() => {
    const container = containerRef.current;
    const canvas = canvasRef.current;

    if (!container || !canvas) {
      return;
    }

    const resize = () => {
      const rect = container.getBoundingClientRect();
      const dpr = window.devicePixelRatio || 1;
      sizeRef.current = { w: rect.width, h: rect.height };
      canvas.width = Math.max(1, Math.round(rect.width * dpr));
      canvas.height = Math.max(1, Math.round(rect.height * dpr));
      const ctx = canvas.getContext('2d');

      if (ctx) {
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      }
    };

    resize();
    const observer = new ResizeObserver(resize);
    observer.observe(container);
    return () => observer.disconnect();
  }, []);

  useEffect(() => {
    let raf = 0;

    const frame = () => {
      render();
      raf = requestAnimationFrame(frame);
    };

    const render = () => {
      const canvas = canvasRef.current;
      const ctx = canvas?.getContext('2d');

      if (!canvas || !ctx) {
        return;
      }

      const { w, h } = sizeRef.current;
      ctx.clearRect(0, 0, w, h);

      const sample = bufferRef.current.sample();

      if (!sample) {
        return;
      }

      const { from, to, alpha, extrapolate } = sample;

      // The city is stretched to fill the canvas on both axes, because a square city would
      // leave most of a tall screen empty.
      drawCity(ctx, to, w, h);
      drawCars(ctx, from, to, alpha, extrapolate, w, h);

    };

    raf = requestAnimationFrame(frame);
    return () => cancelAnimationFrame(raf);
  }, []);

  const onPointerDown = (event: React.PointerEvent<HTMLDivElement>) => {
    const latest = bufferRef.current.latest;
    const messaging = messagingRef.current;

    if (!interactiveRef.current || !latest || !messaging) {
      return;
    }

    const rect = event.currentTarget.getBoundingClientRect();
    const x = (event.clientX - rect.left) / rect.width;
    const y = (event.clientY - rect.top) / rect.height;
    const spacing = spacingFor(latest.cols);

    let best = -1;
    let bestDistance = Number.POSITIVE_INFINITY;

    for (let row = 0; row < latest.rows; row++) {
      for (let col = 0; col < latest.cols; col++) {
        const dx = x - axisPosition(col, latest.cols);
        const dy = y - axisPosition(row, latest.cols);
        const distance = Math.hypot(dx, dy);

        if (distance < bestDistance) {
          bestDistance = distance;
          best = row * latest.cols + col;
        }
      }
    }

    if (best >= 0 && bestDistance < spacing * 0.42) {
      messaging.send(CommandMessage, { Kind: 0, Index: best });
    }
  };

  return (
    <div
      ref={containerRef}
      className={className}
      onPointerDown={onPointerDown}
      style={{
        position: 'relative',
        width: '100%',
        height: '100%',
        cursor: interactive ? 'pointer' : 'default',
        touchAction: 'manipulation',
      }}
    >
      <canvas ref={canvasRef} style={{ display: 'block', width: '100%', height: '100%' }} />
    </div>
  );
});

function drawCity(ctx: CanvasRenderingContext2D, frame: Frame, w: number, h: number): void {
  const cols = frame.cols;
  const spacing = spacingFor(cols);
  const margin = marginFor(cols);
  const road = INTERSECTION_HALF * roadScaleFor(cols) * spacing;

  // Half a street's width measured on each axis separately, because the city is
  // stretched to the canvas: a north-south street's width is an x distance and
  // an east-west street's is a y distance, and on a tall panel they differ.
  const halfX = road * w;
  const halfY = road * h;

  ctx.fillStyle = BLOCK;
  roundRect(ctx, 0, 0, w, h, 16);
  ctx.fill();

  ctx.fillStyle = ROAD;

  for (let col = 0; col < cols; col++) {
    ctx.fillRect((margin + col * spacing) * w - halfX, 0, halfX * 2, h);
  }

  for (let row = 0; row < frame.rows; row++) {
    ctx.fillRect(0, (margin + row * spacing) * h - halfY, w, halfY * 2);
  }

  ctx.strokeStyle = LANE;
  ctx.lineWidth = 1;
  ctx.setLineDash([Math.min(w, h) * 0.012, Math.min(w, h) * 0.01]);
  ctx.beginPath();

  for (let col = 0; col < cols; col++) {
    const x = (margin + col * spacing) * w;
    ctx.moveTo(x, 0);
    ctx.lineTo(x, h);
  }

  for (let row = 0; row < frame.rows; row++) {
    const y = (margin + row * spacing) * h;
    ctx.moveTo(0, y);
    ctx.lineTo(w, y);
  }

  ctx.stroke();
  ctx.setLineDash([]);

  const barX = Math.max(2, halfX * 0.3);
  const barY = Math.max(2, halfY * 0.3);

  for (let index = 0; index < frame.lights.length; index++) {
    const packed = frame.lights[index];
    const eastWest = (packed & 1) === 1;
    const allRed = (packed & 2) === 2;
    const amber = (packed & 4) === 4;
    const queue = packed >> 3;
    const row = Math.floor(index / cols);
    const col = index % cols;
    const x = (margin + col * spacing) * w;
    const y = (margin + row * spacing) * h;

    // Only a long queue glows; a few cars at a light are normal
    if (queue > LONG_QUEUE) {
      ctx.save();
      ctx.globalAlpha = Math.min(0.3, (queue - LONG_QUEUE) / 30);
      ctx.fillStyle = RED;
      ctx.beginPath();
      ctx.ellipse(x, y, halfX * 2.6, halfY * 2.6, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();
    }

    ctx.fillStyle = ROAD;
    ctx.fillRect(x - halfX, y - halfY, halfX * 2, halfY * 2);

    const going = amber ? AMBER : GREEN;
    const northSouth = allRed ? RED : eastWest ? RED : going;
    const eastWestColor = allRed ? RED : eastWest ? going : RED;

    paintBar(ctx, x - halfX, y - halfY - barY, halfX * 2, barY, northSouth);
    paintBar(ctx, x - halfX, y + halfY, halfX * 2, barY, northSouth);
    paintBar(ctx, x - halfX - barX, y - halfY, barX, halfY * 2, eastWestColor);
    paintBar(ctx, x + halfX, y - halfY, barX, halfY * 2, eastWestColor);

    if (!allRed) {
      ctx.save();
      ctx.globalAlpha = 0.16;
      ctx.fillStyle = going;

      if (eastWest) {
        ctx.fillRect(x - halfX, y - halfY * 0.2, halfX * 2, halfY * 0.4);
      } else {
        ctx.fillRect(x - halfX * 0.2, y - halfY, halfX * 0.4, halfY * 2);
      }

      ctx.restore();
    }
  }
}

function paintBar(
  ctx: CanvasRenderingContext2D,
  x: number,
  y: number,
  w: number,
  h: number,
  color: string,
): void {
  ctx.fillStyle = color;

  ctx.fillRect(x, y, w, h);
}

function drawCars(
  ctx: CanvasRenderingContext2D,
  from: Frame,
  to: Frame,
  alpha: number,
  extrapolate: number,
  w: number,
  h: number,
): void {
  const cols = to.cols;
  const spacing = spacingFor(cols);
  const margin = marginFor(cols);
  const scale = roadScaleFor(cols);

  // A car is as wide as the street it is on, so its width and its offset from
  // the centre line follow the street's axis, not a single scale.
  const laneX = LANE_OFFSET * scale * spacing * w;
  const laneY = LANE_OFFSET * scale * spacing * h;
  const widthX = CAR_WIDTH * scale * spacing * w;
  const widthY = CAR_WIDTH * scale * spacing * h;
  const sameCity = from.cols === to.cols && from.rows === to.rows;
  const topSpeed = 1.3 * 0.33 * spacing;

  for (let i = 0; i < to.cars.length; i++) {
    const car = to.cars[i];
    let s = car.s;

    if (sameCity && alpha > 0) {
      const previous = from.byId.get(to.ids[i]);

      if (previous !== undefined) {
        const was = from.cars[previous].s;

        // A car that has just wrapped past the far edge is a new car with a
        // recycled id; blending across that jump would fling it back.
        if (Math.abs(s - was) < 0.25) {
          s = was + (s - was) * alpha;
        }
      }
    } else if (extrapolate > 0) {
      s += car.dir * car.speed * topSpeed * extrapolate;
    }

    const across = margin + car.lane * spacing;
    let x: number;
    let y: number;
    let cw: number;
    let ch: number;

    if (car.axis === 1) {
      x = across * w + car.dir * laneX;
      y = s * h;
      cw = widthX;
      ch = CAR_LENGTH * spacing * h * KIND_LENGTH[car.kind];
    } else {
      x = s * w;
      y = across * h - car.dir * laneY;
      cw = CAR_LENGTH * spacing * w * KIND_LENGTH[car.kind];
      ch = widthY;
    }

    ctx.fillStyle = `hsl(${car.hue} 52% 50%)`;
    roundRect(ctx, x - cw / 2, y - ch / 2, cw, ch, Math.min(cw, ch) * 0.3);
    ctx.fill();

    if (car.speed < 0.04) {
      ctx.save();
      ctx.globalAlpha = 0.75;
      ctx.fillStyle = RED;
      const tail = Math.max(1.5, Math.min(cw, ch) * 0.3);

      if (car.axis === 1) {
        ctx.fillRect(x - cw / 2, car.dir === 1 ? y - ch / 2 : y + ch / 2 - tail, cw, tail);
      } else {
        ctx.fillRect(car.dir === 1 ? x - cw / 2 : x + cw / 2 - tail, y - ch / 2, tail, ch);
      }

      ctx.restore();
    } else if (car.speed < 0.3) {
      ctx.save();
      ctx.globalAlpha = 0.35;
      ctx.fillStyle = AMBER;
      ctx.fillRect(x - cw / 2, y - ch / 2, cw, ch);
      ctx.restore();
    }
  }
}

function roundRect(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, h: number, r: number): void {
  const radius = Math.max(0, Math.min(r, Math.min(w, h) / 2));
  ctx.beginPath();
  ctx.moveTo(x + radius, y);
  ctx.arcTo(x + w, y, x + w, y + h, radius);
  ctx.arcTo(x + w, y + h, x, y + h, radius);
  ctx.arcTo(x, y + h, x, y, radius);
  ctx.arcTo(x, y, x + w, y, radius);
  ctx.closePath();
}

export function createGridlockCityResolver(): IkonUiComponentResolver {
  return (node) => (node.type !== 'gridlock-city' ? undefined : GridlockCityRenderer);
}
