import { memo } from 'react';

/** The pictures of the three sample jobs, drawn here in the ink of the diagrams. They stand where a job from a camera shows its photo. */

const INK = '#1e1b16';
const STEEL = '#8fa3ad';
const WOOD = '#b9834f';
const RUBBER = '#3a3630';
const line = { stroke: INK, strokeWidth: 5, strokeLinejoin: 'round', strokeLinecap: 'round' } as const;

function Tap() {
  return (
    <g>
      <path d="M0 232H400V300H0z" fill="#d7dde0" {...line} />
      <path d="M60 232c0 40 50 52 140 52s140-12 140-52" fill="#f6f1e4" {...line} />
      <path d="M176 232V120h48v112z" fill={STEEL} {...line} />
      <path d="M200 120V96" {...line} strokeWidth="14" stroke={STEEL} />
      <path d="M150 84c0-8 6-14 14-14h72c8 0 14 6 14 14s-6 14-14 14h-72c-8 0-14-6-14-14z" fill={STEEL} {...line} />
      <path d="M224 150h54c22 0 34 12 34 34v14h-30v-10c0-8-4-10-10-10h-48z" fill={STEEL} {...line} />
      <path d="M186 132v84" stroke="#fff" strokeWidth="6" opacity="0.5" strokeLinecap="round" />
      <path className="ls-s-drop" d="M297 206c7 10 10 15 10 20a10 10 0 0 1-20 0c0-5 3-10 10-20z" fill="#4aa3d8" stroke={INK} strokeWidth="3" />
      <ellipse className="ls-s-ring" cx="297" cy="268" rx="18" ry="5" fill="none" stroke="#4aa3d8" strokeWidth="3" />
    </g>
  );
}

function Chair() {
  return (
    <g>
      <path d="M0 262H400" {...line} />
      <g className="ls-s-wobble">
        <path d="M128 40h22v130h-22zM250 40h22v130h-22z" fill={WOOD} {...line} />
        <path d="M150 56h100v22H150zM150 100h100v22H150z" fill={WOOD} {...line} />
        <path d="M108 160h184l14 30H94z" fill={WOOD} {...line} />
        <path d="M108 190h20l-6 72h-18zM272 190h20l6 72h-18z" fill={WOOD} {...line} />
        <path d="M168 190h14v60h-12zM220 190h14l-2 60h-12z" fill="#9a6a3c" {...line} />
      </g>
      <path className="ls-s-shake" d="M312 214l18-8M316 232h20M312 250l18 8" stroke="#f2541b" strokeWidth="6" strokeLinecap="round" />
    </g>
  );
}

function Brake() {
  return (
    <g>
      <g transform="translate(200 236)">
        <circle r="170" fill="none" stroke={RUBBER} strokeWidth="26" />
        <circle r="150" fill="none" stroke={STEEL} strokeWidth="10" />
        <g className="ls-s-roll">
          {Array.from({ length: 12 }, (_, i) => (
            <path key={i} d="M0 0V-146" stroke={INK} strokeWidth="2" transform={`rotate(${i * 30})`} />
          ))}
        </g>
      </g>
      <path d="M200 20v36" stroke={STEEL} strokeWidth="16" strokeLinecap="round" />
      <path d="M200 52c-40 6-58 24-62 60M200 52c44 6 62 24 66 60" fill="none" stroke={STEEL} strokeWidth="14" strokeLinecap="round" />
      <path d="M200 52c-40 6-58 24-62 60M200 52c44 6 62 24 66 60" fill="none" stroke={INK} strokeWidth="3" strokeLinecap="round" opacity="0.5" />
      <circle cx="200" cy="52" r="11" fill={STEEL} {...line} strokeWidth="4" />
      <g className="ls-s-rub">
        <rect x="132" y="104" width="34" height="18" rx="4" fill={RUBBER} {...line} strokeWidth="4" transform="rotate(-24 149 113)" />
      </g>
      <rect x="252" y="104" width="34" height="18" rx="4" fill={RUBBER} {...line} strokeWidth="4" transform="rotate(24 269 113)" />
      <path className="ls-s-shake" d="M116 92l-16-10M112 112H92M118 132l-14 10" stroke="#f2541b" strokeWidth="6" strokeLinecap="round" />
    </g>
  );
}

export const SamplePicture = memo(function SamplePicture({ which, name }: { which: string; name: string }) {
  return (
    <svg className="ls-sample-picture" viewBox="0 0 400 300" preserveAspectRatio="xMidYMid slice" role="img" aria-label={name}>
      <rect width="400" height="300" fill="#f6e7c3" />
      <path d="M0 60H400M0 120H400M0 180H400M0 240H400M80 0V300M160 0V300M240 0V300M320 0V300" stroke="#b89c5e" strokeWidth="1" opacity="0.35" />
      {which === 'tap' ? <Tap /> : which === 'chair' ? <Chair /> : <Brake />}
    </svg>
  );
});
