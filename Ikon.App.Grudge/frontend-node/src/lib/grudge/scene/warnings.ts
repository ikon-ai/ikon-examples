import * as THREE from 'three';
import * as K from '../kit';
import { BOSS, PILLARS, RATE } from '../rules/move';
import type { Attack } from '../snapshot';

const MOST = 8;

/** Shows on the floor where he will strike: a white edge at once, and a colour that has filled it when he does. */
export class Warnings {
  readonly mesh: THREE.Mesh<THREE.CircleGeometry, THREE.ShaderMaterial>;
  private readonly slots = Array.from({ length: MOST }, () => ({ how: new THREE.Vector4(), where: new THREE.Vector4(), from: new THREE.Vector4() }));

  constructor() {
    this.mesh = new THREE.Mesh(
      new THREE.CircleGeometry(22, 96).rotateX(-Math.PI / 2),
      new THREE.ShaderMaterial({
        transparent: true,
        depthWrite: false,
        polygonOffset: true,
        polygonOffsetFactor: -4,
        uniforms: {
          uHow: { value: this.slots.map((s) => s.how) },
          uWhere: { value: this.slots.map((s) => s.where) },
          uFrom: { value: this.slots.map((s) => s.from) },
          uPillars: { value: PILLARS.map((p) => new THREE.Vector3(p.x, p.z, 0)) },
          uTime: { value: 0 },
        },
        vertexShader: 'varying vec2 vAt; void main() { vAt = position.xz; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
        fragmentShader: FRAGMENT,
      }),
    );
    this.mesh.position.y = 0.05;
    this.mesh.renderOrder = 1;
  }

  show(attacks: Attack[], step: number, pillars: number, time: number) {
    const u = this.mesh.material.uniforms;
    u.uTime.value = time;
    PILLARS.forEach((p, i) => (u.uPillars.value as THREE.Vector3[])[i].setZ((pillars & (1 << i)) !== 0 ? p.r : 0));
    this.slots.forEach((slot, i) => {
      const a = attacks[i];
      if (!a || step < a.start) {
        slot.how.x = -1;
        return;
      }
      const t = step - K.strikesAt(a);
      const wind = Math.max(0, Math.min(1, (step - a.start) / a.warn));
      const second = a.kind === K.SLAP && a.side !== 0 ? Math.min(1, (step - a.start) / (a.warn + K.secondSlap(a))) : -1;
      slot.how.set(a.kind, wind, t, a.kind === K.CURLERS ? a.id : second);
      slot.where.set(a.x, a.z, a.x2, a.z2);
      const angle = a.kind === K.SPRAY ? K.sprayAngle(a, t) : a.kind === K.SWEEP ? K.sweepAngle(a, t) : K.secondSlap(a) / RATE;
      slot.from.set(a.fromX, a.fromZ, a.angle, angle);
    });
  }

  close() {
    this.mesh.geometry.dispose();
    this.mesh.material.dispose();
  }
}

const f = (n: number) => n.toFixed(4);

const FRAGMENT = /* glsl */ `
varying vec2 vAt;
uniform vec4 uHow[${MOST}];
uniform vec4 uWhere[${MOST}];
uniform vec4 uFrom[${MOST}];
uniform vec3 uPillars[3];
uniform float uTime;
const vec3 HOT = vec3(0.86, 0.02, 0.2);
const vec3 COLD = vec3(0.16, 0.62, 0.95);
const vec3 SWEET = vec3(0.86, 0.12, 0.62);
vec4 pile = vec4(0.0);
void over(vec3 c, float a) {
  a = clamp(a, 0.0, 1.0);
  pile.rgb = mix(pile.rgb, c, a / max(0.0001, a + pile.a * (1.0 - a)));
  pile.a = a + pile.a * (1.0 - a);
}
float turn(float a) { return mod(a + 3.14159265, 6.2831853) - 3.14159265; }
/** d: how far outside. g: 0 to 1, the order in which it fills. p: how far it has filled. gone: seconds since it struck. */
void mark(float d, float g, float p, float gone, vec3 color) {
  float soft = fwidth(d) + 0.01;
  float inside = 1.0 - smoothstep(0.0, soft, d);
  float edge = 1.0 - smoothstep(0.1, 0.1 + soft, abs(d + 0.12));
  float shows = gone > 0.0 ? exp(-gone * 7.0) : 1.0;
  float filled = 1.0 - smoothstep(p, p + 0.02, g);
  over(color, inside * (0.34 + 0.5 * filled) * shows);
  float beat = p > 0.72 && gone <= 0.0 ? 0.5 + 0.5 * sin(uTime * 42.0) : 0.0;
  over(vec3(1.0), (edge * 0.95 + inside * beat * 0.22) * shows);
  if (gone > 0.0) over(vec3(1.0, 0.95, 0.85), inside * exp(-gone * 16.0) * 0.8);
}
bool isShaded(vec2 from, vec2 at) {
  vec2 way = at - from;
  float l = dot(way, way);
  for (int i = 0; i < 3; i++) {
    if (uPillars[i].z <= 0.0) continue;
    float k = dot(uPillars[i].xy - from, way) / l;
    if (k > 0.0 && k < 1.0 && length(from + way * k - uPillars[i].xy) < uPillars[i].z + 0.35) return true;
  }
  return false;
}
void main() {
  for (int i = 0; i < ${MOST}; i++) {
    vec4 how = uHow[i];
    if (how.x < -0.5) continue;
    vec4 at = uWhere[i];
    vec4 from = uFrom[i];
    int kind = int(how.x + 0.5);
    float gone = how.z / ${f(RATE)};
    vec2 to = vAt - from.xy;
    float r = length(to);
    float a = atan(to.x, to.y);
    if (kind == ${K.SLAP}) {
      float d = length(vAt - at.xy);
      mark(d - ${f(K.SLAP_RADIUS)}, d / ${f(K.SLAP_RADIUS)}, how.y, gone, HOT);
      if (how.w >= 0.0) {
        float e = length(vAt - at.zw);
        mark(e - ${f(K.SECOND_RADIUS)}, e / ${f(K.SECOND_RADIUS)}, how.w, max(0.0, gone - from.w), HOT);
      }
    } else if (kind == ${K.SWEEP}) {
      float off = turn(a - from.z);
      float wide = ${f(K.SWEEP_TURN / 2 + 0.16)};
      float d = max(r - ${f(K.SWEEP_REACH)}, (abs(off) - wide) * r);
      float side = sign(turn(from.z - from.w) + 0.0001);
      float g = how.z > 0.0 ? 2.0 : r / ${f(K.SWEEP_REACH)};
      mark(d, g, how.y, 0.0, HOT);
      if (how.z >= 0.0 && d < 0.0) over(vec3(1.0, 0.95, 0.85), 0.8 * smoothstep(0.34, 0.0, abs(turn(a - from.w))));
    } else if (kind == ${K.STOMP}) {
      if (how.z < 0.0) {
        float d = abs(r - ${f(BOSS + 1.5)}) - 1.5;
        mark(d, (r - ${f(BOSS)}) / 3.0, how.y, 0.0, HOT);
        // It will run outwards, and these show the way
        float w = fract((r - uTime * 7.0) / 4.0);
        over(vec3(1.0), smoothstep(0.86, 0.95, w) * step(${f(BOSS + 3)}, r) * how.y * 0.4 * smoothstep(20.0, 9.0, r));
      } else {
        float ring = ${f(BOSS)} + 15.0 * gone;
        over(HOT, (1.0 - smoothstep(0.7, 0.9, abs(r - ring))) * 0.75);
        over(vec3(1.0), 1.0 - smoothstep(0.06, 0.16, abs(abs(r - ring) - 0.86)));
      }
    } else if (kind == ${K.COMB}) {
      vec2 way = vec2(sin(from.z), cos(from.z));
      float along = dot(to, way);
      float across = abs(dot(to, vec2(way.y, -way.x)));
      float reach = at.z > 0.0 ? at.z + 1.0 : 30.0;
      float d = max(across - 1.9, max(along - reach, -along));
      mark(d, along / min(reach, 21.0), how.y, how.z > 100.0 ? (how.z - 100.0) / 30.0 : 0.0, HOT);
    } else if (kind == ${K.PERFUME}) {
      float d = length(vAt - at.xy);
      float still = how.z < 0.0 ? 0.0 : max(0.0, how.z - ${f(K.CLOUD_STEPS)}) / 60.0;
      mark(d - ${f(K.CLOUD_RADIUS)}, how.z < 0.0 ? d / ${f(K.CLOUD_RADIUS)} : 0.0, how.y, still, SWEET);
    } else if (kind == ${K.MIRROR}) {
      // Outside this line the mirror sends everything back
      float d = ${f(K.FAR_AWAY)} - r;
      float dash = step(0.35, fract(a * 9.5 + uTime * 0.4));
      over(COLD, step(d, 0.0) * how.y * (0.2 + 0.1 * sin(r * 3.0 - uTime * 6.0)));
      over(vec3(1.0), (1.0 - smoothstep(0.1, 0.2, abs(d))) * dash * how.y);
    } else if (kind == ${K.SPRAY}) {
      if (!isShaded(from.xy, vAt) && r > ${f(BOSS)}) {
        float off = abs(turn(a - from.z));
        float d = (off - ${f(K.SPRAY_TURN / 2)}) * r;
        if (how.z < 0.0) mark(d, r / 21.0, how.y, 0.0, HOT);
        else {
          over(HOT, step(d, 0.0) * 0.16);
          float jet = abs(turn(a - from.w));
          over(HOT, (1.0 - smoothstep(0.07, 0.09, jet)) * 0.8);
          over(vec3(1.0), 1.0 - smoothstep(0.02, 0.05, jet));
        }
      }
    } else if (kind == ${K.FLOP}) {
      float d = length(vAt - at.xy);
      mark(d - ${f(K.FLOP_RADIUS)}, d / ${f(K.FLOP_RADIUS)}, how.y, gone, HOT);
    } else if (kind == ${K.CURLERS}) {
      for (int k = 0; k < ${K.CURLER_COUNT}; k++) {
        float n = float(k);
        float w = how.w * 1.7 + n * 2.399963;
        float far = k == 0 ? 0.0 : 1.6 + 2.4 * sqrt(n);
        float d = length(vAt - at.xy - vec2(sin(w), cos(w)) * far);
        float late = how.z - n * ${f(K.CURLER_EVERY)};
        float p = clamp(1.0 + late / 66.0, 0.0, 1.0);
        mark(d - ${f(K.CURLER_RADIUS)}, d / ${f(K.CURLER_RADIUS)}, p, max(0.0, late / 60.0), HOT);
      }
    } else {
      float d = length(vAt - at.xy);
      mark(d - ${f(K.RETURN_RADIUS)}, d / ${f(K.RETURN_RADIUS)}, how.y, gone, COLD);
    }
  }
  if (pile.a < 0.004) discard;
  gl_FragColor = vec4(pile.rgb * 0.95, pile.a);
}`;
