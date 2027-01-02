import './job.css';

import { memo, useEffect, useRef, useState, type PointerEvent as Touch } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { type Client, Doing, JobLink, News, Press } from './link';
import { EXIT, SIGHT } from './look';
import { type Building, OUTSIDE, Plan, type Spot } from './plan';
import { Sounds } from './sounds';

const HOLD = 420; // milliseconds until a finger points instead of presses
const NEAR = 14; // how far a finger may slip and still press or point, in CSS pixels
const LINE = '#cfe0ff';

interface Roles {
  seesGuards: boolean;
  hasHands: boolean;
  hasRadio: boolean;
}

/** The architect's drawing of the building, which the crew has before them. It shows what their role may know. */
class Map {
  readonly sounds = new Sounds();
  private readonly plan: Plan;
  private readonly link: JobLink;
  private readonly g: CanvasRenderingContext2D;
  private readonly rings: { at: Spot; since: number; color: string; to: number }[] = [];
  private readonly watcher: ResizeObserver;
  private frame = 0;
  private scale = 1;
  private left = 0;
  private top = 0;
  /** The floor that is shown; null follows the sneaker. */
  chosen: number | null = null;

  constructor(private readonly canvas: HTMLCanvasElement, client: Client, job: number, readonly building: Building, private readonly roles: Roles, private readonly onFloor: (floor: number) => void) {
    this.plan = new Plan(building);
    this.g = canvas.getContext('2d')!;
    this.link = new JobLink(client, job, (news) => {
      const at = { floor: news.Floor, x: news.X, z: news.Z };
      if (news.Kind === News.Point) this.ring(at, EXIT, 2);
      else if (news.Kind === News.Seen) {
        this.sounds.seen();
        this.ring(at, '#ff8a5c', 3);
      } else if (news.Kind === News.Noise && roles.seesGuards) this.ring(at, '#ffd9a0', news.Target / 10);
      else if (news.Kind === News.Goal) this.sounds.goal();
      else if (news.Kind === News.LetGo) this.sounds.phew();
      else if (news.Kind === News.Unlocked) this.sounds.unlock();
      else if (news.Kind === News.Lights) this.sounds.click();
      else if (news.Kind === News.Ding) this.sounds.ding();
    });
    this.watcher = new ResizeObserver(() => this.resize());
    this.watcher.observe(canvas);
    const draw = () => {
      this.draw();
      this.frame = requestAnimationFrame(draw);
    };
    this.frame = requestAnimationFrame(draw);
  }

  close() {
    cancelAnimationFrame(this.frame);
    this.watcher.disconnect();
    this.link.close();
    this.sounds.close();
  }

  get floor() {
    return this.chosen ?? this.link.last?.bodies[0]?.floor ?? 0;
  }

  /** A tap works what is there, for whoever has the hands. */
  tap(x: number, y: number) {
    const at = this.spotAt(x, y);
    const { building, roles } = this;
    if (!roles.hasHands) return this.point(x, y);
    const near = (s: { floor: number; x: number; z: number }) => s.floor === at.floor && Math.hypot(s.x - at.x, s.z - at.z) < 1.5;
    const door = building.doors.findIndex((d) => d.kind === 'locked' && near(d));
    if (door >= 0) return this.link.press(Press.Lock, door);
    if (building.uses.some((u) => u.kind === 'lift' && near(u.spot))) return this.link.press(Press.Lift, at.floor);
    const room = this.plan.roomAt(at.floor, at.x, at.z);
    if (room !== OUTSIDE) {
      this.ring(at, '#ffd27a', 1.5);
      this.link.press(Press.Lights, room);
    }
  }

  point(x: number, y: number) {
    if (this.roles.seesGuards) this.link.press(Press.Point, 0, this.spotAt(x, y));
  }

  private ring(at: Spot, color: string, to: number) {
    this.rings.push({ at, since: performance.now(), color, to });
    if (this.rings.length > 12) this.rings.shift();
  }

  private spotAt(x: number, y: number): Spot {
    return { floor: this.floor, x: (x - this.left) / this.scale, z: (y - this.top) / this.scale };
  }

  private resize() {
    const { clientWidth: w, clientHeight: h } = this.canvas;
    const { width, depth } = this.building;
    this.canvas.width = Math.round(w * devicePixelRatio);
    this.canvas.height = Math.round(h * devicePixelRatio);
    // Three metres of garden are enough to see somebody come and go
    const margin = 3;
    this.scale = Math.min(w / (width - margin), (h - 72) / (depth - margin));
    this.left = (w - width * this.scale) / 2;
    this.top = 72 + (h - 72 - depth * this.scale) / 2;
  }

  private draw() {
    const { g, building, scale: s, floor, plan, link, roles } = this;
    const tick = link.last;
    this.onFloor(floor);
    g.setTransform(devicePixelRatio, 0, 0, devicePixelRatio, 0, 0);
    g.clearRect(0, 0, this.canvas.clientWidth, this.canvas.clientHeight);
    g.translate(this.left, this.top);
    const { width, depth, rooms, floors } = building;
    const isLit = (room: number) => (tick ? tick.lamps[room] === 1 : rooms[room].isLit);

    for (let z = 0; z < depth; z++) for (let x = 0; x < width; x++) {
      const room = floors[floor].rooms[z * width + x];
      if (room === OUTSIDE) continue;
      g.fillStyle = isLit(room) ? '#4f6fae' : '#22366b';
      g.fillRect(x * s, z * s, s + 0.6, s + 0.6);
    }
    g.fillStyle = '#ffffff1f';
    g.strokeStyle = '#ffffff40';
    g.lineWidth = 1;
    for (const p of building.props) {
      if (p.floor !== floor || p.kind === 'pendant' || p.kind === 'rug' || p.kind === 'runner') continue;
      g.beginPath();
      g.roundRect((p.x - p.w / 2 + 0.12) * s, (p.z - p.d / 2 + 0.12) * s, (p.w - 0.24) * s, (p.d - 0.24) * s, s * 0.2);
      g.fill();
      g.stroke();
    }

    g.strokeStyle = LINE;
    g.lineCap = 'round';
    g.lineWidth = Math.max(2, s * 0.16);
    g.beginPath();
    for (let z = 1; z < depth; z++) for (let x = 1; x < width; x++) {
      const [north, west] = [plan.north(floor, x, z), plan.west(floor, x, z)];
      if (north === 1 || north === 2) {
        g.moveTo(x * s, z * s);
        g.lineTo((x + 1) * s, z * s);
      }
      if (west === 1 || west === 2) {
        g.moveTo(x * s, z * s);
        g.lineTo(x * s, (z + 1) * s);
      }
    }
    g.stroke();

    building.doors.forEach((d, i) => {
      if (d.floor !== floor || d.kind === 'arch') return;
      const flags = tick?.doors[i] ?? 0;
      const isShut = d.kind === 'locked' && !(flags & 2);
      g.strokeStyle = isShut ? '#ff8a5c' : flags & 1 ? EXIT : '#8fb0ff';
      g.lineWidth = Math.max(2, s * 0.14);
      g.beginPath();
      const half = s * 0.42;
      if (d.alongX) {
        g.moveTo(d.x * s - half, d.z * s);
        g.lineTo(d.x * s + half, d.z * s);
      } else {
        g.moveTo(d.x * s, d.z * s - half);
        g.lineTo(d.x * s, d.z * s + half);
      }
      g.stroke();
      if (d.kind === 'locked') this.lock(d.x * s, d.z * s, isShut);
    });

    g.textAlign = 'center';
    g.textBaseline = 'middle';
    const size = Math.max(11, Math.min(15, s * 0.85));
    g.font = `600 ${size}px Outfit, sans-serif`;
    rooms.forEach((r, i) => {
      if (r.floor !== floor) return;
      const [x, z, wide] = this.middleOf(i);
      g.fillStyle = isLit(i) ? '#fff1de' : '#a9bde8';
      this.words(r.name, x * s, z * s, wide * s - 8, size);
    });

    for (const u of building.uses) if (u.spot.floor === floor && (u.kind === 'stairs' || u.kind === 'lift')) this.badge(u.spot, u.kind === 'lift' ? 'Lift' : 'Stairs', size);
    const goal = building.uses.find((u) => u.kind === 'goal')!;
    if (goal.spot.floor === floor) this.star(goal.spot.x * s, goal.spot.z * s, s * 0.6);

    if (roles.seesGuards) this.guards(floor, size);
    const you = link.bodyAt(0);
    if (you && you.floor === floor) this.person(you.x, you.z, you.heading, EXIT, '');

    const now = performance.now();
    for (const r of this.rings) {
      const t = (now - r.since) / 1400;
      if (t > 1 || r.at.floor !== floor) continue;
      g.strokeStyle = r.color;
      g.globalAlpha = 1 - t;
      g.lineWidth = 3;
      g.beginPath();
      g.arc(r.at.x * s, r.at.z * s, r.to * s * (0.3 + 0.7 * t), 0, 7);
      g.stroke();
      g.globalAlpha = 1;
    }
  }

  private guards(floor: number, size: number) {
    const { g, building, scale: s, link } = this;
    building.guards.forEach((guard, i) => {
      const body = link.bodyAt(i + 1);
      if (guard.floor === floor && guard.route.length > 1) {
        g.strokeStyle = guard.coat;
        g.setLineDash([3, 7]);
        g.lineWidth = 2;
        g.beginPath();
        guard.route.forEach((p, k) => (k ? g.lineTo(p.x * s, p.z * s) : g.moveTo(p.x * s, p.z * s)));
        g.closePath();
        g.stroke();
        g.setLineDash([]);
        guard.route.forEach((p, k) => {
          g.fillStyle = guard.coat;
          g.beginPath();
          g.arc(p.x * s, p.z * s, size * 0.52, 0, 7);
          g.fill();
          g.fillStyle = '#fff';
          g.font = `600 ${size * 0.72}px Outfit, sans-serif`;
          g.fillText(String(k + 1), p.x * s, p.z * s + 0.5);
        });
      }
      if (!body || body.floor !== floor) return;
      const isOpen = (door: number) => building.doors[door].kind === 'arch' || !!((link.last?.doors[door] ?? 0) & 1);
      g.beginPath();
      g.moveTo(body.x * s, body.z * s);
      for (let k = 0; k <= 16; k++) {
        const a = body.heading - SIGHT.half + (k / 16) * SIGHT.half * 2;
        const far = this.plan.reach(floor, body.x, body.z, Math.sin(a), Math.cos(a), SIGHT.light, isOpen);
        g.lineTo((body.x + Math.sin(a) * far) * s, (body.z + Math.cos(a) * far) * s);
      }
      g.closePath();
      g.fillStyle = body.doing === Doing.Chase || body.notice > 0.4 ? '#ff8a5c77' : '#ffe2a655';
      g.fill();
      this.person(body.x, body.z, body.heading, guard.coat, guard.name);
    });
  }

  private person(x: number, z: number, heading: number, color: string, name: string) {
    const { g, scale: s } = this;
    const r = Math.max(7, s * 0.5);
    g.save();
    g.translate(x * s, z * s);
    g.save();
    g.rotate(-heading);
    g.fillStyle = color;
    g.strokeStyle = '#fff';
    g.lineWidth = 2;
    g.beginPath();
    g.moveTo(0, r * 1.75);
    g.lineTo(r * 0.72, r * 0.6);
    g.arc(0, 0, r, 0.55, Math.PI - 0.55, true);
    g.closePath();
    g.fill();
    g.stroke();
    g.restore();
    if (name) {
      g.font = '600 13px Outfit, sans-serif';
      const w = g.measureText(name).width + 12;
      g.fillStyle = '#121a33dd';
      g.beginPath();
      g.roundRect(-w / 2, -r - 22, w, 18, 9);
      g.fill();
      g.fillStyle = '#fff';
      g.fillText(name, 0, -r - 12.5);
    }
    g.restore();
  }

  private lock(x: number, z: number, isShut: boolean) {
    const { g } = this;
    g.fillStyle = isShut ? '#ff8a5c' : EXIT;
    g.beginPath();
    g.arc(x, z, 9, 0, 7);
    g.fill();
    g.strokeStyle = g.fillStyle = '#121a33';
    g.lineWidth = 1.6;
    g.fillRect(x - 3.6, z - 0.5, 7.2, 5);
    g.beginPath();
    g.arc(x + (isShut ? 0 : 2.4), z - 0.8, 2.5, Math.PI, 0);
    g.stroke();
  }

  private badge(at: Spot, name: string, size: number) {
    const { g, scale: s } = this;
    g.font = `600 ${size * 0.82}px Outfit, sans-serif`;
    const w = g.measureText(name).width + 10;
    g.fillStyle = '#fff1de';
    g.beginPath();
    g.roundRect(at.x * s - w / 2, at.z * s - 8, w, 16, 5);
    g.fill();
    g.fillStyle = '#2a2036';
    g.fillText(name, at.x * s, at.z * s + 0.5);
  }

  private star(x: number, z: number, r: number) {
    const { g } = this;
    g.fillStyle = EXIT;
    g.beginPath();
    for (let i = 0; i < 10; i++) {
      const [a, far] = [(i * Math.PI) / 5 - Math.PI / 2, i % 2 ? r * 0.45 : r];
      g.lineTo(x + Math.cos(a) * far, z + Math.sin(a) * far);
    }
    g.closePath();
    g.fill();
  }

  private words(text: string, x: number, y: number, wide: number, size: number) {
    const { g } = this;
    if (g.measureText(text).width <= wide || !text.includes(' ')) return g.fillText(text, x, y, wide);
    const at = text.lastIndexOf(' ');
    g.fillText(text.slice(0, at), x, y - size * 0.58, wide);
    g.fillText(text.slice(at + 1), x, y + size * 0.58, wide);
  }

  private readonly middles: Record<number, [number, number, number]> = {};

  private middleOf(room: number): [number, number, number] {
    return (this.middles[room] ??= (() => {
      const { width, rooms, floors } = this.building;
      const all = floors[rooms[room].floor].rooms.flatMap((r, i) => (r === room ? [[i % width, Math.floor(i / width)]] : []));
      const [xs, zs] = [all.map((p) => p[0]), all.map((p) => p[1])];
      return [(Math.min(...xs) + Math.max(...xs) + 1) / 2, (Math.min(...zs) + Math.max(...zs) + 1) / 2, Math.max(...xs) - Math.min(...xs) + 1];
    })());
  }
}

const MapView = memo(function MapView({ nodeId, context, className }: UiComponentRendererProps) {
  const props = useUiNode(context.store, nodeId)?.props;
  const [job, building] = [Number(props?.job), String(props?.building ?? '')];
  const [seesGuards, hasHands, hasRadio, quiet] = [props?.seesGuards === true, props?.hasHands === true, props?.hasRadio === true, props?.quiet === true];
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const mapRef = useRef<Map | null>(null);
  const pressRef = useRef<{ id: number; x: number; y: number; timer: ReturnType<typeof setTimeout> } | null>(null);
  const quietRef = useRef(quiet);
  const [floor, setFloor] = useState(0);
  const [chosen, setChosen] = useState<number | null>(null);
  const [floors, setFloors] = useState(1);
  const { client } = context;

  useEffect(() => {
    if (!canvasRef.current || !client || !building) return;
    const data = JSON.parse(building) as Building;
    const map = new Map(canvasRef.current, client, job, data, { seesGuards, hasHands, hasRadio }, setFloor);
    mapRef.current = map;
    // A new role makes a new map, which has to be as quiet as the button says
    map.sounds.quiet(quietRef.current);
    setFloors(data.floors.length);
    setChosen(null);
    const wake = () => map.sounds.wake();
    addEventListener('pointerup', wake);
    return () => {
      removeEventListener('pointerup', wake);
      map.close();
      mapRef.current = null;
    };
  }, [client, job, building, seesGuards, hasHands, hasRadio]);

  useEffect(() => {
    quietRef.current = quiet;
    mapRef.current?.sounds.quiet(quiet);
  }, [quiet]);

  useEffect(() => {
    if (mapRef.current) mapRef.current.chosen = chosen;
  }, [chosen]);

  const placeOf = (e: Touch) => {
    const box = canvasRef.current!.getBoundingClientRect();
    return { x: e.clientX - box.left, y: e.clientY - box.top };
  };
  const drop = () => {
    if (pressRef.current) clearTimeout(pressRef.current.timer);
    pressRef.current = null;
  };
  const onDown = (e: Touch<HTMLCanvasElement>) => {
    // A second finger means the hand does something else, such as zooming, so neither finger presses or points
    if (pressRef.current) return drop();
    const at = placeOf(e);
    pressRef.current = {
      id: e.pointerId,
      ...at,
      timer: setTimeout(() => {
        pressRef.current = null;
        mapRef.current?.point(at.x, at.y);
      }, HOLD),
    };
  };
  const onMove = (e: Touch<HTMLCanvasElement>) => {
    const press = pressRef.current;
    if (press?.id !== e.pointerId) return;
    const at = placeOf(e);
    if (Math.hypot(at.x - press.x, at.y - press.y) >= NEAR) drop();
  };
  const onUp = (e: Touch<HTMLCanvasElement>) => {
    const press = pressRef.current;
    if (press?.id !== e.pointerId) return;
    drop();
    const at = placeOf(e);
    if (Math.hypot(at.x - press.x, at.y - press.y) < NEAR) mapRef.current?.tap(at.x, at.y);
  };

  return (
    <div className={`job-map ${className ?? ''}`}>
      <canvas ref={canvasRef} role="application" aria-label={String(props?.content ?? '')} onPointerDown={onDown} onPointerMove={onMove} onPointerUp={onUp} onPointerCancel={drop} />
      {floors > 1 && (
        <div className="job-floors" role="group" aria-label="Floor">
          {Array.from({ length: floors }, (_, i) => floors - 1 - i).map((i) => (
            <button key={i} type="button" aria-pressed={floor === i} onClick={() => setChosen(i)}>
              {i === 0 ? 'Ground floor' : i === 1 ? 'Upstairs' : `Floor ${i}`}
            </button>
          ))}
          {chosen !== null && <button type="button" onClick={() => setChosen(null)}>Follow</button>}
        </div>
      )}
    </div>
  );
});

export function createMapResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'job-map' ? MapView : undefined);
}
