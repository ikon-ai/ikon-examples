import * as THREE from 'three';
import { clamp, RAD } from '../look';
import { billows, noiseTile, waveTile } from './noise';

/** The colours of the sky for one height of the sun, in degrees above the horizon. */
interface Mood {
  sun: number;
  zenith: string;
  horizon: string;
  /** Around the sun. */
  glow: string;
  glowing: number;
  light: string;
  bright: number;
  /** What comes from the whole sky, and how much. */
  shade: string;
  shaded: number;
  haze: number;
}

const MOODS: Mood[] = [
  { sun: -13, zenith: '#0A1230', horizon: '#1B2A57', glow: '#24376B', glowing: 0.1, light: '#A9C2F6', bright: 0.62, shade: '#34487F', shaded: 0.62, haze: 0.00005 },
  { sun: -4.5, zenith: '#2A3A78', horizon: '#B4748C', glow: '#FF8A5C', glowing: 0.7, light: '#C79AB4', bright: 0.4, shade: '#5C64A0', shaded: 0.6, haze: 0.00007 },
  { sun: 1.5, zenith: '#5B7FC4', horizon: '#F6B9A0', glow: '#FFA15A', glowing: 1.15, light: '#FF9E62', bright: 2.7, shade: '#93A0D6', shaded: 0.78, haze: 0.000085 },
  { sun: 9, zenith: '#4B86D2', horizon: '#F3D3BC', glow: '#FFC47C', glowing: 0.85, light: '#FFCB90', bright: 3.5, shade: '#9DB6E4', shaded: 0.8, haze: 0.00007 },
  { sun: 24, zenith: '#3478CC', horizon: '#CBDDEE', glow: '#FFE9C4', glowing: 0.42, light: '#FFEFD4', bright: 3.7, shade: '#A6C4EC', shaded: 0.84, haze: 0.00005 },
];

/** How high the sun stands, in degrees. */
const sunHeight = (hour: number) => {
  const part = clamp((hour - 5.6) / 14.8, -0.4, 1.4);
  const s = Math.sin(part * Math.PI);
  return s >= 0 ? 51 * s ** 1.35 + 0.6 : s * 42 + 0.6;
};

/** The sun or the moon, the air and the clouds' shadows, as every shader of the world uses them. */
export class Light {
  readonly uniforms = {
    uTime: { value: 0 },
    uSun: { value: new THREE.Vector3(0, 1, 0) },
    uSunLight: { value: new THREE.Color() },
    uZenith: { value: new THREE.Color() },
    uHorizon: { value: new THREE.Color() },
    uGlow: { value: new THREE.Color() },
    uShade: { value: new THREE.Color() },
    uHaze: { value: 0.0001 },
    /** 0 by day, 1 by night. */
    uNight: { value: 0 },
    uNoise: { value: noiseTile() as THREE.Texture },
    uWaves: { value: waveTile() as THREE.Texture },
    uBillows: { value: billows() },
    /** The height below which the land lies in the shadow of the hills. */
    uDark: { value: null as THREE.Texture | null },
    uDrift: { value: new THREE.Vector2() },
    uClouds: { value: 0.45 },
    uShower: { value: new THREE.Vector4(99999, 0, 1500, 0) },
  };

  /** Which hour the picture shows. */
  hour = 6;

  set(hour: number) {
    this.hour = hour;
    const u = this.uniforms;
    const high = sunHeight(hour);
    const at = MOODS.findIndex((m) => m.sun > high);
    const b = MOODS[at < 0 ? MOODS.length - 1 : at];
    const a = at <= 0 ? b : MOODS[at - 1];
    const t = a === b ? 0 : (high - a.sun) / (b.sun - a.sun);
    const mixed = (to: THREE.Color, from: string, into: string, p: number, q: number) => to.set(from).multiplyScalar(p).lerp(new THREE.Color(into).multiplyScalar(q), t);
    const between = (p: number, q: number) => p + (q - p) * t;
    mixed(u.uZenith.value, a.zenith, b.zenith, 1, 1);
    mixed(u.uHorizon.value, a.horizon, b.horizon, 1, 1);
    mixed(u.uGlow.value, a.glow, b.glow, a.glowing, b.glowing);
    mixed(u.uSunLight.value, a.light, b.light, a.bright, b.bright);
    mixed(u.uShade.value, a.shade, b.shade, a.shaded, b.shaded);
    u.uHaze.value = between(a.haze, b.haze);
    u.uNight.value = clamp((-high - 1.5) / 6);

    // The sun comes up a little north of east. When it has gone the moon stands in the south
    const isMoon = high < -5;
    const way = (isMoon ? 165 : 72 + ((hour - 5.6) / 14.8) * 216) * RAD;
    const up = (isMoon ? 38 : Math.max(high, 0.4)) * RAD;
    u.uSun.value.set(Math.sin(way) * Math.cos(up), Math.sin(up), -Math.cos(way) * Math.cos(up));
    // Between the two there is a moment without either
    u.uSunLight.value.multiplyScalar(clamp(Math.abs(high + 5) / 2.5));
  }

  close() {
    [this.uniforms.uNoise, this.uniforms.uWaves, this.uniforms.uBillows].forEach((t) => t.value.dispose());
  }
}

/** The clouds lie between these heights, in metres. */
export const CLOUDS = { low: 640, high: 1080 };

/** The sky, the air and the light, for the fragment shader of everything in the world. */
export const AIR = /* glsl */ `
uniform float uTime;
uniform vec3 uSun;
uniform vec3 uSunLight;
uniform vec3 uZenith;
uniform vec3 uHorizon;
uniform vec3 uGlow;
uniform vec3 uShade;
uniform float uHaze;
uniform float uNight;
uniform sampler2D uNoise;
uniform sampler2D uDark;
uniform vec2 uDrift;
uniform float uClouds;
uniform vec4 uShower;

// The sky in a direction. sharp: with the small bright circle around the sun
vec3 skyAt(vec3 d, float sharp) {
  float h = max(d.y, 0.0);
  float s = max(dot(d, uSun), 0.0);
  float low = exp(-h * 4.5);
  vec3 c = mix(uHorizon, uZenith, 1.0 - exp(-h * 3.3));
  // Away from the sun the horizon is cooler
  c = mix(c, c * vec3(0.82, 0.86, 1.02), low * (0.5 - 0.5 * dot(normalize(d.xz + 1e-5), normalize(uSun.xz + 1e-5))));
  c += uGlow * (pow(s, 4.0) * 0.32 * low + pow(s, 24.0) * 0.4);
  return c + uGlow * sharp * (pow(s, 260.0) * 0.9);
}

float rainAt(vec2 p) {
  return uShower.w * (1.0 - smoothstep(uShower.z * 0.45, uShower.z * 1.15, length(p - uShower.xy)));
}

// How thick the clouds are over a point of the map, 0 to 1
float coverAt(vec2 p) {
  vec2 q = p + uDrift;
  float broad = texture2D(uNoise, q / 15000.0).a;
  float lumps = texture2D(uNoise, q / 5200.0 + 0.37).r;
  float c = broad * 0.55 + lumps * 0.62;
  return clamp((c - (0.93 - uClouds * 0.72)) * 3.4 + rainAt(p) * 0.9, 0.0, 1.0);
}

// How much of the sun comes through to a point: hills and clouds take it away
float openAt(vec3 p) {
  float dark = texture2D(uDark, p.xz / 16384.0 + 0.5).r;
  float hills = smoothstep(-9.0, 9.0, p.y - dark);
  float up = max(uSun.y, 0.16);
  vec2 above = p.xz + uSun.xz / up * max(0.0, 800.0 - p.y);
  return hills * (1.0 - 0.72 * coverAt(above) * step(p.y, 850.0));
}

vec3 lit(vec3 paint, vec3 n, vec3 p) {
  float sun = max(dot(n, uSun), 0.0) * openAt(p);
  vec3 around = uShade * (0.62 + 0.38 * n.y) + uHorizon * 0.12 * (1.0 - n.y);
  return paint * (uSunLight * sun + around);
}

// What is left of a colour after the way to the eye, with the light of the air on the way
vec3 throughAir(vec3 c, vec3 p) {
  vec3 v = p - cameraPosition;
  float far = length(v);
  vec3 d = v / max(far, 0.001);
  float k = d.y * far / 760.0;
  float thick = uHaze * exp(-max(cameraPosition.y, 0.0) / 760.0) * far * (abs(k) < 0.001 ? 1.0 : (1.0 - exp(-k)) / k);
  thick += rainAt(p.xz) * 0.00022 * far;
  vec3 left = exp(-thick * vec3(0.8, 1.0, 1.3));
  vec3 air = skyAt(normalize(vec3(d.x, abs(d.y) * 0.25 + 0.02, d.z)), 0.0);
  return c * left + air * (1.0 - left);
}
`;
