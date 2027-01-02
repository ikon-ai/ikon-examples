import { type ReactNode } from 'react';
import { type Build, CLOTH, HAIR, INK, type Look, SKIN } from './look';

/**
 * A suspect cut from paper. The parts that move carry a data-part, which the stage finds and moves by itself.
 * The figure ends at the waist, behind the table.
 */
export function Figure({ look, build: b, id }: { look: Look; build: Build; id: string }) {
  const [skin, dark] = SKIN[look.skin];
  const hair = HAIR[look.hairColor];
  const cloth = CLOTH[look.cloth];
  const trim = CLOTH[look.trim];
  const hidesHair = look.hat === 'Headscarf';
  const sleeve = look.outfit === 'Overalls' || look.outfit === 'Apron' ? trim : cloth;
  return (
    <>
      <clipPath id={`${id}-torso`}>
        <path d={torso(b)} />
      </clipPath>
      <g data-part="body">
        <g className="alibi-cut">
          <path d={torso(b)} fill={look.outfit === 'Overalls' || look.outfit === 'Apron' ? trim : cloth} />
          <g clipPath={`url(#${id}-torso)`}>
            <Clothes look={look} b={b} cloth={cloth} trim={trim} />
          </g>
        </g>
        <g data-part="head">
          {!hidesHair && <BackHair look={look} b={b} color={hair} />}
          <rect x={b.headX - 14} y={b.headY + b.ry - 14} width={28} height={b.shoulderY - b.headY - b.ry + 26} rx={12} fill={dark} />
          <g className="alibi-cut">
            <ellipse cx={b.headX - b.rx - 1} cy={b.headY + 5} rx={8} ry={11} fill={dark} />
            <ellipse cx={b.headX + b.rx + 1} cy={b.headY + 5} rx={8} ry={11} fill={dark} />
            <path d={head(look, b)} fill={skin} />
          </g>
          {look.facialHair === 'Beard' && <path className="alibi-cut" d={beard(b)} fill={hair} />}
          <Face b={b} dark={dark} brow={look.hair === 'None' && look.hairColor === 'White' ? '#cfc6bd' : hair} isPale={look.hairColor === 'White' || look.hairColor === 'Blond'} />
          {look.facialHair === 'Moustache' && (
            <path className="alibi-cut" fill={hair} d={`M${b.headX} ${b.headY + 17}c-6 -7 -20 -6 -26 5c9 4 20 4 26 -1c6 5 17 5 26 1c-6 -11 -20 -12 -26 -5z`} />
          )}
          <Specs look={look} b={b} />
          {!hidesHair && <FrontHair look={look} b={b} color={hair} />}
          <g data-part="hat" className="alibi-cut">
            <Headwear look={look} b={b} cloth={cloth} trim={trim} />
          </g>
          <g data-part="sweat" opacity={0}>
            <path d={`M${b.headX + b.rx - 4} ${b.headY - 18}c7 9 7 15 0 15s-7 -6 0 -15z`} fill="#bfe3ee" />
            <path d={`M${b.headX - b.rx + 6} ${b.headY - 26}c6 8 6 13 0 13s-6 -5 0 -13z`} fill="#bfe3ee" />
          </g>
        </g>
      </g>
      {(['left', 'right'] as const).map((side) => (
        <g key={side} className="alibi-cut">
          <path data-part={`${side}-arm`} fill="none" stroke={sleeve} strokeWidth={look.body === 'Sturdy' || look.body === 'Round' ? 30 : 23} strokeLinejoin="round" strokeLinecap="butt" />
          <g data-part={`${side}-hand`}>
            <circle r={12.5} fill={skin} />
            <path d={side === 'left' ? 'M4 -9q10 -3 11 5' : 'M-4 -9q-10 -3 -11 5'} fill="none" stroke={skin} strokeWidth={7} strokeLinecap="round" />
          </g>
        </g>
      ))}
    </>
  );
}

function torso(b: Build): string {
  const { headX: x, shoulderY: y, shoulder: s, waist: w } = b;
  return `M${x - 18} ${y - 12}C${x - s * 0.7} ${y - 8} ${x - s} ${y - 2} ${x - s - 4} ${y + 30}C${x - s - 2} ${y + 80} ${x - w} ${y + 90} ${x - w} 360L${x + w} 360C${x + w} ${y + 90} ${x + s + 2} ${y + 80} ${x + s + 4} ${y + 30}C${x + s} ${y - 2} ${x + s * 0.7} ${y - 8} ${x + 18} ${y - 12}Z`;
}

function head(look: Look, b: Build): string {
  const { headX: x, headY: y, rx, ry } = b;
  // Each build has a head of its own shape, so that a suspect can be told from the outline alone
  switch (look.body) {
    case 'Tall':
      return `M${x - rx} ${y - ry * 0.4}C${x - rx} ${y - ry * 1.15} ${x + rx} ${y - ry * 1.15} ${x + rx} ${y - ry * 0.4}L${x + rx - 3} ${y + ry * 0.4}C${x + rx - 8} ${y + ry * 1.18} ${x - rx + 8} ${y + ry * 1.18} ${x - rx + 3} ${y + ry * 0.4}Z`;
    case 'Sturdy':
      return `M${x - rx} ${y - ry * 0.5}C${x - rx} ${y - ry * 1.1} ${x + rx} ${y - ry * 1.1} ${x + rx} ${y - ry * 0.5}L${x + rx + 2} ${y + ry * 0.55}C${x + rx} ${y + ry * 1.12} ${x - rx} ${y + ry * 1.12} ${x - rx - 2} ${y + ry * 0.55}Z`;
    case 'Small':
      return `M${x - rx} ${y}C${x - rx} ${y - ry * 1.3} ${x + rx} ${y - ry * 1.3} ${x + rx} ${y}C${x + rx - 4} ${y + ry * 0.7} ${x + 16} ${y + ry} ${x} ${y + ry}C${x - 16} ${y + ry} ${x - rx + 4} ${y + ry * 0.7} ${x - rx} ${y}Z`;
    default:
      return `M${x - rx} ${y}A${rx} ${ry} 0 1 1 ${x + rx} ${y}A${rx} ${ry} 0 1 1 ${x - rx} ${y}Z`;
  }
}

function beard(b: Build): string {
  const { headX: x, headY: y, rx, ry } = b;
  return `M${x - rx} ${y + 4}C${x - rx + 6} ${y + 18} ${x - 18} ${y + 14} ${x} ${y + 14}C${x + 18} ${y + 14} ${x + rx - 6} ${y + 18} ${x + rx} ${y + 4}C${x + rx + 6} ${y + ry * 1.05} ${x + 22} ${y + ry * 1.5} ${x} ${y + ry * 1.5}C${x - 22} ${y + ry * 1.5} ${x - rx - 6} ${y + ry * 1.05} ${x - rx} ${y + 4}Z`;
}

function Face({ b, dark, brow, isPale }: { b: Build; dark: string; brow: string; isPale: boolean }) {
  const { headX: x, headY: y } = b;
  const gap = b.rx * 0.43;
  return (
    <>
      <g data-part="blush" opacity={0.25}>
        <circle cx={x - gap - 7} cy={y + 14} r={9} fill="#e2574c" />
        <circle cx={x + gap + 7} cy={y + 14} r={9} fill="#e2574c" />
      </g>
      {[-1, 1].map((side) => (
        <g key={side} transform={`translate(${x + side * gap} ${y - 2})`}>
          <g data-part="eye">
            <ellipse rx={9} ry={10.5} fill="#fffaf0" />
            <circle data-part="pupil" r={4.6} fill={INK} />
          </g>
        </g>
      ))}
      <g data-part="brow-left" className="alibi-cut">
        <rect x={-11} y={-3} width={22} height={6} rx={2} fill={brow} stroke={isPale ? 'rgba(45,23,54,.25)' : 'none'} />
      </g>
      <g data-part="brow-right" className="alibi-cut">
        <rect x={-11} y={-3} width={22} height={6} rx={2} fill={brow} stroke={isPale ? 'rgba(45,23,54,.25)' : 'none'} />
      </g>
      <path className="alibi-cut" d={`M${x - 1} ${y - 2}c7 5 11 12 9 16c-5 3 -13 3 -17 0c0 -5 4 -11 8 -16z`} fill={dark} />
      <path data-part="mouth" fill="#6a1f35" stroke={INK} strokeWidth={3} strokeLinejoin="round" strokeLinecap="round" />
    </>
  );
}

function BackHair({ look, b, color }: { look: Look; b: Build; color: string }) {
  const { headX: x, headY: y, rx, ry } = b;
  switch (look.hair) {
    case 'Long':
      return <path className="alibi-cut" fill={color} d={`M${x - rx - 10} ${y}C${x - rx - 12} ${y - ry * 1.5} ${x + rx + 12} ${y - ry * 1.5} ${x + rx + 10} ${y}L${x + rx + 18} ${y + ry * 2}Q${x} ${y + ry * 2.3} ${x - rx - 18} ${y + ry * 2}Z`} />;
    case 'Bob':
      return <path className="alibi-cut" fill={color} d={`M${x - rx - 11} ${y}C${x - rx - 12} ${y - ry * 1.5} ${x + rx + 12} ${y - ry * 1.5} ${x + rx + 11} ${y}L${x + rx + 14} ${y + ry * 0.85}L${x - rx - 14} ${y + ry * 0.85}Z`} />;
    case 'Afro':
      return <circle className="alibi-cut" cx={x} cy={y - 12} r={rx + 25} fill={color} />;
    case 'Bun':
      return look.hat === 'None' || look.hat === 'Flowers' ? <circle className="alibi-cut" cx={x} cy={y - ry - 15} r={17} fill={color} /> : null;
    default:
      return null;
  }
}

function FrontHair({ look, b, color }: { look: Look; b: Build; color: string }) {
  const { headX: x, headY: y, rx, ry } = b;
  const top = y - ry;
  const cap = `M${x - rx - 4} ${y - 2}C${x - rx - 6} ${top - 16} ${x + rx + 6} ${top - 16} ${x + rx + 4} ${y - 2}C${x + rx - 4} ${y - ry * 0.5} ${x + 6} ${y - ry * 0.62} ${x - rx * 0.35} ${y - ry * 0.72}C${x - rx * 0.7} ${y - ry * 0.6} ${x - rx} ${y - ry * 0.3} ${x - rx - 4} ${y - 2}Z`;
  switch (look.hair) {
    case 'None':
      return look.hat === 'None' ? null : (
        <g className="alibi-cut" fill={color}>
          <circle cx={x - rx - 2} cy={y - 8} r={8} />
          <circle cx={x + rx + 2} cy={y - 8} r={8} />
        </g>
      );
    case 'Curly':
      return (
        <g className="alibi-cut" fill={color}>
          {[-1, -0.72, -0.4, 0, 0.4, 0.72, 1].map((at) => (
            <circle key={at} cx={x + at * (rx + 1)} cy={top + 6 + Math.abs(at) ** 2.4 * (ry * 0.72)} r={14.5} />
          ))}
        </g>
      );
    case 'Spiky':
      return <path className="alibi-cut" fill={color} d={`M${x - rx - 4} ${y - 4}L${x - rx - 8} ${top + 2}L${x - rx * 0.6} ${top + 6}L${x - rx * 0.55} ${top - 20}L${x - 4} ${top - 2}L${x + 8} ${top - 26}L${x + rx * 0.5} ${top}L${x + rx} ${top - 14}L${x + rx + 4} ${y - 4}L${x + rx * 0.55} ${y - ry * 0.55}L${x + 4} ${y - ry * 0.42}L${x - rx * 0.4} ${y - ry * 0.6}Z`} />;
    case 'Bob':
      return <path className="alibi-cut" fill={color} d={`M${x - rx - 6} ${y + 2}C${x - rx - 8} ${top - 18} ${x + rx + 8} ${top - 18} ${x + rx + 6} ${y + 2}L${x + rx - 6} ${y - ry * 0.42}L${x - rx + 6} ${y - ry * 0.42}Z`} />;
    default:
      return <path className="alibi-cut" fill={color} d={cap} />;
  }
}

function Specs({ look, b }: { look: Look; b: Build }) {
  const { headX: x, headY: y } = b;
  const gap = b.rx * 0.43;
  if (look.glasses === 'None') return null;
  if (look.glasses === 'Monocle')
    return (
      <g fill="none" stroke="#e8b23a" strokeWidth={3.5}>
        <circle cx={x + gap} cy={y - 2} r={14} fill="rgba(255,255,255,.18)" />
        <path d={`M${x + gap + 12} ${y + 6}q14 26 6 50`} strokeWidth={1.8} />
      </g>
    );
  const color = look.hairColor === 'White' ? '#c23a2a' : INK;
  return (
    <g fill="rgba(255,255,255,.16)" stroke={color} strokeWidth={3.4}>
      {[-1, 1].map((side) =>
        look.glasses === 'Round' ? <circle key={side} cx={x + side * gap} cy={y - 2} r={13.5} /> : <rect key={side} x={x + side * gap - 14} y={y - 13} width={28} height={22} rx={4} />,
      )}
      <path d={`M${x - gap + 13} ${y - 3}q${gap - 13} -5 ${2 * gap - 26} 0`} fill="none" />
    </g>
  );
}

function Headwear({ look, b, cloth, trim }: { look: Look; b: Build; cloth: string; trim: string }): ReactNode {
  const { headX: x, headY: y, rx, ry } = b;
  const line = y - ry * 0.52;
  const w = rx + 5;
  switch (look.hat) {
    case 'Chef':
      return (
        <g fill="#fffaf0">
          <circle cx={x - w * 0.62} cy={line - 42} r={20} />
          <circle cx={x + w * 0.62} cy={line - 42} r={20} />
          <circle cx={x} cy={line - 54} r={25} />
          <path d={`M${x - w + 2} ${line}l-3 -42h${2 * w + 2}l-3 42q${-w + 2} 7 ${-2 * w + 4} 0z`} />
          <path d={`M${x - w + 1} ${line - 15}h${2 * w - 2}`} stroke="#e8d9c6" strokeWidth={3} />
        </g>
      );
    case 'Straw':
      return (
        <>
          <path d={`M${x - w + 5} ${line}C${x - w + 6} ${line - 46} ${x + w - 6} ${line - 46} ${x + w - 5} ${line}Z`} fill="#e8b954" />
          <path d={`M${x - w + 4} ${line - 2}q${w - 4} 8 ${2 * w - 8} 0l-1 -12q${-w + 5} 8 ${-2 * w + 10} 0z`} fill={cloth === '#f0bd4a' ? trim : cloth} />
          <ellipse cx={x} cy={line + 2} rx={w + 30} ry={9} fill="#f0c866" />
        </>
      );
    case 'Beret':
      return (
        <>
          <path d={`M${x - w - 10} ${line - 4}C${x - w - 14} ${line - 40} ${x + w - 4} ${line - 48} ${x + w + 3} ${line - 6}Q${x} ${line + 12} ${x - w - 10} ${line - 4}Z`} fill={trim} />
          <path d={`M${x - 4} ${line - 34}q-2 -10 5 -13`} stroke={trim} strokeWidth={5} fill="none" strokeLinecap="round" />
        </>
      );
    case 'Captain':
      return (
        <>
          <path d={`M${x - w - 10} ${line - 26}Q${x} ${line - 54} ${x + w + 10} ${line - 26}L${x + w} ${line - 10}H${x - w}Z`} fill="#fffaf0" />
          <rect x={x - w} y={line - 14} width={2 * w} height={15} fill={INK} />
          <path d={`M${x - w + 4} ${line}Q${x} ${line + 18} ${x + w - 4} ${line}Z`} fill={INK} />
          <circle cx={x} cy={line - 12} r={7} fill="#e8b23a" />
        </>
      );
    case 'Top':
      return (
        <>
          <path d={`M${x - w + 6} ${line}l-4 -56q${w - 2} -8 ${2 * w - 4} 0l-4 56z`} fill={INK} />
          <rect x={x - w + 4} y={line - 15} width={2 * w - 8} height={12} fill={trim} />
          <ellipse cx={x} cy={line + 1} rx={w + 14} ry={6.5} fill={INK} />
        </>
      );
    case 'Flowers':
      return (
        <>
          {[-1, -0.5, 0, 0.5, 1].map((at, i) => (
            <Blossom key={at} x={x + at * (rx + 2)} y={line - 20 + at * at * 22} color={['#d63f2c', '#f0bd4a', '#eb979d', '#fffaf0', '#d63f2c'][i]} />
          ))}
        </>
      );
    case 'Cap':
      return (
        <>
          <path d={`M${x - w} ${line + 2}C${x - w} ${line - 40} ${x + w} ${line - 40} ${x + w} ${line + 2}Z`} fill={cloth} />
          <path d={`M${x - 6} ${line + 3}q${w * 0.7} -11 ${w + 26} 3q${-w * 0.6} 7 ${-w - 26} -3z`} fill={trim} />
          <circle cx={x} cy={line - 29} r={4} fill={trim} />
        </>
      );
    case 'Headscarf':
      return (
        <>
          <path d={`M${x - rx - 6} ${y + 8}C${x - rx - 12} ${y - ry * 1.6} ${x + rx + 12} ${y - ry * 1.6} ${x + rx + 6} ${y + 8}C${x + rx - 4} ${y - ry * 0.7} ${x - rx + 4} ${y - ry * 0.7} ${x - rx - 6} ${y + 8}Z`} fill={trim} />
          {[-0.5, 0, 0.5].map((at) => (
            <circle key={at} cx={x + at * rx} cy={y - ry * 0.93 + at * at * 14} r={3.6} fill={cloth} />
          ))}
        </>
      );
    default:
      return null;
  }
}

function Blossom({ x, y, color }: { x: number; y: number; color: string }) {
  return (
    <g transform={`translate(${x} ${y})`}>
      {[0, 72, 144, 216, 288].map((turn) => (
        <circle key={turn} cx={0} cy={-6.5} r={6} fill={color} transform={`rotate(${turn})`} />
      ))}
      <circle r={4.4} fill={color === '#f0bd4a' ? '#d63f2c' : '#e8b23a'} />
    </g>
  );
}

function Clothes({ look, b, cloth, trim }: { look: Look; b: Build; cloth: string; trim: string }): ReactNode {
  const { headX: x, shoulderY: y, shoulder: s } = b;
  switch (look.outfit) {
    case 'Apron':
      return (
        <>
          <path d={`M${x - 24} ${y - 14}L${x - 30} ${y + 40}M${x + 24} ${y - 14}L${x + 30} ${y + 40}`} stroke={cloth} strokeWidth={9} />
          <path d={`M${x - s * 0.62} ${y + 36}h${s * 1.24}l${s * 0.3} 130h${-s * 1.84}z`} fill={cloth} />
          <rect x={x - 20} y={y + 72} width={40} height={26} rx={4} fill="none" stroke={trim} strokeWidth={3} strokeDasharray="6 4" />
        </>
      );
    case 'Suit':
      return (
        <>
          <path d={`M${x - 20} ${y - 16}L${x} ${y + 76}L${x + 20} ${y - 16}Z`} fill="#fffaf0" />
          <path d={`M${x - 22} ${y - 16}L${x - 40} ${y + 14}L${x - 26} ${y + 24}L${x} ${y + 84}L${x - 10} ${y + 20}Z`} fill={trim} opacity={0.9} />
          <path d={`M${x + 22} ${y - 16}L${x + 40} ${y + 14}L${x + 26} ${y + 24}L${x} ${y + 84}L${x + 10} ${y + 20}Z`} fill={trim} opacity={0.9} />
          <path d={`M${x} ${y + 6}l-16 -9v18zl16 -9v18z`} fill={INK} />
          <circle cx={x} cy={y + 104} r={4.5} fill={INK} />
        </>
      );
    case 'Dress':
      return (
        <>
          {[0, 1, 2, 3].flatMap((row) => [-3, -2, -1, 0, 1, 2, 3].map((col) => <circle key={`${row}${col}`} cx={x + col * 28 + (row % 2) * 14} cy={y + 34 + row * 30} r={4.6} fill={trim} />))}
          {[-2, -1, 0, 1, 2].map((at) => (
            <circle key={at} cx={x + at * 14} cy={y - 2 + (2 - Math.abs(at)) * 6} r={11} fill={trim} />
          ))}
        </>
      );
    case 'Overalls':
      return (
        <>
          <path d={`M${x - s * 0.55} ${y + 34}h${s * 1.1}v30l${s * 0.7} 30v90h${-s * 2.5}v-90l${s * 0.7} -30z`} fill={cloth} />
          <path d={`M${x - s * 0.48} ${y + 40}L${x - s * 0.62} ${y - 14}M${x + s * 0.48} ${y + 40}L${x + s * 0.62} ${y - 14}`} stroke={cloth} strokeWidth={13} />
          <circle cx={x - s * 0.48} cy={y + 42} r={5.5} fill="#e8b23a" />
          <circle cx={x + s * 0.48} cy={y + 42} r={5.5} fill="#e8b23a" />
          <rect x={x - 18} y={y + 58} width={36} height={24} rx={4} fill="rgba(0,0,0,.14)" />
        </>
      );
    case 'Jumper':
      return (
        <>
          {[26, 58, 90, 122].map((at) => (
            <path key={at} d={`M${x - 120} ${y + at}${Array.from({ length: 12 }, () => 'l10 -10l10 10').join('')}`} fill="none" stroke={trim} strokeWidth={7} />
          ))}
          <path d={`M${x - 24} ${y - 14}q24 22 48 0l4 10q-28 24 -56 0z`} fill={trim} />
        </>
      );
    case 'Coat':
      return (
        <>
          <path d={`M${x} ${y + 20}V360`} stroke="rgba(0,0,0,.22)" strokeWidth={3} />
          <path d={`M${x - 20} ${y - 18}L${x - 42} ${y + 22}L${x} ${y + 34}L${x + 42} ${y + 22}L${x + 20} ${y - 18}Z`} fill={trim} />
          {[56, 88, 120].flatMap((at) => [-15, 15].map((side) => <circle key={`${at}${side}`} cx={x + side} cy={y + at} r={5} fill={trim} />))}
        </>
      );
    case 'Uniform':
      return (
        <>
          <path d={`M${x} ${y}V360`} stroke="rgba(0,0,0,.22)" strokeWidth={3} />
          <path d={`M${x - 18} ${y - 16}L${x - 26} ${y + 8}L${x} ${y + 14}L${x + 26} ${y + 8}L${x + 18} ${y - 16}Z`} fill={trim} />
          <rect x={x - s - 8} y={y - 2} width={34} height={11} rx={3} fill={trim} />
          <rect x={x + s - 26} y={y - 2} width={34} height={11} rx={3} fill={trim} />
          {[34, 62, 90, 118].map((at) => (
            <circle key={at} cx={x} cy={y + at} r={4.5} fill="#e8b23a" />
          ))}
          <path d={`M${x + s * 0.34} ${y + 34}h24v20l-12 7l-12 -7z`} fill="#e8b23a" />
        </>
      );
  }
}
