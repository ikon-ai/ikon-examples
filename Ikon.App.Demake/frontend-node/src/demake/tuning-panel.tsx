import { useState } from 'react';
import { ANALOG_CONTROLS, type AnalogGroup, type AnalogParams } from './analog';

/**
 * The bench instrument. These are the adjustment pots inside the case, not a
 * settings menu: the panel is dev-only, nothing it touches rides the wire, and
 * once a preset wins it gets frozen into ANALOG_DEFAULTS and the pots go back
 * to being invisible.
 */
export interface TuningPanelProps {
  params: AnalogParams;
  bypass: boolean;
  onChange: (key: keyof AnalogParams, value: number) => void;
  onBypass: (bypass: boolean) => void;
  onReset: () => void;
  onClose: () => void;
}

const GROUPS: AnalogGroup[] = ['COMPOSITE TUBE', 'VECTOR MONITOR', 'OUTPUT STAGE'];

const PANEL: React.CSSProperties = {
  position: 'absolute',
  top: 0,
  right: 0,
  bottom: 0,
  width: 'min(360px, 100%)',
  overflowY: 'auto',
  background: 'rgba(11, 13, 20, 0.94)',
  borderLeft: '2px solid #343B52',
  color: '#EFECE0',
  font: '11px ui-monospace, "SF Mono", Consolas, monospace',
  padding: '14px 16px 28px',
  zIndex: 40,
};

const BUTTON: React.CSSProperties = {
  font: 'inherit',
  letterSpacing: '0.14em',
  padding: '6px 10px',
  borderRadius: 4,
  border: '2px solid #8B93AC',
  background: 'transparent',
  color: '#EFECE0',
  cursor: 'pointer',
};

export function TuningPanel({ params, bypass, onChange, onBypass, onReset, onClose }: TuningPanelProps) {
  const [copied, setCopied] = useState(false);

  const copyPreset = async () => {
    const body = ANALOG_CONTROLS.map((control) => `  ${control.key}: ${params[control.key]},`).join('\n');

    try {
      await navigator.clipboard.writeText(`export const ANALOG_DEFAULTS: AnalogParams = {\n${body}\n};\n`);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1600);
    } catch {
      // Clipboard access needs a secure context and can simply be refused;
      // the values are still on screen to copy by hand.
      setCopied(false);
    }
  };

  return (
    <div style={PANEL}>
      <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
        <strong style={{ letterSpacing: '0.24em', color: '#E8A427' }}>ANALOG BENCH</strong>
        <button type="button" style={BUTTON} onClick={onClose}>
          CLOSE
        </button>
      </div>

      <p style={{ color: '#8B93AC', lineHeight: 1.5, margin: '10px 0 14px' }}>
        Below the wire. Carts cannot reach any of this — it is the machine between the chips and you.
      </p>

      <div style={{ display: 'flex', gap: 8, marginBottom: 16, flexWrap: 'wrap' }}>
        <button
          type="button"
          style={{
            ...BUTTON,
            borderColor: bypass ? '#E8502F' : '#1FA9B8',
            color: bypass ? '#E8502F' : '#1FA9B8',
          }}
          onClick={() => onBypass(!bypass)}
        >
          {bypass ? 'STAGE BYPASSED' : 'STAGE LIVE'}
        </button>
        <button type="button" style={BUTTON} onClick={onReset}>
          RESET
        </button>
        <button type="button" style={BUTTON} onClick={() => void copyPreset()}>
          {copied ? 'COPIED' : 'COPY PRESET'}
        </button>
      </div>

      {GROUPS.map((group) => (
        <section key={group} style={{ marginBottom: 18 }}>
          <h3
            style={{
              letterSpacing: '0.2em',
              color: '#1FA9B8',
              borderBottom: '1px solid #343B52',
              paddingBottom: 4,
              margin: '0 0 10px',
              fontSize: 11,
            }}
          >
            {group}
          </h3>

          {ANALOG_CONTROLS.filter((control) => control.group === group).map((control) => (
            <label key={control.key} style={{ display: 'block', marginBottom: 11 }} title={control.hint}>
              <span style={{ display: 'flex', justifyContent: 'space-between', gap: 8, marginBottom: 3 }}>
                <span style={{ color: '#A9AEBF', letterSpacing: '0.08em' }}>{control.label}</span>
                <span style={{ color: '#F2B33D' }}>
                  {params[control.key]}
                  {control.unit ? ` ${control.unit}` : ''}
                </span>
              </span>
              <input
                type="range"
                min={control.min}
                max={control.max}
                step={control.step}
                value={params[control.key]}
                onChange={(event) => onChange(control.key, Number(event.target.value))}
                style={{ width: '100%', accentColor: '#E8502F' }}
              />
            </label>
          ))}
        </section>
      ))}
    </div>
  );
}
