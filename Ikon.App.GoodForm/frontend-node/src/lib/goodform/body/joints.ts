/** The joints the rules use, in the order of the wire (Rules/Body.cs). Left joints have odd numbers and the right one follows each. */
export const JOINTS = 17;

export const NOSE = 0;
export const L_SHOULDER = 1;
export const R_SHOULDER = 2;
export const L_HIP = 7;
export const R_HIP = 8;

/** Where each joint is among the 33 points of MediaPipe's pose model. */
export const FROM_MEDIAPIPE = [0, 11, 12, 13, 14, 15, 16, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32];

/** The lines of the drawn body, as pairs of joints. */
export const BONES: [number, number][] = [
  [1, 2],
  [7, 8],
  [1, 3],
  [3, 5],
  [2, 4],
  [4, 6],
  [1, 7],
  [2, 8],
  [7, 9],
  [9, 11],
  [8, 10],
  [10, 12],
  [11, 13],
  [13, 15],
  [11, 15],
  [12, 14],
  [14, 16],
  [12, 16],
];

/** The same joint on the other side of the body. */
export const mirror = (joint: number) => (joint === NOSE ? joint : joint % 2 === 1 ? joint + 1 : joint - 1);

/** A joint counts as seen from here on, as in the rules. */
export const SEEN_ENOUGH = 0.5;

/** One frame of joints in metres: x to the right of the picture, y down, z away from the camera, from the middle of the hips. */
export interface Body {
  /** x, y, z for each joint. */
  at: Float32Array;
  /** How sure the tracker is of each joint, 0 to 1. */
  seen: Float32Array;
}

const POINT_BYTES = JOINTS * 6 + JOINTS;
const FRAME_BYTES = 2 + POINT_BYTES;

/** The points of one frame as the server reads them: 16-bit millimetres, then a byte for how well each joint is seen. */
export function packBody(body: Body): Uint8Array {
  const bytes = new Uint8Array(POINT_BYTES);
  const view = new DataView(bytes.buffer);
  for (let j = 0; j < JOINTS; j++) {
    for (let k = 0; k < 3; k++) view.setInt16(j * 6 + k * 2, Math.max(-32768, Math.min(32767, Math.round(body.at[j * 3 + k] * 1000))), true);
    bytes[JOINTS * 6 + j] = Math.max(0, Math.min(255, Math.round(body.seen[j] * 255)));
  }
  return bytes;
}

export interface Clip {
  /** Seconds from the first frame. */
  times: number[];
  bodies: Body[];
  seconds: number;
}

/** Frames as Track.Encode writes them, from base64. An empty text gives no frames. */
export function readClip(base64: string): Clip {
  const clip: Clip = { times: [], bodies: [], seconds: 0 };
  if (!base64) return clip;
  const text = atob(base64);
  const bytes = Uint8Array.from(text, (c) => c.charCodeAt(0));
  if (bytes.length % FRAME_BYTES !== 0) return clip;
  const view = new DataView(bytes.buffer);
  let t = 0;
  for (let at = 0; at < bytes.length; at += FRAME_BYTES) {
    t += view.getUint16(at, true) / 1000;
    const body: Body = { at: new Float32Array(JOINTS * 3), seen: new Float32Array(JOINTS) };
    for (let j = 0; j < JOINTS; j++) {
      for (let k = 0; k < 3; k++) body.at[j * 3 + k] = view.getInt16(at + 2 + j * 6 + k * 2, true) / 1000;
      body.seen[j] = bytes[at + 2 + JOINTS * 6 + j] / 255;
    }
    clip.times.push(t);
    clip.bodies.push(body);
  }
  clip.seconds = t;
  return clip;
}

/** The body at a moment of a clip, between the two frames around it. */
export function bodyAt(clip: Clip, seconds: number, into: Body): { body: Body; index: number } | null {
  const n = clip.times.length;
  if (n === 0) return null;
  let i = 0;
  while (i < n - 1 && clip.times[i + 1] <= seconds) i++;
  const next = Math.min(n - 1, i + 1);
  const span = clip.times[next] - clip.times[i];
  const k = span > 0 ? Math.max(0, Math.min(1, (seconds - clip.times[i]) / span)) : 0;
  const [a, b] = [clip.bodies[i], clip.bodies[next]];
  for (let j = 0; j < JOINTS * 3; j++) into.at[j] = a.at[j] + (b.at[j] - a.at[j]) * k;
  for (let j = 0; j < JOINTS; j++) into.seen[j] = Math.min(a.seen[j], b.seen[j]);
  return { body: into, index: i };
}

export const newBody = (): Body => ({ at: new Float32Array(JOINTS * 3), seen: new Float32Array(JOINTS) });
