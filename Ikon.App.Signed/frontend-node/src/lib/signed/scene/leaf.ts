import * as THREE from 'three';

/** The page is 1 wide and this high. */
export const HIGH = 1.4;
const PARTS = 40;

const ease = (t: number) => t * t * (3 - 2 * t);
const clamp = (v: number) => Math.min(1, Math.max(0, v));

/** The shape of one side of a leaf: a strip of paper from the spine (s = 0) to the free edge (s = 1). */
function strip(isBack: boolean) {
  const geometry = new THREE.BufferGeometry();
  const count = (PARTS + 1) * 2;
  const uv = new Float32Array(count * 2);
  const index: number[] = [];
  for (let i = 0; i <= PARTS; i++) {
    const s = i / PARTS;
    const u = isBack ? 1 - s : s;
    uv.set([u, 1, u, 0], i * 4);
    if (i === PARTS) continue;
    const a = i * 2;
    index.push(...(isBack ? [a, a + 2, a + 1, a + 1, a + 2, a + 3] : [a, a + 1, a + 2, a + 1, a + 3, a + 2]));
  }
  geometry.setAttribute('position', new THREE.BufferAttribute(new Float32Array(count * 3), 3));
  geometry.setAttribute('normal', new THREE.BufferAttribute(new Float32Array(count * 3), 3));
  geometry.setAttribute('uv', new THREE.BufferAttribute(uv, 2));
  geometry.setIndex(index);
  return geometry;
}

/** A leaf of the card, which bends when it turns: the hand lifts the free edge, and the rest of the paper follows. */
export class Leaf {
  readonly group = new THREE.Group();
  readonly front = strip(false);
  readonly back = strip(true);
  turn = 0;

  /**
   * @param thick How thick the paper is.
   * @param limp How much the paper bends: a cover less than a page.
   */
  constructor(private readonly thick: number, private readonly limp: number) {}

  /**
   * @param low How high it lies when it is closed.
   * @param high How high it lies when it is turned.
   * @param openness How open the card is. An open card rises a little beside its spine.
   */
  shape(low: number, high: number, openness: number) {
    const t = clamp(this.turn);
    const lead = Math.PI * ease(clamp(t * (1 + this.limp * 0.55)));
    const lag = Math.PI * ease(clamp(t * (1 + this.limp * 0.55) - this.limp * 0.55));
    let x = 0;
    let y = low + (high - low) * ease(t);
    const sides = [this.front, this.back].map((g) => [g.attributes.position as THREE.BufferAttribute, g.attributes.normal as THREE.BufferAttribute] as const);
    for (let i = 0; i <= PARTS; i++) {
      const s = i / PARTS;
      const angle = lag + (lead - lag) * Math.sin((s * Math.PI) / 2);
      if (i > 0) {
        x += Math.cos(angle) / PARTS;
        y += Math.sin(angle) / PARTS;
      }
      const rise = openness * 0.034 * Math.sin(Math.PI * Math.min(1, s * 1.15)) * Math.exp(-2.6 * s) * (1 - Math.sin(angle));
      const [nx, ny] = [-Math.sin(angle), Math.cos(angle)];
      sides.forEach(([position, normal], side) => {
        const out = side === 0 ? 1 : -1;
        for (const [k, z] of [[0, -HIGH / 2], [1, HIGH / 2]]) {
          position.setXYZ(i * 2 + k, x + (nx * this.thick * out) / 2, Math.max(0.001, y + rise + (ny * this.thick * out) / 2), z);
          normal.setXYZ(i * 2 + k, nx * out, ny * out, 0);
        }
      });
    }
    for (const [position, normal] of sides) position.needsUpdate = normal.needsUpdate = true;
    this.front.computeBoundingSphere();
    this.back.computeBoundingSphere();
  }

  dispose() {
    this.front.dispose();
    this.back.dispose();
  }
}
