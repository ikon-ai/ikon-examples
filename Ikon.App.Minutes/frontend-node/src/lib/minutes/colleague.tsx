import { type ReactNode, memo } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

/** One of the made-up colleagues, drawn in a box of 200 by 190 with the edge of the table below. */
interface Look {
  skin: string;
  shade: string;
  hair: string;
  clothes: string;
  dark: string;
  /** Behind the head. */
  back?: ReactNode;
  /** On the head. */
  front: ReactNode;
  collar: ReactNode;
}

const curls = (color: string) =>
  [
    [62, 62, 20],
    [56, 86, 19],
    [62, 108, 17],
    [72, 42, 19],
    [92, 32, 20],
    [114, 34, 20],
    [132, 46, 18],
    [142, 66, 19],
    [145, 90, 18],
    [138, 110, 16],
  ].map(([x, y, r]) => <circle key={`${x}-${y}`} cx={x} cy={y} r={r} fill={color} />);

const LOOKS: Record<string, Look> = {
  maja: {
    skin: '#F2C3A0',
    shade: '#DFA47E',
    hair: '#8A3B1E',
    clothes: '#2B59F0',
    dark: '#1D44C4',
    back: curls('#8A3B1E'),
    front: (
      <>
        <path d="M66 70C66 46 82 36 102 37c20 1 33 14 33 34-12-3-22-9-29-18-8 10-22 16-40 17z" fill="#A34A27" />
        <g fill="none" stroke="#13212E" strokeWidth="2.6">
          <circle cx="86" cy="82" r="11.5" />
          <circle cx="115" cy="82" r="11.5" />
          <path d="M97.500 81c2-1.600 4-1.600 6 0" />
        </g>
      </>
    ),
    collar: <path d="M80 128c4 10 36 10 41 0l2 12c-8 9-37 9-45 0z" fill="#1D44C4" />,
  },
  theo: {
    skin: '#8A5638',
    shade: '#6F4129',
    hair: '#1E1A1C',
    clothes: '#E2571A',
    dark: '#BC4210',
    front: (
      <>
        <path d="M64 70c-3-28 12-44 37-44s39 15 36 44c-3-8-6-14-9-17-16-5-39-5-55 0-3 3-7 9-9 17z" fill="#1E1A1C" />
        <path d="M66 88c1 26 13 38 34.500 38S134 114 135 88c-4 7-7 10-13 11-9-4-34-4-43 0-6-1-9-4-13-11z" fill="#1E1A1C" />
      </>
    ),
    collar: <path d="M78 130l22.500 20 22.500-20 8 8-19 22-11.500-9-11.500 9-19-22z" fill="#FFF4EC" />,
  },
  ravi: {
    skin: '#C98A5C',
    shade: '#AD6F44',
    hair: '#39434B',
    clothes: '#0E8A64',
    dark: '#0A6E4F',
    front: (
      <>
        <path d="M65 74c-6-26 10-44 34-46 12-6 34 0 38 18 2 10 2 18 0 28-3-7-5-12-8-19-17 2-36-1-47-10-3 9-11 17-17 29z" fill="#39434B" />
        <path d="M82 102c5-6 14-7 18.500-3 4.500-4 13.500-3 18.500 3-7 3-14 3-18.500 1-4.500 2-11.500 2-18.500-1z" fill="#39434B" />
      </>
    ),
    collar: (
      <>
        <path d="M82 128l18.500 30L119 128l7 4-18 46h-15l-18-46z" fill="#F4F8FB" />
        <path d="M74 131l19 47M127 131l-19 47" stroke="#0A6E4F" strokeWidth="4" fill="none" strokeLinecap="round" />
      </>
    ),
  },
};

const Colleague = memo(function Colleague({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const name = String(node?.props.look ?? '');
  const look = LOOKS[name] ?? LOOKS.maja;
  return (
    <div className={`minutes-colleague ${className ?? ''}`} data-look={name} data-talking={node?.props.isTalking === true}>
      <svg viewBox="0 0 200 190" aria-hidden="true">
        <g className="minutes-body">
          <path d="M14 200c0-44 22-62 60-68h53c38 6 60 24 60 68z" fill={look.clothes} />
          <path d="M44 200c0-16-1-26-5-34M157 200c0-16 1-26 5-34" stroke={look.dark} strokeWidth="3" fill="none" strokeLinecap="round" />
          <g className="minutes-head">
            {look.back}
            <path d="M85 108h31v26c0 8-7 13-15.500 13S85 142 85 134z" fill={look.shade} />
            <circle cx="65.500" cy="86" r="8" fill={look.shade} />
            <circle cx="135.500" cy="86" r="8" fill={look.shade} />
            <path d="M66 74c0-24 14-38 34.500-38S135 50 135 74v12c0 24-15 40-34.500 40S66 110 66 86z" fill={look.skin} />
            {look.front}
            <g className="minutes-eyes" fill="#13212E">
              <ellipse cx="86" cy="82" rx="3.600" ry="4.600" />
              <ellipse cx="115" cy="82" rx="3.600" ry="4.600" />
            </g>
            <path d="M100 87c-2 4-3 6-1 8h4" stroke={look.shade} strokeWidth="2.600" fill="none" strokeLinecap="round" />
            <ellipse className="minutes-mouth-open" cx="100.500" cy="109" rx="8" ry="5.500" fill="#5B1D22" />
            <path className="minutes-mouth" d="M91 107c5 5.500 14 5.500 19 0" stroke={name === 'theo' ? '#E9B79B' : '#7A3326'} strokeWidth="3" fill="none" strokeLinecap="round" />
          </g>
          {look.collar}
        </g>
      </svg>
    </div>
  );
});

export function createColleagueResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'minutes-colleague' ? Colleague : undefined);
}
