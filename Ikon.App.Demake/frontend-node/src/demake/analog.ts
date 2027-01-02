/**
 * The analog stage: everything between the chips and the senses.
 *
 * Above the wire the console is exact — carts write registers, the decoder
 * enforces the limits, a frame is reproducible. Below the wire it is a machine:
 * a tube with phosphor and an amplifier with a shared rail. None of this is
 * addressable by a cart from any language, because none of it is on the wire.
 *
 * The knobs exist to FIND the presets, not to ship them. They live in a
 * dev-only panel — adjustment pots inside the case, not a settings menu — and
 * the values that win get frozen into ANALOG_DEFAULTS.
 */
export interface AnalogParams {
  // The composite tube — Mode S goes out through this.
  chromaBleed: number;
  persistence: number;
  halation: number;
  halationRadius: number;
  scanline: number;
  mask: number;
  saturation: number;
  brightness: number;

  // The vector monitor — Mode V goes out through this. Not a look: a deflection
  // amplifier with a slew rate, a spot with a width, and a phosphor with a
  // refresh budget. The brightness behaviour falls out of those three.
  beamSlew: number;
  beamSettle: number;
  beamCurrent: number;
  beamWidth: number;
  beamSaturation: number;
  beamOvershoot: number;
  beamFrameBudget: number;

  // The output stage.
  masterGain: number;
  drive: number;
  sag: number;
  sagRecoveryMs: number;
  slewHz: number;
  resonanceHz: number;
  resonanceDb: number;
  highpassHz: number;
  crushBits: number;
  crushRate: number;
  hiss: number;
}

export type AnalogGroup = 'COMPOSITE TUBE' | 'VECTOR MONITOR' | 'OUTPUT STAGE';

export interface AnalogControl {
  key: keyof AnalogParams;
  label: string;
  group: AnalogGroup;
  min: number;
  max: number;
  step: number;
  unit?: string;
  hint: string;
}

export const ANALOG_DEFAULTS: AnalogParams = {
  chromaBleed: 1.6,
  persistence: 0.3,
  halation: 0.35,
  halationRadius: 2.5,
  scanline: 0.12,
  mask: 0.1,
  saturation: 1.08,
  brightness: 1.06,

  beamSlew: 600,
  beamSettle: 0.02,
  beamCurrent: 1.0,
  beamWidth: 0.5,
  beamSaturation: 3,
  beamOvershoot: 0,
  beamFrameBudget: 25,

  masterGain: 0.22,
  drive: 0.3,
  sag: 0.16,
  sagRecoveryMs: 140,
  slewHz: 7000,
  resonanceHz: 900,
  resonanceDb: 5,
  highpassHz: 140,
  crushBits: 12,
  crushRate: 32000,
  hiss: 0.006,
};

export const ANALOG_CONTROLS: AnalogControl[] = [
  {
    key: 'chromaBleed',
    label: 'CHROMA BLEED',
    group: 'COMPOSITE TUBE',
    min: 0,
    max: 5,
    step: 0.05,
    unit: 'px',
    hint: 'Color smears sideways, brightness stays sharp — the 5x7 font survives because it is a luma edge',
  },
  {
    key: 'persistence',
    label: 'PHOSPHOR PERSISTENCE',
    group: 'COMPOSITE TUBE',
    min: 0,
    max: 0.9,
    step: 0.01,
    hint: 'How long a lit pixel keeps glowing — this is what turns 60 Hz flicker into a color',
  },
  { key: 'halation', label: 'HALATION', group: 'COMPOSITE TUBE', min: 0, max: 1.5, step: 0.01, hint: 'Bright areas bleed light into their dark neighbours' },
  { key: 'halationRadius', label: 'HALATION RADIUS', group: 'COMPOSITE TUBE', min: 0.3, max: 8, step: 0.1, unit: 'px', hint: 'How far that glow reaches' },
  {
    key: 'scanline',
    label: 'SCANLINE',
    group: 'COMPOSITE TUBE',
    min: 0,
    max: 0.6,
    step: 0.01,
    hint: 'Keep this low: scanlines cost brightness and the daylight rule outranks them',
  },
  { key: 'mask', label: 'APERTURE MASK', group: 'COMPOSITE TUBE', min: 0, max: 0.6, step: 0.01, hint: 'Shadow-mask texture; fades itself out below 3x scale to avoid moire' },
  { key: 'saturation', label: 'SATURATION', group: 'COMPOSITE TUBE', min: 0.4, max: 1.8, step: 0.01, hint: 'Chroma gain of the output stage' },
  { key: 'brightness', label: 'BRIGHTNESS', group: 'COMPOSITE TUBE', min: 0.6, max: 1.6, step: 0.01, hint: 'Tube drive' },

  {
    key: 'beamSlew',
    label: 'DEFLECTION SLEW',
    group: 'VECTOR MONITOR',
    min: 40,
    max: 1200,
    step: 10,
    unit: 'px/ms',
    hint: 'How fast the amplifiers can drag the spot. Lower = the beam lingers, everything burns brighter and busy frames start to flicker',
  },
  {
    key: 'beamSettle',
    label: 'VERTEX SETTLE',
    group: 'VECTOR MONITOR',
    min: 0,
    max: 0.2,
    step: 0.002,
    unit: 'ms',
    hint: 'Time the amplifiers need at each corner. This one knob is why short vectors are bright and vertices bead',
  },
  { key: 'beamCurrent', label: 'BEAM CURRENT', group: 'VECTOR MONITOR', min: 0, max: 3, step: 0.02, hint: 'Z-axis drive' },
  {
    key: 'beamSaturation',
    label: 'PHOSPHOR CEILING',
    group: 'VECTOR MONITOR',
    min: 1,
    max: 8,
    step: 0.1,
    hint: 'Where brightness stops rising. Beam current is finite, so a one-pixel stroke saturates instead of blowing out',
  },
  { key: 'beamWidth', label: 'SPOT WIDTH', group: 'VECTOR MONITOR', min: 0.3, max: 6, step: 0.05, unit: 'px', hint: 'Gaussian spot size — there is no hard edge anywhere, which is what stops it reading as neon' },
  {
    key: 'beamOvershoot',
    label: 'CORNER OVERSHOOT',
    group: 'VECTOR MONITOR',
    min: 0,
    max: 3,
    step: 0.05,
    unit: 'px',
    hint: 'The spot carries past a corner before the loop catches it. Characterful at low values, sloppy above about 1',
  },
  {
    key: 'beamFrameBudget',
    label: 'REFRESH BUDGET',
    group: 'VECTOR MONITOR',
    min: 4,
    max: 40,
    step: 0.5,
    unit: 'ms',
    hint: 'Beam time one refresh can hold. A list that outruns it is not drawn faster, it is drawn less often — so a busy screen dims',
  },

  { key: 'masterGain', label: 'MASTER', group: 'OUTPUT STAGE', min: 0, max: 0.6, step: 0.005, hint: 'Output level' },
  {
    key: 'drive',
    label: 'OUTPUT DRIVE',
    group: 'OUTPUT STAGE',
    min: 0,
    max: 1,
    step: 0.01,
    hint: 'Channels share one saturating amplifier — this is where they intermodulate and start interfering with each other',
  },
  {
    key: 'sag',
    label: 'RAIL SAG',
    group: 'OUTPUT STAGE',
    min: 0,
    max: 0.8,
    step: 0.01,
    hint: 'Loud passages pull the supply down and duck everything else — the chip audibly straining',
  },
  { key: 'sagRecoveryMs', label: 'SAG RECOVERY', group: 'OUTPUT STAGE', min: 20, max: 500, step: 5, unit: 'ms', hint: 'How fast the rail comes back — this is the pump' },
  { key: 'slewHz', label: 'SLEW LIMIT', group: 'OUTPUT STAGE', min: 1500, max: 18000, step: 100, unit: 'Hz', hint: 'Square edges round off; this is where warmth actually comes from' },
  { key: 'resonanceHz', label: 'CABINET RESONANCE', group: 'OUTPUT STAGE', min: 150, max: 4000, step: 10, unit: 'Hz', hint: 'The peak every small plastic speaker had' },
  { key: 'resonanceDb', label: 'RESONANCE DEPTH', group: 'OUTPUT STAGE', min: 0, max: 14, step: 0.5, unit: 'dB', hint: 'How pronounced that peak is' },
  { key: 'highpassHz', label: 'HIGHPASS', group: 'OUTPUT STAGE', min: 20, max: 400, step: 5, unit: 'Hz', hint: 'No console had real bass; this is what stops it sounding like a soft synth' },
  { key: 'crushBits', label: 'DAC BITS', group: 'OUTPUT STAGE', min: 4, max: 16, step: 1, hint: 'Converter resolution — the grit' },
  { key: 'crushRate', label: 'DAC RATE', group: 'OUTPUT STAGE', min: 8000, max: 48000, step: 500, unit: 'Hz', hint: 'Sample-and-hold rate; 32 kHz is what the datasheet claims VOX runs at' },
  { key: 'hiss', label: 'NOISE FLOOR', group: 'OUTPUT STAGE', min: 0, max: 0.05, step: 0.001, hint: 'Analog silence is never silent' },
];

// Bump when the parameter set changes shape: stored values from an older tube
// describe a machine that no longer exists, and silently merging them produces
// a console nobody tuned.
const STORAGE_KEY = 'demake64.analog.v4';

export function loadAnalogParams(): AnalogParams {
  try {
    const stored = window.localStorage.getItem(STORAGE_KEY);

    if (!stored) {
      return { ...ANALOG_DEFAULTS };
    }

    const parsed = JSON.parse(stored) as Partial<AnalogParams>;
    const merged = { ...ANALOG_DEFAULTS };

    for (const control of ANALOG_CONTROLS) {
      const value = parsed[control.key];

      if (typeof value === 'number' && Number.isFinite(value)) {
        merged[control.key] = Math.min(control.max, Math.max(control.min, value));
      }
    }

    return merged;
  } catch {
    // A corrupt or unavailable store is not worth a broken console — the
    // defaults are always a valid machine.
    return { ...ANALOG_DEFAULTS };
  }
}

export function saveAnalogParams(params: AnalogParams) {
  try {
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify(params));
  } catch {
    // Private-mode browsers reject writes; losing the bench settings between
    // reloads is a nuisance, not a fault.
  }
}
