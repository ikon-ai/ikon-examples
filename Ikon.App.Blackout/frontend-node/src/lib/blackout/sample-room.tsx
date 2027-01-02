import type { ReactNode } from 'react';

/** The sample room is drawn on this sheet and fitted into whatever space the stage has. */
export const SHEET = { width: 1200, height: 1000 };

// The colours of branding/brand.md: a room at night, as a warm torch shows it
const WALL = '#3A3550';
const WALL_DARK = '#2C2840';
const FLOOR = '#4A3A3A';
const BONE = '#E9E4D6';
const AMBER = '#FFC46B';
const RUST = '#C8553D';
const SLATE = '#5B6B8C';
const DEEP = '#232A3D';
const WOOD = '#8A5A3C';
const WOOD_DARK = '#5E3B28';
const LEAF = '#5FA36A';
const LEAF_DARK = '#3D7A4C';

/** Where each kind of the sample room (Rules/Things.cs, Sample) stands: the box a finger hits, and the middle the torch goes to. */
export const PLACES: Record<string, { x: number; y: number; width: number; height: number }> = {
  bookshelf: { x: 40, y: 300, width: 250, height: 460 },
  lamp: { x: 305, y: 300, width: 130, height: 460 },
  window: { x: 470, y: 90, width: 270, height: 310 },
  armchair: { x: 440, y: 520, width: 270, height: 250 },
  mug: { x: 725, y: 560, width: 130, height: 200 },
  clock: { x: 800, y: 110, width: 150, height: 150 },
  plant: { x: 870, y: 450, width: 160, height: 310 },
  radio: { x: 985, y: 250, width: 190, height: 130 },
  guitar: { x: 1040, y: 440, width: 130, height: 330 },
};

export function middleOf(kind: string): { x: number; y: number } | null {
  const place = PLACES[kind];
  return place ? { x: place.x + place.width / 2, y: place.y + place.height / 2 } : null;
}

const DRAWN: Record<string, ReactNode> = {
  bookshelf: (
    <g>
      <rect x="40" y="300" width="250" height="460" rx="6" fill={WOOD_DARK} />
      {[0, 1, 2, 3].map((row) => (
        <g key={row}>
          <rect x="56" y={318 + row * 110} width="218" height="92" fill={DEEP} />
          {[0, 1, 2, 3, 4, 5, 6].map((book) => {
            const tall = 58 + ((book * 7 + row * 11) % 5) * 7;
            const wide = 20 + ((book + row) % 3) * 6;
            const lean = row === 2 && book === 6;
            return (
              <rect
                key={book}
                x={62 + book * 30}
                y={318 + row * 110 + 92 - tall}
                width={wide}
                height={tall}
                rx="2"
                fill={[RUST, BONE, SLATE, AMBER, LEAF_DARK][(book + row * 2) % 5]}
                transform={lean ? `rotate(14 ${62 + book * 30} ${410 + row * 110})` : undefined}
              />
            );
          })}
          <rect x="50" y={410 + row * 110} width="230" height="10" fill={WOOD} />
        </g>
      ))}
    </g>
  ),
  lamp: (
    <g>
      <rect x="364" y="400" width="10" height="345" fill={DEEP} />
      <ellipse cx="369" cy="752" rx="46" ry="11" fill={DEEP} />
      <path d="M330 310 L408 310 L430 410 L308 410 Z" fill={AMBER} />
      <path d="M330 310 L408 310 L412 328 L326 328 Z" fill={BONE} opacity="0.5" />
      <line x1="392" y1="410" x2="392" y2="452" stroke={DEEP} strokeWidth="3" />
      <circle cx="392" cy="456" r="5" fill={BONE} />
    </g>
  ),
  window: (
    <g>
      <rect x="470" y="90" width="270" height="310" rx="6" fill={BONE} />
      <rect x="486" y="106" width="238" height="278" fill="#141A2E" />
      <circle cx="668" cy="168" r="30" fill={BONE} />
      <circle cx="680" cy="160" r="26" fill="#141A2E" />
      {[
        [520, 150],
        [560, 240],
        [612, 130],
        [690, 270],
        [530, 320],
        [640, 330],
      ].map(([x, y]) => (
        <circle key={`${x}-${y}`} cx={x} cy={y} r="2.5" fill={BONE} />
      ))}
      <rect x="599" y="106" width="12" height="278" fill={BONE} />
      <rect x="486" y="239" width="238" height="12" fill={BONE} />
      <rect x="456" y="396" width="298" height="16" rx="4" fill={BONE} />
    </g>
  ),
  armchair: (
    <g>
      <rect x="470" y="530" width="210" height="170" rx="46" fill={RUST} />
      <rect x="448" y="610" width="64" height="130" rx="30" fill="#A84531" />
      <rect x="638" y="610" width="64" height="130" rx="30" fill="#A84531" />
      <rect x="500" y="640" width="150" height="76" rx="26" fill="#DD6B52" />
      <rect x="476" y="738" width="14" height="24" fill={WOOD_DARK} />
      <rect x="660" y="738" width="14" height="24" fill={WOOD_DARK} />
      <rect x="548" y="560" width="54" height="40" rx="12" fill={AMBER} transform="rotate(-8 575 580)" />
    </g>
  ),
  mug: (
    <g>
      <rect x="735" y="660" width="110" height="12" rx="4" fill={WOOD} />
      <rect x="784" y="672" width="12" height="80" fill={WOOD_DARK} />
      <ellipse cx="790" cy="754" rx="38" ry="8" fill={WOOD_DARK} />
      <rect x="766" y="612" width="44" height="48" rx="8" fill={BONE} />
      <path d="M810 624 q22 0 22 14 q0 14 -22 14" fill="none" stroke={BONE} strokeWidth="7" />
      <rect x="766" y="630" width="44" height="8" fill={RUST} />
      <path d="M778 600 q-8 -12 0 -22 q8 -10 0 -20" fill="none" stroke={BONE} strokeWidth="3" strokeLinecap="round" opacity="0.6" />
      <path d="M796 602 q-8 -12 0 -22" fill="none" stroke={BONE} strokeWidth="3" strokeLinecap="round" opacity="0.45" />
    </g>
  ),
  clock: (
    <g>
      <circle cx="875" cy="185" r="66" fill={DEEP} />
      <circle cx="875" cy="185" r="56" fill={BONE} />
      {[0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11].map((hour) => (
        <rect key={hour} x="873" y="135" width="4" height={hour % 3 === 0 ? 12 : 6} fill={DEEP} transform={`rotate(${hour * 30} 875 185)`} />
      ))}
      <rect x="872" y="150" width="6" height="38" rx="3" fill={DEEP} transform="rotate(-52 875 185)" />
      <rect x="873" y="140" width="4" height="48" rx="2" fill={RUST} transform="rotate(96 875 185)" />
      <circle cx="875" cy="185" r="6" fill={DEEP} />
    </g>
  ),
  plant: (
    <g>
      <path d="M950 640 C 900 560, 880 520, 890 470 C 930 510, 950 560, 954 640 Z" fill={LEAF_DARK} />
      <path d="M950 640 C 1000 560, 1024 510, 1012 458 C 972 500, 952 560, 946 640 Z" fill={LEAF} />
      <path d="M950 650 C 930 580, 936 520, 952 468 C 972 520, 972 590, 954 650 Z" fill={LEAF} />
      <path d="M948 650 C 900 620, 878 600, 872 566 C 912 578, 936 606, 952 650 Z" fill={LEAF} />
      <path d="M952 650 C 1000 624, 1022 600, 1028 570 C 988 580, 964 610, 948 650 Z" fill={LEAF_DARK} />
      <path d="M904 650 L996 650 L984 756 L916 756 Z" fill={BONE} />
      <rect x="898" y="640" width="104" height="20" rx="5" fill="#CFC9B8" />
    </g>
  ),
  radio: (
    <g>
      <rect x="985" y="360" width="190" height="12" rx="3" fill={WOOD} />
      <path d="M1000 372 l0 26 l22 -26 Z M1160 372 l0 26 l-22 -26 Z" fill={WOOD_DARK} />
      <line x1="1136" y1="290" x2="1166" y2="254" stroke={BONE} strokeWidth="3" strokeLinecap="round" />
      <rect x="1004" y="288" width="152" height="72" rx="10" fill={SLATE} />
      <circle cx="1042" cy="324" r="24" fill={DEEP} />
      {[-12, -4, 4, 12].map((dy) => (
        <line key={dy} x1="1024" y1={324 + dy} x2="1060" y2={324 + dy} stroke={SLATE} strokeWidth="2.5" />
      ))}
      <rect x="1080" y="302" width="62" height="16" rx="3" fill={AMBER} />
      <rect x="1104" y="302" width="3" height="16" fill={RUST} />
      <circle cx="1092" cy="340" r="8" fill={BONE} />
      <circle cx="1130" cy="340" r="8" fill={BONE} />
    </g>
  ),
  guitar: (
    <g transform="rotate(9 1105 600)">
      <rect x="1097" y="450" width="16" height="170" fill={WOOD_DARK} />
      <rect x="1091" y="436" width="28" height="34" rx="6" fill={DEEP} />
      <circle cx="1105" cy="640" r="42" fill={WOOD} />
      <circle cx="1105" cy="704" r="56" fill={WOOD} />
      <circle cx="1105" cy="668" r="17" fill={DEEP} />
      <rect x="1087" y="722" width="36" height="8" rx="2" fill={DEEP} />
      {[-5, 0, 5].map((dx) => (
        <line key={dx} x1={1105 + dx} y1="446" x2={1105 + dx} y2="724" stroke={BONE} strokeWidth="1.2" opacity="0.7" />
      ))}
    </g>
  ),
};

/**
 * The room with the lights on. The dark and the torch are laid over it by the stage.
 * isLow: the sheet stands at the bottom of the stage and not in the middle, which leaves the top free for the clock.
 */
export function SampleRoom({ kinds, isLow, onPick }: { kinds: string[]; isLow: boolean; onPick?: (kind: string) => void }) {
  return (
    <svg className="bo-sheet" viewBox={`0 0 ${SHEET.width} ${SHEET.height}`} preserveAspectRatio={isLow ? 'xMidYMax meet' : 'xMidYMid meet'} aria-hidden="true">
      <rect x="-3000" y="-3000" width="7200" height="3760" fill={WALL} />
      <rect x="-3000" y="-3000" width="7200" height="3050" fill={WALL_DARK} opacity="0.5" />
      {[-2, -1, 0, 1, 2, 3, 4, 5, 6, 7].map((stripe) => (
        <rect key={stripe} x={stripe * 240 + 60} y="-3000" width="6" height="3740" fill={WALL_DARK} opacity="0.55" />
      ))}
      <rect x="-3000" y="760" width="7200" height="3240" fill={FLOOR} />
      <rect x="-3000" y="740" width="7200" height="22" fill={BONE} opacity="0.85" />
      {[0, 1, 2, 3, 4, 5].map((board) => (
        <rect key={board} x="-3000" y={800 + board * board * 14 + board * 26} width="7200" height="3" fill="#3A2C2C" />
      ))}
      <ellipse cx="640" cy="830" rx="330" ry="46" fill={SLATE} opacity="0.55" />
      <ellipse cx="640" cy="830" rx="270" ry="34" fill="none" stroke={BONE} strokeWidth="4" opacity="0.35" />
      {Object.keys(DRAWN).map((kind) => (
        <g key={kind}>{DRAWN[kind]}</g>
      ))}
      {onPick &&
        kinds.map((kind) => {
          const place = PLACES[kind];
          return place ? <rect key={kind} className="bo-hit" data-kind={kind} x={place.x} y={place.y} width={place.width} height={place.height} fill="transparent" onClick={() => onPick(kind)} /> : null;
        })}
    </svg>
  );
}
