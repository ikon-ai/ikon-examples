import { type ReactNode } from 'react';
import { type ChartProps } from './hunch-chart';
import { useWidth } from './use-width';
import { pretty, short, ticks } from './words';

// A bar that can be pressed is a button, and any other is not
function Bar({ label, text, faded, picked, className, onPress, children }: { label: string; text: string; faded: boolean; picked: boolean; className: string; onPress?: (label: string) => void; children: ReactNode }) {
  const name = `${pretty(label, true)}: ${text}`;
  if (!onPress)
    return (
      <div className={className} data-faded={faded || undefined} role="img" aria-label={name}>
        {children}
      </div>
    );
  return (
    <button type="button" className={className} data-faded={faded || undefined} aria-pressed={picked} aria-label={name} onClick={() => onPress(label)}>
      {children}
    </button>
  );
}

export function Bars({ drawing, onPress }: ChartProps) {
  const [{ values, texts }] = drawing.series;
  const most = Math.max(...values.map((v) => Math.abs(v ?? 0)), 1e-9);
  return (
    <div className="hunch-bars">
      {drawing.labels.map((label, i) => (
        <Bar key={label} className="hunch-bar" label={label} text={texts[i]} picked={drawing.picked === label} faded={drawing.picked !== null && drawing.picked !== label} onPress={onPress}>
          <span className="hunch-label">{pretty(label) || 'No name'}</span>
          <span className="hunch-track">
            <i data-below={(values[i] ?? 0) < 0 || undefined} style={{ width: `${(Math.abs(values[i] ?? 0) / most) * 100}%` }} />
          </span>
          <span className="hunch-text">{texts[i]}</span>
        </Bar>
      ))}
    </div>
  );
}

export function Columns({ drawing, unit, onPress }: ChartProps) {
  const [boxRef, width] = useWidth();
  const [{ values, texts }] = drawing.series;
  const high = Math.max(...values.map((v) => v ?? 0), 0);
  const low = Math.min(...values.map((v) => v ?? 0), 0);
  const span = high - low || 1;
  const longest = Math.max(...drawing.labels.map((label) => pretty(label).length));
  // As many names as there is room for, at about seven pixels a letter
  const every = Math.max(1, Math.ceil((drawing.labels.length * (longest * 7 + 8)) / (width || 400)));
  return (
    <div ref={boxRef} className="hunch-columns" style={{ '--count': drawing.labels.length } as React.CSSProperties}>
      <div className="hunch-grid" aria-hidden="true">
        {ticks(low, high).map((tick) => (
          <span key={tick} style={{ bottom: `${((tick - low) / span) * 100}%` }}>
            {short(tick, unit)}
          </span>
        ))}
      </div>
      <div className="hunch-row">
        {drawing.labels.map((label, i) => {
          const value = values[i] ?? 0;
          return (
            <Bar key={label} className="hunch-column" label={label} text={texts[i]} picked={drawing.picked === label} faded={drawing.picked !== null && drawing.picked !== label} onPress={onPress}>
              <i data-below={value < 0 || undefined} style={{ height: `${(Math.abs(value) / span) * 100}%`, bottom: `${((Math.min(value, 0) - low) / span) * 100}%` }} />
              <b style={{ bottom: `${((Math.max(value, 0) - low) / span) * 100}%` }}>
                {texts[i]}
                <small>{pretty(label, true)}</small>
              </b>
            </Bar>
          );
        })}
      </div>
      <div className="hunch-row hunch-names" aria-hidden="true">
        {drawing.labels.map((label, i) => (
          <span key={label}>{i % every === 0 ? pretty(label) : ''}</span>
        ))}
      </div>
    </div>
  );
}
