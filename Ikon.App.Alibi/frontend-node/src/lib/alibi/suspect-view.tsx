import { memo, useEffect, useId, useMemo, useRef } from 'react';
import { type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { ease, type Mood, type Pose, poseOf } from './acting';
import { Figure } from './figure';
import { BUILDS, type Look } from './look';

const text = (value: unknown) => (typeof value === 'string' ? value : '');

/** Seconds from the moment two cards meet: the paper tears, stays open, and closes again. */
const TEAR = { opens: 0.12, closes: 1.5, ends: 1.9 };

/** What the server says about the suspect, for the loop that moves them. */
interface Role {
  mood: Mood;
  slot: string;
  /** -1 looks to the left of the page, 1 to the right, 0 at the person in front of it. */
  gaze: number;
  tornAt: number;
}

export const SuspectView = memo(function SuspectView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const json = text(props['look']);
  const look = useMemo(() => (json ? (JSON.parse(json) as Look) : null), [json]);
  const mood = (text(props['mood']) || 'Calm') as Mood;
  const slot = text(props['voice']);
  const gaze = Number(props['gaze'] ?? 0);
  const torn = Number(props['torn'] ?? 0);
  const id = useId();
  const svgRef = useRef<SVGSVGElement>(null);
  const roleRef = useRef<Role>({ mood, slot, gaze, tornAt: 0 });
  const tornRef = useRef(torn);
  const client = context.client;

  useEffect(() => {
    const role = roleRef.current;
    Object.assign(role, { mood, slot, gaze });
    if (torn > tornRef.current) role.tornAt = performance.now();
    tornRef.current = torn;
  }, [mood, slot, gaze, torn]);

  useEffect(() => {
    if (!svgRef.current || !look) return;
    return act(svgRef.current, look, roleRef.current, () => client?.viseme?.getCurrentVisemeValues({ slot: roleRef.current.slot }) ?? null);
  }, [look, client]);

  if (!look) return null;
  const halves = `${id}-figure`;
  return (
    <svg ref={svgRef} className={`alibi-suspect ${className ?? ''}`} viewBox="0 0 240 340" preserveAspectRatio="xMidYMax meet" aria-hidden="true">
      <defs>
        <clipPath id={`${id}-left`}>
          <path d={`M-60 -60H132${JAGS}L100 400H-60Z`} />
        </clipPath>
        <clipPath id={`${id}-right`}>
          <path d={`M300 -60H132${JAGS}L100 400H300Z`} />
        </clipPath>
      </defs>
      <g data-part="whole">
        <g id={halves}>
          <Figure look={look} build={BUILDS[look.body]} id={id} />
        </g>
      </g>
      <g data-part="torn" display="none">
        {(['left', 'right'] as const).map((side) => (
          <g key={side} data-part={`${side}-half`} className="alibi-half">
            <g clipPath={`url(#${id}-${side})`}>
              <use href={`#${halves}`} />
            </g>
          </g>
        ))}
      </g>
    </svg>
  );
});

/** The line the paper tears along, from above the hat to below the table. */
const JAGS = 'L118 20L136 62L110 100L131 142L106 186L128 228L104 270L122 312';

const STILL = typeof window !== 'undefined' && window.matchMedia('(prefers-reduced-motion: reduce)');

/** Moves the figure until the returned function is called. */
function act(svg: SVGSVGElement, look: Look, role: Role, speech: () => { mouthOpenY: number; mouthForm: number } | null): () => void {
  const b = BUILDS[look.body];
  const all = (name: string) => Array.from(svg.querySelectorAll<SVGElement>(`[data-part="${name}"]`));
  const one = (name: string) => all(name)[0];
  const [whole, torn, halfL, halfR] = ['whole', 'torn', 'left-half', 'right-half'].map(one);
  const [body, head, hat, sweat, blush, mouth, browL, browR] = ['body', 'head', 'hat', 'sweat', 'blush', 'mouth', 'brow-left', 'brow-right'].map(one);
  const [armL, armR, handL, handR] = ['left-arm', 'right-arm', 'left-hand', 'right-hand'].map(one);
  const eyes = all('eye');
  const pupils = all('pupil');
  const pose: Pose = poseOf(role.mood, b);
  const gapX = b.rx * 0.43;
  const pointer = { x: 0, y: 0 };
  let [lookX, lookY, open, wide] = [0, 0, 0, 0];
  let blinkAt = 1 + Math.random() * 3;
  let glance = { x: 0, y: 0, until: 0 };
  // Nobody breathes in step with the next one
  const phase = Math.random() * 7;
  let last = performance.now();
  let frame = 0;

  const follow = (e: PointerEvent) => {
    const box = svg.getBoundingClientRect();
    pointer.x = Math.max(-1, Math.min(1, (e.clientX - box.left - box.width / 2) / 400));
    pointer.y = Math.max(-1, Math.min(1, (e.clientY - box.top - box.height * 0.35) / 400));
  };

  const draw = (now: number) => {
    frame = requestAnimationFrame(draw);
    const dt = (now - last) / 1000;
    // Thirty pictures a second look like cut paper being moved by hand, and spare a phone's battery
    if (dt < 0.03) return;
    last = now;
    const t = now / 1000 + phase;
    const calm = STILL && STILL.matches;
    const since = role.tornAt > 0 ? (now - role.tornAt) / 1000 : 99;
    const isTorn = since < TEAR.ends;
    const mood = isTorn ? 'Shocked' : role.mood;
    ease(pose, poseOf(mood, b), 1 - Math.exp(-Math.min(dt, 0.1) * (isTorn ? 26 : 9)));

    const said = speech();
    open += ((said?.mouthOpenY ?? (isTorn ? 0.9 : 0)) - open) * 0.6;
    wide += ((said?.mouthForm ?? 0) - wide) * 0.4;

    if (t > glance.until) {
      const isRestless = mood === 'Nervous';
      glance = { x: (Math.random() - 0.5) * (isRestless ? 2 : 0.7), y: (Math.random() - 0.5) * 0.6, until: t + (isRestless ? 0.35 : 1.6) + Math.random() * (isRestless ? 0.5 : 2.5) };
    }
    const aimX = role.gaze !== 0 ? role.gaze * 0.9 : mood === 'Thinking' ? -0.7 : pointer.x * 0.6 + glance.x * 0.6;
    const aimY = mood === 'Thinking' ? -0.8 : role.gaze !== 0 ? 0 : pointer.y * 0.5 + glance.y * 0.5;
    lookX += (aimX - lookX) * 0.3;
    lookY += (aimY - lookY) * 0.3;

    const breath = calm ? 0 : Math.sin(t * 1.9);
    const jitter = calm ? 0 : pose.sweat * Math.sin(t * 31) * 0.8;
    const nod = open * 3.5;
    body.setAttribute('transform', `translate(${jitter} ${pose.sink + breath * 1.2}) rotate(${pose.lean + breath * 0.25} ${b.headX} 340)`);
    head.setAttribute('transform', `translate(${lookX * 2.5} ${breath * 0.8 - nod}) rotate(${pose.tilt + lookX * 3 + (calm ? 0 : Math.sin(t * 0.7) * 1.2)} ${b.headX} ${b.shoulderY - 6})`);

    if (t > blinkAt + 0.13) blinkAt = t + 1.4 + Math.random() * 3.6;
    const lids = !isTorn && t > blinkAt ? 0.08 : pose.eyes;
    for (const eye of eyes) eye.setAttribute('transform', `scale(${1 + Math.max(0, pose.eyes - 1) * 0.4} ${lids})`);
    for (const pupil of pupils) {
      pupil.setAttribute('cx', String(lookX * 4.2));
      pupil.setAttribute('cy', String(lookY * 4));
      pupil.setAttribute('r', String(pose.eyes > 1.25 ? 2.9 : 4.6));
    }

    const browY = b.headY - 19 - pose.browLift * 6 - open * 2;
    browL.setAttribute('transform', `translate(${b.headX - gapX} ${browY}) rotate(${-pose.brow})`);
    browR.setAttribute('transform', `translate(${b.headX + gapX} ${browY - (mood === 'Thinking' ? 5 : 0)}) rotate(${pose.brow})`);

    const mouthY = b.headY + b.ry * 0.58;
    const w = 11 + wide * 4 + pose.smile * 2 - open * 2;
    const curve = pose.smile * 8;
    mouth.setAttribute('d', `M${b.headX - w} ${mouthY}Q${b.headX} ${mouthY + curve - open * 5} ${b.headX + w} ${mouthY}Q${b.headX} ${mouthY + curve + open * 30} ${b.headX - w} ${mouthY}Z`);
    blush.setAttribute('opacity', String(0.22 + pose.blush * 0.45));
    sweat.setAttribute('opacity', String(pose.sweat));
    sweat.setAttribute('transform', `translate(0 ${calm ? 0 : ((t * 9) % 12) - 2})`);

    const fidget = calm ? 0 : pose.sweat * Math.sin(t * 9) * 4;
    arm(armL, handL, b.headX - b.shoulder + 8, pose.leftElbowX, pose.leftElbowY, pose.leftHandX + fidget, pose.leftHandY + breath * 1.5);
    arm(armR, handR, b.headX + b.shoulder - 8, pose.rightElbowX, pose.rightElbowY, pose.rightHandX - fidget, pose.rightHandY + breath * 1.5 - nod * 1.5);

    whole.setAttribute('display', isTorn ? 'none' : 'inline');
    torn.setAttribute('display', isTorn ? 'inline' : 'none');
    const hop = isTorn ? Math.max(0, Math.sin(Math.min(1, since / 0.7) * Math.PI)) * 34 : 0;
    hat.setAttribute('transform', `translate(0 ${-hop}) rotate(${hop * 0.5} ${b.headX} ${b.headY})`);

    if (isTorn) {
      const part = since < TEAR.opens ? 0 : since < TEAR.closes ? 1 - Math.exp(-(since - TEAR.opens) * 16) : Math.max(0, 1 - (since - TEAR.closes) / (TEAR.ends - TEAR.closes));
      const shake = calm ? 0 : Math.sin(since * 70) * 3 * Math.max(0, 1 - since);
      halfL.setAttribute('transform', `translate(${-11 * part + shake} ${3 * part}) rotate(${-5 * part} 100 340)`);
      halfR.setAttribute('transform', `translate(${11 * part + shake} ${-2 * part}) rotate(${5 * part} 140 340)`);
    }
  };

  const arm = (sleeve: SVGElement, hand: SVGElement, fromX: number, elbowX: number, elbowY: number, handX: number, handY: number) => {
    sleeve.setAttribute('d', `M${fromX} ${b.shoulderY + 16}Q${elbowX} ${elbowY} ${handX} ${handY}`);
    hand.setAttribute('transform', `translate(${handX} ${handY})`);
  };

  window.addEventListener('pointermove', follow, { passive: true });
  frame = requestAnimationFrame(draw);
  return () => {
    cancelAnimationFrame(frame);
    window.removeEventListener('pointermove', follow);
  };
}
