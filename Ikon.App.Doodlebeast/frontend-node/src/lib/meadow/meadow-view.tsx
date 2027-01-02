import './meadow.css';

import { memo, useEffect, useMemo, useRef } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Mood, type Puppet, build, draw, poseOf } from './puppet';
import { type Beast, type Move, type Scene, type World } from './types';
import { babble, pop, rustle, wake } from './voice';
import { INK, drawBerry, layoutOf, paintBush, paintCloud, paintPage, paintWorld, place } from './world';

const text = (value: unknown) => (typeof value === 'string' ? value : '');

function useJson<T>(json: string): T | null {
  return useMemo(() => {
    try {
      return json ? (JSON.parse(json) as T) : null;
    } catch {
      return null;
    }
  }, [json]);
}

/** What the loop reads each frame. The page's props are copied here, so a changed prop never restarts the loop. */
interface Live {
  beasts: Beast[];
  scene: Scene | null;
  world: World;
  chosen: string;
  making: string;
  cut: string;
  touch: (id: string) => void;
}

/** What a screen remembers of a creature between frames. */
interface Seen {
  /** 1 when it looks right, -1 when left, and in between while it turns like a sheet of paper. */
  turn: number;
  wants: number;
  poked: number;
  x: number;
  y: number;
}

interface Hit {
  id: string;
  l: number;
  t: number;
  r: number;
  b: number;
}

const EMPTY_WORLD: World = { hides: [], sheet: [0.5, 0.8], arriveTime: 3.4 };
const FONT = '"Patrick Hand", "Comic Sans MS", cursive';

/** Thirty of whatever is there, for measuring how fast a full meadow is drawn: add ?stress=30 to the address. */
const STRESS = Number(new URLSearchParams(window.location.search).get('stress')) || 0;

declare global {
  interface Window {
    /** For whoever measures or drives the page from outside: how fast it draws, and where each creature is on the canvas. */
    doodlebeast?: { fps: number; drawn: number; where: [string, number, number][] };
  }
}

function wrap(ctx: CanvasRenderingContext2D, words: string, widest: number): string[] {
  const lines: string[] = [];
  let line = '';
  for (const word of words.split(' ')) {
    const longer = line ? `${line} ${word}` : word;
    if (line && ctx.measureText(longer).width > widest) {
      lines.push(line);
      line = word;
    } else {
      line = longer;
    }
  }
  if (line) lines.push(line);
  return lines.slice(0, 4);
}

/** A scrap of paper with a line on it, over a creature's head. */
function bubble(ctx: CanvasRenderingContext2D, words: string, x: number, y: number, grown: number, widest: number): void {
  ctx.save();
  ctx.font = `20px ${FONT}`;
  const lines = wrap(ctx, words, widest);
  const w = Math.max(...lines.map((line) => ctx.measureText(line).width)) + 26;
  const h = lines.length * 23 + 16;
  const left = Math.max(8, Math.min(ctx.canvas.clientWidth - w - 8, x - w / 2));
  ctx.translate(left + w / 2, y);
  ctx.scale(grown, grown);
  ctx.rotate(-0.03);
  ctx.shadowColor = 'rgba(60, 50, 30, 0.3)';
  ctx.shadowBlur = 8;
  ctx.shadowOffsetY = 3;
  ctx.fillStyle = '#FFFFFF';
  ctx.beginPath();
  ctx.roundRect(-w / 2, -h - 12, w, h, 9);
  ctx.fill();
  ctx.shadowColor = 'transparent';
  const tail = Math.max(-w / 2 + 14, Math.min(w / 2 - 14, x - (left + w / 2)));
  ctx.beginPath();
  ctx.moveTo(tail - 8, -13);
  ctx.lineTo(tail, 0);
  ctx.lineTo(tail + 8, -13);
  ctx.fill();
  ctx.strokeStyle = INK;
  ctx.lineWidth = 1.6;
  ctx.lineJoin = 'round';
  ctx.beginPath();
  ctx.roundRect(-w / 2, -h - 12, w, h, 9);
  ctx.stroke();
  ctx.fillStyle = '#FFFFFF';
  ctx.fillRect(tail - 7, -14, 14, 3);
  ctx.beginPath();
  ctx.moveTo(tail - 8, -12.5);
  ctx.lineTo(tail, 0);
  ctx.lineTo(tail + 8, -12.5);
  ctx.stroke();
  ctx.fillStyle = INK;
  ctx.textAlign = 'center';
  ctx.textBaseline = 'middle';
  lines.forEach((line, i) => ctx.fillText(line, 0, -h - 12 + 8 + 11.5 + i * 23));
  ctx.restore();
}

/** A ring of pencil around the feet of the creature whose card is open. */
function ring(ctx: CanvasRenderingContext2D, x: number, y: number, r: number, time: number): void {
  ctx.save();
  ctx.strokeStyle = INK;
  ctx.lineWidth = 2.2;
  ctx.lineCap = 'round';
  ctx.setLineDash([9, 7]);
  ctx.lineDashOffset = -time * 14;
  ctx.beginPath();
  ctx.ellipse(x, y, r, r * 0.3, 0, 0, Math.PI * 2);
  ctx.stroke();
  ctx.restore();
}

/** One creature walking back and forth by itself, for the page that shows only it. */
function alone(beast: Beast, last: Move | undefined, now: number): Move {
  const flies = beast.gait === 'Fly' ? 0.45 : 0;
  if (!last) return { id: beast.id, doing: 'Wander', from: [0.5, 0.62, flies], to: [0.72, 0.62, flies], start: now, end: now + 3, with: null };
  if (last.doing === 'Wander') return { ...last, doing: 'Rest', from: last.to, start: now, end: now + 1.6 };
  const to = last.to[0] > 0.5 ? 0.26 : 0.74;
  return { id: beast.id, doing: 'Wander', from: last.to, to: [to, 0.62, flies], start: now, end: now + 5.2, with: null };
}

const MeadowView = memo(function MeadowView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const beasts = useJson<Beast[]>(text(props['beasts']));
  const scene = useJson<Scene>(text(props['scene']));
  const world = useJson<World>(text(props['world']));
  const onTouchId = text(props['onTouchId']);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const liveRef = useRef<Live>({ beasts: [], scene: null, world: EMPTY_WORLD, chosen: '', making: '', cut: '', touch: () => undefined });

  // The creature that a link brought was let in when the page joined. Left in the address, it would come back with every reload after it was sent home
  useEffect(() => {
    const url = new URL(window.location.href);
    if (!url.searchParams.has('bring')) return;
    url.searchParams.delete('bring');
    window.history.replaceState(window.history.state, '', url);
  }, []);

  // The loop reads what the page was last told, without starting again for each change
  useEffect(() => {
    liveRef.current = {
      beasts: beasts ?? [],
      scene,
      world: world ?? EMPTY_WORLD,
      chosen: text(props['chosen']),
      making: text(props['making']),
      cut: text(props['cut']),
      touch: (id) => {
        if (onTouchId) context.dispatchAction(onTouchId, id);
      },
    };
  });

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const ctx = canvas.getContext('2d')!;
    const puppets = new Map<string, Puppet | null>();
    const failedAt = new Map<string, number>();
    const seen = new Map<string, Seen>();
    const pages = new Map<string, number>();
    const spoken = new Set<string>();
    const local = new Map<string, Move>();
    let [layout, ratio] = [layoutOf(1, 1), 1];
    let ground: HTMLCanvasElement | null = null;
    let [bush, cloud, page] = [null as HTMLCanvasElement | null, [] as HTMLCanvasElement[], null as HTMLCanvasElement | null];
    let hits: Hit[] = [];
    let [offset, sceneSeen] = [-Infinity, null as Scene | null];
    let [cut, cutUrl] = [null as HTMLImageElement | null, ''];
    let [frames, since, frame] = [0, performance.now(), 0];
    let wasMaking = false;

    const resize = () => {
      const [w, h] = [canvas.clientWidth, canvas.clientHeight];
      if (w < 2 || h < 2) return;
      ratio = Math.min(window.devicePixelRatio || 1, 2);
      canvas.width = Math.round(w * ratio);
      canvas.height = Math.round(h * ratio);
      layout = layoutOf(w, h);
      ground = paintWorld(layout, ratio);
      bush = paintBush(layout.size, ratio, 3);
      cloud = [paintCloud(layout.size * 0.62, ratio, 1), paintCloud(layout.size * 0.46, ratio, 2), paintCloud(layout.size * 0.74, ratio, 4)];
      page = paintPage(layout.size, ratio);
    };
    const watch = new ResizeObserver(resize);
    watch.observe(canvas);
    resize();

    const puppetOf = (beast: Beast): Puppet | null => {
      const old = puppets.get(beast.id);
      if (old !== undefined) return old?.beast === beast || old === null ? old : rebuilt(beast, old);
      // A picture that couldn't be loaded is asked for again after a few seconds, and not with every frame
      if (performance.now() - (failedAt.get(beast.id) ?? -Infinity) < 3000) return null;
      puppets.set(beast.id, null);
      const load = (url: string) => {
        const picture = new Image();
        picture.src = url;
        return picture.decode().then(() => picture);
      };
      Promise.all([load(beast.url), beast.partsUrl && beast.limbs.length > 0 ? load(beast.partsUrl) : null]).then(
        ([picture, sheet]) => puppets.set(beast.id, build(beast, picture, sheet)),
        () => {
          failedAt.set(beast.id, performance.now());
          puppets.delete(beast.id);
        },
      );
      return null;
    };
    const rebuilt = (beast: Beast, old: Puppet): Puppet => {
      // A new name is the same picture and the same pins
      const puppet = { ...old, beast };
      puppets.set(beast.id, puppet);
      return puppet;
    };

    const image = (drawn: HTMLCanvasElement | null, x: number, y: number, footX = 0.5, footY = 1, alpha = 1) => {
      if (!drawn) return;
      const [w, h] = [drawn.width / ratio, drawn.height / ratio];
      ctx.globalAlpha = alpha;
      ctx.drawImage(drawn, x - w * footX, y - h * footY, w, h);
      ctx.globalAlpha = 1;
    };

    const tick = () => {
      frame = requestAnimationFrame(tick);
      const { beasts: all, scene: told, world: spots, chosen, making, cut: cutNow } = liveRef.current;
      const clock = performance.now() / 1000;

      // The server's clock is ahead of this one by a fixed amount, which the fastest message shows best
      if (told && told !== sceneSeen) {
        sceneSeen = told;
        offset = Math.max(offset, told.now - clock);
      }

      const now = told ? clock + offset : clock;
      const moves = new Map<string, Move>();

      if (told) {
        for (const move of told.moves) moves.set(move.id, move);
      } else {
        for (const beast of all) {
          const last = local.get(beast.id);
          if (!last || last.end <= now) local.set(beast.id, alone(beast, last, now));
          moves.set(beast.id, local.get(beast.id)!);
        }
      }

      ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
      if (ground) ctx.drawImage(ground, 0, 0, layout.w, layout.h);
      // Clouds are slid along the sky's sheet, and never off it
      const skyEnd = layout.horizon - layout.size * 0.15;
      ctx.save();
      ctx.beginPath();
      ctx.rect(layout.w * 0.02, 0, layout.w * 0.96, skyEnd);
      ctx.clip();
      cloud.forEach((sprite, i) => {
        const wide = sprite.width / ratio;
        const x = ((layout.w * (0.12 + i * 0.36) + clock * (4 + i * 2)) % (layout.w + wide)) - wide * 0.5;
        image(sprite, x, skyEnd * (0.46 + (i % 2) * 0.3), 0.5, 1);
      });
      ctx.restore();

      // Everything that stands on the ground, from the back of the meadow to the front
      const things: { y: number; paint: () => void }[] = [];
      for (const [hx, hy] of spots.hides) {
        const at = place(layout, hx, hy);
        const [bw, bh] = [(bush!.width / ratio) * at.scale, (bush!.height / ratio) * at.scale];
        things.push({ y: at.y + 1, paint: () => ctx.drawImage(bush!, at.x - bw / 2, at.y + 30 * at.scale - bh, bw, bh) });
      }

      const sheetAt = place(layout, spots.sheet[0], spots.sheet[1]);
      const isMaking = making !== '';
      if (isMaking && !wasMaking) rustle();
      wasMaking = isMaking;

      if (cutNow !== cutUrl) {
        cutUrl = cutNow;
        cut = null;
        if (cutNow) {
          const loading = new Image();
          loading.src = cutNow;
          loading.decode().then(
            () => (cut = cutUrl === cutNow ? loading : cut),
            () => undefined,
          );
        }
      }

      for (const [id, until] of pages) {
        if (until < now) pages.delete(id);
      }

      const pageAlpha = Math.max(isMaking ? 1 : 0, ...[...pages.values()].map((until) => Math.min(1, until - now)));
      if (pageAlpha > 0) {
        things.push({
          y: sheetAt.y - 2,
          paint: () => {
            image(page, sheetAt.x, sheetAt.y + 26, 0.5, 1, pageAlpha);
            if (isMaking && cut) {
              // The drawing lies on its sheet while it is looked at, and a pencil goes round it
              const size = (layout.size * 0.9) / Math.max(cut.naturalWidth, cut.naturalHeight);
              ctx.save();
              ctx.translate(sheetAt.x, sheetAt.y - layout.size * 0.14);
              ctx.scale(1, 0.34);
              ctx.rotate(Math.sin(clock * 7) * 0.03);
              ctx.drawImage(cut, (-cut.naturalWidth * size) / 2, (-cut.naturalHeight * size) / 2, cut.naturalWidth * size, cut.naturalHeight * size);
              ctx.restore();
            }
            if (isMaking) {
              const [px, py] = [sheetAt.x + Math.cos(clock * 5) * layout.size * 0.5, sheetAt.y - layout.size * 0.16 + Math.sin(clock * 5) * layout.size * 0.13];
              ctx.save();
              ctx.translate(px, py);
              ctx.rotate(-0.7 + Math.sin(clock * 10) * 0.1);
              ctx.fillStyle = '#F6C445';
              ctx.fillRect(-4, -46, 8, 38);
              ctx.fillStyle = '#E9B9A0';
              ctx.beginPath();
              ctx.moveTo(-4, -8);
              ctx.lineTo(4, -8);
              ctx.lineTo(0, 0);
              ctx.fill();
              ctx.fillStyle = '#E8452C';
              ctx.fillRect(-4, -52, 8, 6);
              ctx.restore();
            }
          },
        });
      }

      const drawn: Hit[] = [];

      // The more live here, the smaller each is drawn, so that thirty still have room. One alone on its page is drawn large
      const room = told ? Math.max(0.62, Math.min(1.2, 1.3 - all.length * 0.03)) : 1.3;
      const talking = new Map<string, string>();
      for (const said of told?.said ?? []) {
        if (said.at <= now && said.until > now) talking.set(said.id, said.text);
      }

      const list = STRESS > 0 && all.length > 0 ? Array.from({ length: Math.max(STRESS, all.length) }, (_, i) => ({ beast: all[i % all.length]!, copy: Math.floor(i / all.length) })) : all.map((beast) => ({ beast, copy: 0 }));

      for (const { beast, copy } of list) {
        const [move, puppet] = [moves.get(beast.id), puppetOf(beast)];
        if (!move || !puppet) continue;
        const key = copy > 0 ? `${beast.id}#${copy}` : beast.id;
        const span = Math.max(0.001, move.end - move.start);
        const done = Math.max(0, Math.min(1, (now - move.start) / span));
        const spread = copy > 0 ? [((copy * 0.37) % 0.8) - 0.4, ((copy * 0.23) % 0.6) - 0.3] : [0, 0];
        const [x, y, height] = [move.from[0] + (move.to[0] - move.from[0]) * done + spread[0]!, Math.max(0.02, Math.min(1, move.from[1] + (move.to[1] - move.from[1]) * done + spread[1]!)), move.from[2] + (move.to[2] - move.from[2]) * done];
        const isMoving = done < 1 && Math.hypot(move.to[0] - move.from[0], move.to[1] - move.from[1]) > 0.004;
        const at = place(layout, Math.max(0, Math.min(1, x)), y);
        const mine = seen.get(key) ?? { turn: beast.facing === 'Left' ? -1 : 1, wants: beast.facing === 'Left' ? -1 : 1, poked: -100, x: at.x, y: at.y };
        seen.set(key, mine);

        // It looks where it goes, and at whoever it is with once it is there
        const other = move.with ? moves.get(move.with) : undefined;
        if (isMoving && Math.abs(move.to[0] - move.from[0]) > 0.004) mine.wants = move.to[0] > move.from[0] ? 1 : -1;
        else if (other && !isMoving) mine.wants = other.to[0] > move.to[0] ? 1 : -1;
        if (move.doing === 'Seek' && !isMoving) mine.wants = Math.sin(clock * 2.4) > 0 ? 1 : -1;
        mine.turn += Math.max(-0.14, Math.min(0.14, mine.wants - mine.turn));

        if (move.doing === 'Arrive' && !pages.has(beast.id)) {
          pages.set(beast.id, move.end + 1.4);
          if (now - move.start < 1) rustle();
        }

        const mood: Mood = { doing: move.doing, isMoving, isThere: done >= 1, time: move.doing === 'Startled' ? now - move.start : clock, poked: clock - mine.poked, isTalking: talking.has(beast.id), height };
        const pose = poseOf(puppet, mood);
        const size = (layout.size * at.scale * room) / Math.sqrt(puppet.w * puppet.h * 1.25);
        const [tall, wide] = [puppet.h * size, puppet.w * size];

        // A new creature lies flat on its sheet, peels itself up, and stands
        const flat = move.doing === 'Arrive' ? Math.max(0, Math.min(1, 1 - (done - 0.3) / 0.4)) : 0;
        const up = 1 - flat;
        const rise = move.doing === 'Arrive' && done > 0.7 ? Math.sin(((done - 0.7) / 0.3) * Math.PI) * 0.22 : 0;
        const sky = Math.max(0, at.y - layout.h * 0.07 - tall);
        const lift = height * sky * 0.82 + (pose.jump + rise) * tall;
        const isHidden = move.doing === 'Hide' && done >= 1;
        const feet = at.y - flat * layout.size * 0.14;
        const faces = (beast.facing === 'Left' ? -1 : 1) * mine.turn;
        const line = talking.get(beast.id);
        const saidKey = line ? `${beast.id}:${line}` : '';

        if (line && copy === 0 && !spoken.has(saidKey)) {
          spoken.add(saidKey);
          babble(beast.voice, line, beast.seed);
        }

        if (!line) {
          for (const old of spoken) {
            if (old.startsWith(`${beast.id}:`)) spoken.delete(old);
          }
        }

        drawn.push({ id: beast.id, l: at.x - wide / 2, t: feet - lift - tall, r: at.x + wide / 2, b: feet - lift });
        things.push({
          y: isHidden ? at.y - 3 : at.y + (move.doing === 'Arrive' ? 4 : 0),
          paint: () => {
            // Its shadow stays on the ground when it jumps or flies
            ctx.fillStyle = `rgba(40, 60, 30, ${0.2 * up * Math.max(0.35, 1 - lift / (tall * 2.4))})`;
            ctx.beginPath();
            ctx.ellipse(at.x, at.y + 2, wide * 0.36 * Math.max(0.5, 1 - lift / (tall * 4)), wide * 0.09, 0, 0, Math.PI * 2);
            ctx.fill();
            if (chosen === beast.id && copy === 0) ring(ctx, at.x, at.y + 2 - height * sky * 0.82, wide * 0.52, clock);
            ctx.save();
            ctx.translate(at.x, feet - lift);
            ctx.scale((Math.abs(faces) < 0.1 ? 0.1 * Math.sign(faces || 1) : faces) * size, size * (1 - flat * 0.66));
            draw(ctx, puppet, pose);
            ctx.restore();

            if (move.doing === 'Give' && done >= 0.45 && other) {
              const mid = place(layout, (move.to[0] + other.to[0]) / 2, move.to[1]);
              const eaten = done > 0.86 ? 1 - (done - 0.86) / 0.14 : 1;
              drawBerry(ctx, mid.x, mid.y - tall * 0.42 + Math.sin(clock * 6) * 3, Math.max(0.1, 9 * at.scale * eaten));
            }

            if (move.doing === 'Play' && !isMoving && move.id < (move.with ?? '')) {
              // Two that play have a heart between them, drawn in felt-tip
              const mid = other ? place(layout, (move.to[0] + other.to[0]) / 2, move.to[1]) : at;
              const beat = 1 + Math.sin(clock * 7) * 0.12;
              ctx.save();
              ctx.translate(mid.x, mid.y - tall * 1.05 - ((clock * 18) % 26));
              ctx.scale(beat * at.scale, beat * at.scale);
              ctx.fillStyle = '#E8452C';
              ctx.globalAlpha = 1 - ((clock * 18) % 26) / 30;
              ctx.beginPath();
              ctx.moveTo(0, 6);
              ctx.bezierCurveTo(-14, -6, -6, -16, 0, -7);
              ctx.bezierCurveTo(6, -16, 14, -6, 0, 6);
              ctx.fill();
              ctx.restore();
            }

            if ((move.doing === 'Chase' || move.doing === 'Flee') && isMoving) {
              // Dust behind whoever runs: pencil rings on the ground
              ctx.save();
              ctx.strokeStyle = 'rgba(43, 42, 51, 0.45)';
              ctx.lineWidth = 1.6;
              for (let i = 0; i < 3; i++) {
                const age = (clock * 3 + i / 3) % 1;
                ctx.beginPath();
                ctx.arc(at.x - mine.wants * (wide * 0.4 + age * 26), at.y - 4 - age * 10, 3 + age * 7, 0, Math.PI * 2);
                ctx.globalAlpha = 1 - age;
                ctx.stroke();
              }
              ctx.restore();
            }

            if (copy === 0 && up > 0.9 && !isHidden) {
              ctx.save();
              ctx.font = `${Math.round(15 + 3 * at.scale)}px ${FONT}`;
              ctx.textAlign = 'center';
              ctx.textBaseline = 'top';
              ctx.lineWidth = 4;
              ctx.strokeStyle = 'rgba(251, 248, 238, 0.85)';
              // Its name is under its feet, wherever they are
              const under = at.y + 7 - Math.max(0, height * sky * 0.82);
              ctx.strokeText(beast.name, at.x, under);
              ctx.fillStyle = INK;
              ctx.fillText(beast.name, at.x, under);
              ctx.restore();
            }
          },
        });

        if (line && copy === 0) {
          const saidAt = (told?.said ?? []).find((said) => said.id === beast.id && said.text === line)?.at ?? now;
          things.push({ y: 1e6, paint: () => bubble(ctx, line, at.x, Math.max(70, feet - lift - tall - 4), Math.min(1, 0.4 + (now - saidAt) * 6), Math.min(230, layout.w * 0.6)) });
        }
      }

      things.sort((a, b) => a.y - b.y).forEach((thing) => thing.paint());
      hits = drawn;

      for (const id of seen.keys()) {
        if (!list.some(({ beast, copy }) => (copy > 0 ? `${beast.id}#${copy}` : beast.id) === id)) seen.delete(id);
      }

      frames++;
      if (performance.now() - since >= 1000) {
        window.doodlebeast = { fps: Math.round((frames * 1000) / (performance.now() - since)), drawn: drawn.length, where: drawn.map((hit) => [hit.id, Math.round((hit.l + hit.r) / 2), Math.round((hit.t + hit.b) / 2)]) };
        [frames, since] = [0, performance.now()];
      }
    };
    frame = requestAnimationFrame(tick);

    const under = (event: PointerEvent): string => {
      const box = canvas.getBoundingClientRect();
      const [x, y] = [event.clientX - box.left, event.clientY - box.top];
      // The one in front is drawn last
      return [...hits].reverse().find((hit) => x >= hit.l && x <= hit.r && y >= hit.t && y <= hit.b)?.id ?? '';
    };
    const press = (event: PointerEvent) => {
      wake();
      const id = under(event);
      if (id) {
        // It reacts on this screen at once, and on the others when the server has heard
        const mine = seen.get(id);
        if (mine) mine.poked = performance.now() / 1000;
        pop();
      }
      if (id || liveRef.current.chosen) liveRef.current.touch(id);
    };
    const hover = (event: PointerEvent) => {
      canvas.style.cursor = under(event) ? 'pointer' : 'default';
    };
    canvas.addEventListener('pointerdown', press);
    canvas.addEventListener('pointermove', hover);
    // Any press on the page lets the creatures be heard, also one on a button
    window.addEventListener('pointerdown', wake);

    return () => {
      cancelAnimationFrame(frame);
      watch.disconnect();
      canvas.removeEventListener('pointerdown', press);
      canvas.removeEventListener('pointermove', hover);
      window.removeEventListener('pointerdown', wake);
    };
  }, []);

  return <canvas ref={canvasRef} className={`doodle-meadow ${className ?? ''}`} role="img" aria-label={text(props['content'])} />;
});

export function createMeadowResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'doodle-meadow' ? MeadowView : undefined);
}
