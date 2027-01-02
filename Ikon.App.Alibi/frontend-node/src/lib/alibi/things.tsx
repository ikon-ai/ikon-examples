import { memo, type ReactNode } from 'react';
import { type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { INK } from './look';

const [RED, TEAL, GOLD, PINK, PLUM, LEAF, SKY, CREAM] = ['#d63f2c', '#1c6a6c', '#f0bd4a', '#eb979d', '#5f2b56', '#6d9843', '#6ba5c2', '#fffaf0'];

const lines = (x: number, y: number, widths: number[], color = INK) => (
  <path d={widths.map((w, i) => `M${x} ${y + i * 8}h${w}`).join('')} stroke={color} strokeWidth={3} strokeLinecap="round" opacity={0.75} />
);

/** The things of ThingKind in Case.cs, each on a sheet of 64 x 64. */
const DRAWINGS: Record<string, ReactNode> = {
  Note: (
    <>
      <path d="M12 9l38 -3l3 46l-10 6l-28 1z" fill={CREAM} />
      <path d="M43 58l-1 -9l11 -1z" fill="#dcc9ac" />
      {lines(20, 21, [22, 18, 24, 12])}
      <circle cx={31} cy={8} r={5} fill={RED} />
    </>
  ),
  Photo: (
    <>
      <path d="M9 10h46v46h-46z" fill={CREAM} transform="rotate(-5 32 32)" />
      <g transform="rotate(-5 32 32)">
        <path d="M14 15h36v29h-36z" fill={SKY} />
        <path d="M14 44v-9q9 -10 18 -2t18 -4v15z" fill={LEAF} />
        <circle cx={41} cy={23} r={4.5} fill={GOLD} />
        <circle cx={27} cy={28} r={5} fill={PINK} />
        <path d="M19 44q0 -11 8 -11t8 11z" fill={PLUM} />
      </g>
    </>
  ),
  Ticket: (
    <>
      <path d="M5 20h54v8a5 5 0 0 0 0 9v9h-54v-9a5 5 0 0 0 0 -9z" fill={RED} transform="rotate(-8 32 32)" />
      <g transform="rotate(-8 32 32)">
        <path d="M43 21v24" stroke={CREAM} strokeWidth={2.5} strokeDasharray="3 4" />
        {lines(13, 28, [22, 15], CREAM)}
        <circle cx={50} cy={33} r={4} fill={GOLD} />
      </g>
    </>
  ),
  Receipt: (
    <>
      <path d="M16 5h32v50l-5 -4l-6 5l-5 -5l-6 5l-5 -5l-5 4z" fill={CREAM} />
      {lines(22, 15, [20, 13, 20, 9])}
      <path d="M22 46h20" stroke={RED} strokeWidth={4} />
    </>
  ),
  Key: (
    <g transform="rotate(-38 32 32)">
      <path d="M28 27h31v9h-5v7h-7v-7h-19z" fill={GOLD} />
      <circle cx={18} cy={32} r={14} fill={GOLD} />
      <circle cx={18} cy={32} r={6} fill={PLUM} />
    </g>
  ),
  Boot: (
    <>
      <path d="M17 6h21v28q17 2 19 17h-40z" fill={LEAF} />
      <path d="M14 50h45v7h-45z" fill={INK} />
      <path d="M17 6h21v8h-21z" fill={GOLD} />
    </>
  ),
  Glove: (
    <>
      <path d="M20 58v-18l-9 -11q0 -7 7 -4l6 6v-18q3 -5 6 0v13v-18q3 -5 7 0v18l1 -15q4 -4 6 0v17l1 -9q4 -3 6 1v18l-6 20z" fill={PINK} />
      <path d="M19 49h28v10h-28z" fill={RED} />
    </>
  ),
  Hat: (
    <>
      <path d="M17 42q-2 -30 15 -30t15 30z" fill={TEAL} />
      <path d="M17 35h30v8h-30z" fill={RED} />
      <ellipse cx={32} cy={44} rx={28} ry={6.5} fill={TEAL} />
    </>
  ),
  Umbrella: (
    <>
      <path d="M32 27v26q0 7 -7 6t-5 -6" fill="none" stroke={INK} strokeWidth={4} strokeLinecap="round" />
      <path d="M5 33q3 -25 27 -26t27 26q-7 -6 -13 0q-7 -6 -14 0q-7 -6 -14 0q-6 -6 -13 0z" fill={RED} />
      <path d="M18 33q3 -20 14 -26q11 6 14 26q-7 -6 -14 0q-7 -6 -14 0z" fill={GOLD} />
    </>
  ),
  Watch: (
    <>
      <path d="M24 3h16v58h-16z" fill={PLUM} />
      <circle cx={32} cy={32} r={18} fill={GOLD} />
      <circle cx={32} cy={32} r={13} fill={CREAM} />
      <path d="M32 23v9l7 4" fill="none" stroke={INK} strokeWidth={3.4} strokeLinecap="round" />
    </>
  ),
  Cup: (
    <>
      <path d="M43 25q14 -2 13 9t-15 9" fill="none" stroke={SKY} strokeWidth={6} />
      <path d="M11 19h35q1 29 -13 31h-9q-14 -2 -13 -31z" fill={SKY} />
      <ellipse cx={28.5} cy={19} rx={17.5} ry={4.5} fill="#7a3b22" />
      <path d="M7 51h44q-4 7 -12 7h-20q-8 0 -12 -7z" fill={CREAM} />
    </>
  ),
  Spoon: (
    <g transform="rotate(38 32 32)">
      <path d="M29 28h6l1 32q-4 4 -8 0z" fill="#c9c3cf" />
      <ellipse cx={32} cy={17} rx={11} ry={14} fill="#dcd7e0" />
      <ellipse cx={32} cy={18} rx={6.5} ry={9} fill="#b6aebd" />
    </g>
  ),
  Book: (
    <>
      <path d="M9 13h42l4 5v38h-42l-4 -5z" fill={CREAM} />
      <path d="M8 9h41v43h-41z" fill={TEAL} />
      <path d="M8 9h7v43h-7z" fill={GOLD} />
      <path d="M22 18h20v12h-20z" fill={CREAM} />
      {lines(26, 24, [12])}
    </>
  ),
  Bucket: (
    <>
      <path d="M13 22q19 -30 38 0" fill="none" stroke={INK} strokeWidth={3.5} />
      <path d="M11 22h42l-6 36h-30z" fill={RED} />
      <ellipse cx={32} cy={22} rx={21} ry={6} fill="#8f2618" />
      <path d="M13.500 34h37l-1.300 7h-34.400z" fill={CREAM} />
    </>
  ),
  Feather: (
    <g transform="rotate(35 32 32)">
      <path d="M32 3q17 14 12 32l-5 3l3 4q-3 6 -10 7q-13 -4 -13 -18t13 -28z" fill={PLUM} />
      <path d="M32 9v52" stroke={PINK} strokeWidth={2.8} strokeLinecap="round" />
    </g>
  ),
  Flower: (
    <>
      <path d="M32 30v29" stroke={LEAF} strokeWidth={5} />
      <path d="M32 50q3 -13 17 -12q-2 12 -17 12z" fill={LEAF} />
      {[0, 60, 120, 180, 240, 300].map((turn) => (
        <ellipse key={turn} cx={32} cy={12} rx={7.5} ry={9.5} fill={PINK} transform={`rotate(${turn} 32 24)`} />
      ))}
      <circle cx={32} cy={24} r={7} fill={GOLD} />
    </>
  ),
  Bag: (
    <>
      <path d="M21 24v-7q11 -15 22 0v7" fill="none" stroke={INK} strokeWidth={4} />
      <path d="M11 22h42l4 35h-50z" fill={GOLD} />
      <path d="M11 22h42l1 9q-22 14 -44 0z" fill={RED} />
      <circle cx={32} cy={38} r={4} fill={CREAM} />
    </>
  ),
  Camera: (
    <>
      <path d="M21 17l5 -8h13l5 8z" fill={PLUM} />
      <path d="M6 17h52v36h-52z" fill={PLUM} />
      <path d="M6 25h52v11h-52z" fill={PINK} />
      <circle cx={32} cy={35} r={14} fill={CREAM} />
      <circle cx={32} cy={35} r={9} fill={INK} />
      <circle cx={29} cy={32} r={3} fill={SKY} />
    </>
  ),
  Bell: (
    <>
      <circle cx={32} cy={52} r={6.500} fill={PLUM} />
      <path d="M10 49q8 -7 7 -20q1 -19 15 -20t15 20q-1 13 7 20z" fill={GOLD} />
      <path d="M10 45h44v6h-44z" fill="#d39a2c" />
      <circle cx={32} cy={8} r={4.500} fill="#d39a2c" />
    </>
  ),
  Paintbrush: (
    <g transform="rotate(40 32 32)">
      <path d="M29 26h6l1 34q-4 4 -8 0z" fill={GOLD} />
      <path d="M26 17h12v12h-12z" fill="#b6aebd" />
      <path d="M26 18q-3 -8 6 -17q9 9 6 17z" fill={TEAL} />
    </g>
  ),
  Bottle: (
    <>
      <path d="M26 5h12v13q9 5 9 14v27h-30v-27q0 -9 9 -14z" fill={LEAF} />
      <path d="M25 4h14v7h-14z" fill={GOLD} />
      <path d="M17 34h30v16h-30z" fill={CREAM} />
      {lines(22, 40, [19, 12])}
    </>
  ),
  Scarf: (
    <>
      <path d="M9 13q23 -12 46 0q3 9 -3 13q-20 8 -40 0q-6 -5 -3 -13z" fill={RED} />
      <path d="M35 21l14 3l-3 33h-14z" fill={RED} />
      <path d="M34 33l14 1l-0.700 7l-13.600 -1zM33 46l14 1l-0.700 6l-13.600 -1z" fill={GOLD} />
      <path d="M33 57v5M38 57v5M43 57v5" stroke={GOLD} strokeWidth={2.500} />
    </>
  ),
};

export const ThingView = memo(function ThingView({ nodeId, context, className }: UiComponentRendererProps) {
  const kind = useUiNode(context.store, nodeId)?.props['kind'];
  return (
    <svg className={`alibi-thing ${className ?? ''}`} viewBox="0 0 64 64" aria-hidden="true">
      <g className="alibi-cut">{DRAWINGS[typeof kind === 'string' ? kind : 'Note'] ?? DRAWINGS['Note']}</g>
    </svg>
  );
});
