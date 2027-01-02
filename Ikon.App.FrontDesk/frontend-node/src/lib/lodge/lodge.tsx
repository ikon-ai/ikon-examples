import { memo, useMemo } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import './lodge.css';

type Sleeper = 'nobody' | 'others' | 'you';

const PANE: Record<Sleeper, string> = { nobody: '#1b2237', others: '#f0a93c', you: '#ff7a59' };

// Each floor's height on the wall and the size of its windows. The room's first digit is its floor.
const FLOORS = [
  { y: 436, width: 44, height: 64, gap: 24 },
  { y: 318, width: 44, height: 64, gap: 24 },
  { y: 206, width: 38, height: 58, gap: 20 },
];

const STARS = Array.from({ length: 70 }, (_, i) => ({ x: (i * 397) % 1600, y: (i * 211) % 470, r: 0.8 + ((i * 7) % 10) / 9 }));

function Pine({ x, y, size, shade }: { x: number; y: number; size: number; shade: string }) {
  return (
    <g transform={`translate(${x} ${y}) scale(${size})`}>
      <path d="M0-150 34-88H18L50-44H26L64 0H-64L-26-44H-50L-18-88H-34Z" fill={shade} />
      <path d="M0-150 14-124Q0-114-14-124ZM-18-88Q0-74 18-88L24-80Q0-60-24-80ZM-26-44Q0-28 26-44L34-34Q0-12-34-34Z" fill="#dfe6f5" opacity="0.75" />
      <rect x="-6" y="0" width="12" height="18" fill="#2a2230" />
    </g>
  );
}

function Smoke({ x, y }: { x: number; y: number }) {
  return (
    <g className="lodge-smoke" fill="#dfe6f5">
      {[0, 2, 4].map((delay) => (
        <circle key={delay} cx={x} cy={y} r="9" style={{ animationDelay: `${delay}s`, transformOrigin: `${x}px ${y}px` }} />
      ))}
    </g>
  );
}

// The hotel by night (LodgeNode.cs). A window is lit when somebody sleeps in the room that night.
const Lodge = memo(function Lodge({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const roomsJson = node?.props['rooms'] as string | undefined;
  const rooms = useMemo(() => Object.entries(roomsJson ? (JSON.parse(roomsJson) as Record<string, Sleeper>) : {}), [roomsJson]);
  const chosen = node?.props['chosen'];
  const answering = node?.props['answering'] === true;
  const sauna = node?.props['sauna'] === true;
  const aurora = node?.props['aurora'] === true;
  const choose = (room: string) => context.dispatchAction?.(node?.props['chooseId'] as string, { room });

  return (
    <div className={`lodge ${className ?? ''}`}>
      <svg viewBox="0 0 1600 900" preserveAspectRatio="xMidYMax slice" aria-hidden="true">
        {STARS.map((s, i) => (
          <circle key={`${s.x} ${s.y}`} className="lodge-star" cx={s.x} cy={s.y} r={s.r} fill="#fff" style={{ animationDelay: `${(i % 9) * 0.6}s` }} />
        ))}
        <g className="lodge-aurora" data-on={aurora}>
          <path d="M100 330C360 90 560 340 820 170S1260 60 1520 250L1500 400C1240 240 1090 330 840 350S390 300 130 480Z" fill="#5ff0b0" />
          <path d="M300 250C520 70 760 250 960 120S1330 130 1560 110L1540 230C1330 230 1190 210 980 260S560 200 330 350Z" fill="#8a7bff" />
        </g>
        <path d="M0 640Q210 520 430 610T860 560T1250 600T1600 540V900H0Z" fill="#38426a" />
        <path d="M0 720Q260 640 560 700T1120 680T1600 700V900H0Z" fill="#aab6d6" />
        <Pine x={90} y={742} size={1.25} shade="#24324a" />
        <Pine x={230} y={724} size={0.85} shade="#2b3b56" />
        <Pine x={1390} y={726} size={0.9} shade="#2b3b56" />
        <Pine x={1530} y={746} size={1.3} shade="#24324a" />
        <path d="M0 770Q400 720 800 752T1600 748V900H0Z" fill="#dfe6f5" />
      </svg>

      <div className="lodge-front">
        <svg viewBox="0 0 1000 690" preserveAspectRatio="xMidYMax meet" aria-hidden="true">
          <defs>
            <radialGradient id="lodge-halo">
              <stop offset="0" stopColor="#ffb45a" stopOpacity="0.75" />
              <stop offset="1" stopColor="#ffb45a" stopOpacity="0" />
            </radialGradient>
            <linearGradient id="lodge-wall" x1="0" x2="0" y1="0" y2="1">
              <stop offset="0" stopColor="#5b3a3a" />
              <stop offset="1" stopColor="#8a4f3e" />
            </linearGradient>
          </defs>

          <ellipse cx="470" cy="668" rx="480" ry="22" fill="#b9c4e0" />
          <rect x="566" y="150" width="42" height="140" fill="#4a3036" />
          <rect x="560" y="142" width="54" height="12" rx="5" fill="#eef2fb" />
          <Smoke x={587} y={134} />
          <path d="M440 62 860 664H20Z" fill="url(#lodge-wall)" />
          {[172, 290, 410, 530].map((y) => {
            const half = ((y - 62) / 602) * 420;
            return <rect key={y} x={440 - half + 8} y={y - 4} width={half * 2 - 16} height="8" fill="#3f282d" opacity="0.55" />;
          })}

          {rooms.map(([number, sleeper]) => {
            const floor = FLOORS[Number(number[0]) - 1]!;
            const onFloor = rooms.filter(([n]) => n[0] === number[0]).length;
            const x = 440 + (Number(number.slice(1)) - 1 - (onFloor - 1) / 2) * (floor.width + floor.gap) - floor.width / 2;
            const { y, width, height } = floor;
            return (
              <g key={number} className="lodge-window" data-sleeper={sleeper} onClick={() => choose(number)}>
                <title>{`Room ${number}`}</title>
                <ellipse className="halo" cx={x + width / 2} cy={y + height / 2} rx={width * 1.3} ry={height * 1.15} fill="url(#lodge-halo)" />
                <rect x={x - 6} y={y - 6} width={width + 12} height={height + 12} rx="5" fill={chosen === number ? '#fbf3e4' : '#3a252b'} />
                <rect className="pane" x={x} y={y} width={width} height={height} rx="2" fill={PANE[sleeper]} />
                <path d={`M${x + width / 2} ${y}v${height}M${x} ${y + height * 0.42}h${width}`} stroke="#3a252b" strokeWidth="5" />
                <rect x={x - 9} y={y + height + 4} width={width + 18} height="9" rx="4" fill="#eef2fb" />
              </g>
            );
          })}

          <path d="M440 26 890 672 850 690 440 104 30 690-10 672Z" fill="#33222b" />
          <path d="M440 14 884 652Q880 668 862 664L440 62 18 664Q0 668-4 652Z" fill="#eef2fb" />

          <rect x="386" y="560" width="108" height="104" rx="4" fill="#3a252b" />
          <rect className="lodge-fade" x="394" y="568" width="92" height="96" fill={answering ? '#ffe0a3' : '#6d4438'} />
          <circle cx="474" cy="620" r="4" fill="#3a252b" />
          {[262, 540].map((x) => (
            <g key={x}>
              <rect x={x - 6} y="566" width="92" height="62" rx="4" fill="#3a252b" />
              <rect className="lodge-fade" x={x} y="572" width="80" height="50" fill={answering ? '#ffd27a' : '#232a42'} />
            </g>
          ))}
          <g opacity={answering ? 1 : 0} className="lodge-fade">
            <circle cx="302" cy="594" r="10" fill="#3a252b" />
            <path d="M282 622q0-20 20-20t20 20z" fill="#3a252b" />
            <path d="M311 588q8 6 1 14" stroke="#ff7a59" strokeWidth="4" fill="none" strokeLinecap="round" />
          </g>

          <rect x="952" y="540" width="16" height="40" fill="#4a3036" />
          <g opacity={sauna ? 1 : 0} className="lodge-fade">
            <Smoke x={960} y={536} />
          </g>
          <rect x="884" y="596" width="106" height="68" fill="#6e4138" />
          <path d="M868 602 937 548 1006 602Z" fill="#eef2fb" />
          <rect className="lodge-fade" x="900" y="616" width="30" height="24" fill={sauna ? '#ff7a59' : '#1b2237'} stroke="#3a252b" strokeWidth="4" />
          <rect x="946" y="612" width="28" height="52" fill="#3a252b" />
        </svg>
      </div>
    </div>
  );
});

export function createLodgeResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'lodge' ? Lodge : undefined);
}
