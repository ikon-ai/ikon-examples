import './town.css';

import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Cast, readStep, type Step } from './errand';
import { SCARVES } from './look';
import { HOME, middleOf } from './plan';
import { Show } from './show';
import { type Saying, Town } from './town';

const stillness = matchMedia('(prefers-reduced-motion: reduce)');

const TownView = memo(function TownView({ nodeId, context, className }: UiComponentRendererProps) {
  const props = useUiNode(context.store, nodeId)?.props;
  const [castText, again, focus, isQuiet, onPageId] = [String(props?.cast ?? ''), Number(props?.again ?? 0), Number(props?.focus ?? 0), props?.quiet === true, String(props?.onPageId ?? '')];
  // The steps come in parts, so that a new one doesn't send all of them again
  const parts = Array.from({ length: Number(props?.parts ?? 0) }, (_, i) => String(props?.[`steps${i}`] ?? '[]')).join('\n');
  const steps = useMemo<Step[]>(() => (parts ? parts.split('\n').flatMap((p) => (JSON.parse(p) as Parameters<typeof readStep>[0][]).map(readStep)) : []), [parts]);
  const cast = useMemo(() => (castText ? (JSON.parse(castText) as Cast) : null), [castText]);

  const boxRef = useRef<HTMLDivElement>(null);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const townRef = useRef<{ town: Town; show: Show } | null>(null);
  const stepsRef = useRef(steps);
  const namesRef = useRef(new Map<number, HTMLButtonElement>());
  const wordsRef = useRef<(HTMLDivElement | null)[]>([]);
  const [isOver, setIsOver] = useState(false);
  const [standing, setStanding] = useState('');

  useEffect(() => {
    const [box, canvas] = [boxRef.current!, canvasRef.current!];
    const town = new Town(canvas);
    const show = new Show(town);
    townRef.current = { town, show };
    const watcher = new ResizeObserver(() => town.resize(box.clientWidth, box.clientHeight));
    watcher.observe(box);
    const setStill = () => (town.isStill = stillness.matches);
    setStill();
    stillness.addEventListener('change', setStill);
    const wake = () => town.sounds.wake();
    addEventListener('pointerup', wake);
    addEventListener('keydown', wake);

    let frame = 0;
    let last = performance.now();
    const draw = (now: number) => {
      const dt = Math.min(0.05, (now - last) / 1000);
      last = now;
      show.move(dt, stepsRef.current);
      town.move(dt);
      place(town, namesRef.current, wordsRef.current, box);
      setIsOver(town.isOver && !town.isBusy);
      setStanding([...town.houses.values()].filter((h) => h.isStanding).map((h) => `${h.page}:${h.state}`).join(' '));
      frame = requestAnimationFrame(draw);
    };
    frame = requestAnimationFrame(draw);
    return () => {
      cancelAnimationFrame(frame);
      watcher.disconnect();
      stillness.removeEventListener('change', setStill);
      removeEventListener('pointerup', wake);
      removeEventListener('keydown', wake);
      town.close();
      townRef.current = null;
    };
  }, []);

  useEffect(() => {
    stepsRef.current = steps;
    if (cast) townRef.current?.show.tell(cast, steps, again);
  }, [cast, steps, again]);

  useEffect(() => {
    const town = townRef.current?.town;
    if (!town) return;
    town.focus = focus;
    town.sounds.isQuiet = isQuiet;
  }, [focus, isQuiet]);

  const open = (page: number) => {
    if (page > 0 && onPageId) context.dispatchAction(onPageId, page);
  };
  const states = new Map(standing.split(' ').filter(Boolean).map((s) => [Number(s.split(':')[0]), s.split(':')[1]]));

  return (
    <div ref={boxRef} className={`town ${className ?? ''}`} data-over={isOver || undefined}>
      <canvas
        ref={canvasRef}
        role="img"
        aria-label={String(props?.content ?? '')}
        onClick={(e) => {
          const box = e.currentTarget.getBoundingClientRect();
          open(townRef.current?.town.pageAt(e.clientX - box.left, e.clientY - box.top) ?? 0);
        }}
      />
      {cast?.pages.map((page) => {
        const place = isOver ? cast.picks.findIndex((p) => p.page === page.id) : -1;
        return (
          <button
            key={page.id}
            type="button"
            className="town-name"
            hidden={!states.has(page.id) || !(place >= 0 || page.host)}
            data-state={states.get(page.id)}
            data-place={place >= 0 ? place + 1 : undefined}
            title={page.title}
            ref={(e) => {
              if (e) namesRef.current.set(page.id, e);
              else namesRef.current.delete(page.id);
            }}
            onClick={() => open(page.id)}
          >
            {place >= 0 && <b style={{ background: SCARVES[page.runner % SCARVES.length] }}>{place + 1}</b>}
            <span>{place >= 0 ? cast.picks[place].name : page.host}</span>
          </button>
        );
      })}
      <div className="town-words" aria-hidden="true">
        {Array.from({ length: 5 }, (_, i) => (
          <div key={i} className="town-says" ref={(e) => void (wordsRef.current[i] = e)} hidden />
        ))}
      </div>
    </div>
  );
});

/** Puts the names on the houses and the words over the heads. */
function place(town: Town, names: Map<number, HTMLButtonElement>, words: (HTMLDivElement | null)[], box: HTMLDivElement) {
  const wide = box.clientWidth;
  for (const [id, element] of names) {
    const house = town.houses.get(id);
    if (!house?.isStanding) continue;
    const at = town.onScreen(house.group.position.x, 0, house.group.position.z + 1.2);
    const half = element.offsetWidth / 2 + 6;
    const x = Math.min(Math.max(at.x, half), wide - half);
    element.style.transform = `translate(${x.toFixed(1)}px, ${at.y.toFixed(1)}px) translate(-50%, -20%)`;
    element.toggleAttribute('data-near', town.runners.some((r) => r.page === id));
  }

  // The headline and the buttons stand above this
  const roof = wide < 700 ? 68 : 126;
  const taken: { x: number; y: number; w: number; h: number }[] = [];
  const home = middleOf(HOME.column, HOME.row);
  const all: { saying: Saying | null; x: number; y: number; z: number; runner: number }[] = town.runners.map((r, i) => ({ saying: r.saying, x: r.at.x, y: 2.5 * r.hare.group.scale.y, z: r.at.z, runner: i }));
  all.push({ saying: town.homeSaying, x: home.x, y: 4.2, z: home.z, runner: -1 });
  words.forEach((element, i) => {
    if (!element) return;
    const of = i === 4 ? all[all.length - 1] : i < all.length - 1 ? all[i] : undefined;
    const saying = of?.saying;
    element.hidden = !saying;
    if (!of || !saying) return;
    if (element.textContent !== saying.text) element.textContent = saying.text;
    element.dataset.tone = saying.tone;
    element.style.setProperty('--scarf', of.runner >= 0 ? SCARVES[of.runner % SCARVES.length] : '');
    const at = town.onScreen(of.x, of.y, of.z);
    const [w, h] = [element.offsetWidth, element.offsetHeight];
    const x = Math.min(Math.max(at.x, w / 2 + 8), wide - w / 2 - 8);
    let y = Math.max(at.y, roof + h);
    // Nobody talks over anybody
    for (let k = 0; k < 4; k++) {
      const other = taken.find((t) => Math.abs(t.x - x) < (t.w + w) / 2 + 4 && Math.abs(t.y - y) < (t.h + h) / 2 + 4);
      if (!other) break;
      y = other.y - (other.h + h) / 2 - 6;
      if (y < roof + h) y = other.y + (other.h + h) / 2 + 6;
    }
    taken.push({ x, y, w, h });
    element.style.transform = `translate(${x.toFixed(1)}px, ${y.toFixed(1)}px) translate(-50%, -100%)`;
  });
}

export function createTownResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'errand-town' ? TownView : undefined);
}
