// What a remixer changes first: the light, the colours and how the bicycle rides.

/** Late sun from the south-west. Turn is radians from north, clockwise; high is radians above the horizon. */
export const SUN = { turn: 3.95, high: 0.42, color: '#ffd3a0', strength: 4.1 };

export const SKY = { top: '#4f7fbd', middle: '#a9b4d8', low: '#f6bd9c', horizon: '#ffd9a8', glow: '#ffb765' };

export const LIGHT = { above: '#e2d3e0', below: '#c98f6c', strength: 2.35, exposure: 1 };

/** Distance takes the colour of the air, and more of the sun's when looking towards it. */
export const AIR = { color: '#e9c3b0', sunny: '#ffc98c', near: 220, far: 2300 };

export const GROUND = {
  paving: '#b7a894', setts: '#9a8c80', asphalt: '#8b868a', roadSetts: '#978c84', cycle: '#a86a58', grass: '#7f9a45', grassLight: '#a9b356', kerb: '#d9cbb8',
};

export const WATER = { deep: '#1f5570', shallow: '#3b8390' };

/** Radius of a bicycle's wheel, metres. */
export const WHEEL = 0.35;

/** Plaster and brick of the city's houses. */
export const WALLS = ['#e6b86c', '#f0d79a', '#f2e4cb', '#e3a78d', '#d98f6d', '#bcc6a4', '#c9d0d4', '#b8634a', '#a5573f', '#f4ede1', '#c4ae96', '#ecc7a8', '#dcc07f'];
export const ROOFS = ['#7fae9f', '#9d4a3a', '#54525c', '#7d8087', '#3f3d45', '#b0563f', '#6a6f78'];

export const LEAVES = ['#6f9440', '#86a349', '#5d8440', '#a3ad4c', '#c1a645'];

export const RIDE = {
  /** Metres a second. The bicycle never quite stops by itself. */
  rolling: 4.6,
  top: 12.6,
  /** Behind a friend, out of the wind. */
  draft: 2.6,
  grass: 0.78,
  push: 6.2,
  brake: 13,
  /** How fast it turns, radians a second, when slow and at top speed. */
  turnSlow: 2,
  turnFast: 1.12,
  hop: 4.3,
  gravity: 12.5,
};

export const CAMERA = { behind: 4.7, above: 2.15, ahead: 4.2, angle: 62, rush: 16 };
