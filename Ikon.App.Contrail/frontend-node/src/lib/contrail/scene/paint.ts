import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import { AIR, type Light } from './light';

/** What a surface is like, in the fourth number of its paint. */
export const MATTE = 0;
export const GLOSS = 1;
/** Glossy, in the colour of the aeroplane it belongs to. */
export const OWN = 2;
/** A window or a lamp that glows by night. */
export const LAMP = 3;

/** A mirrored shape shows its inside, unless the corners of its faces go round the other way. */
function turnFaces(g: THREE.BufferGeometry) {
  for (const name of ['position', 'normal']) {
    const a = g.getAttribute(name);
    for (let i = 0; i < a.count; i += 3) {
      const [x, y, z] = [a.getX(i + 1), a.getY(i + 1), a.getZ(i + 1)];
      a.setXYZ(i + 1, a.getX(i + 2), a.getY(i + 2), a.getZ(i + 2));
      a.setXYZ(i + 2, x, y, z);
    }
  }
}

/** Puts simple shapes together into one with painted corners. */
export class Kit {
  private readonly parts: THREE.BufferGeometry[] = [];

  add(shape: THREE.BufferGeometry, color: string, place: Partial<Record<'x' | 'y' | 'z' | 'rx' | 'ry' | 'rz' | 'sx' | 'sy' | 'sz', number>> = {}, kind = MATTE) {
    const g = shape.index ? shape.toNonIndexed() : shape.clone();
    g.deleteAttribute('uv');
    const m = new THREE.Matrix4().compose(
      new THREE.Vector3(place.x ?? 0, place.y ?? 0, place.z ?? 0),
      new THREE.Quaternion().setFromEuler(new THREE.Euler(place.rx ?? 0, place.ry ?? 0, place.rz ?? 0)),
      new THREE.Vector3(place.sx ?? 1, place.sy ?? 1, place.sz ?? 1),
    );
    g.applyMatrix4(m);
    if (m.determinant() < 0) turnFaces(g);
    const c = new THREE.Color(color);
    const n = g.getAttribute('position').count;
    g.setAttribute('paint', new THREE.BufferAttribute(Float32Array.from({ length: n * 4 }, (_, i) => [c.r, c.g, c.b, kind][i % 4]), 4));
    this.parts.push(g);
    return this;
  }

  build(): THREE.BufferGeometry {
    const all = mergeGeometries(this.parts)!;
    this.parts.forEach((p) => p.dispose());
    return all;
  }
}

/** The material of everything that is not land, sea or sky. */
export function paintMaterial(light: Light, own?: string): THREE.ShaderMaterial {
  return new THREE.ShaderMaterial({
    uniforms: { ...light.uniforms, uOwn: { value: new THREE.Color(own ?? '#ffffff') } },
    vertexShader: /* glsl */ `
attribute vec4 paint;
varying vec4 vPaint;
varying vec3 vNormal2;
varying vec3 vPlace;
varying float vSeed;
void main() {
  mat4 m = modelMatrix;
  vSeed = 0.0;
  #ifdef USE_INSTANCING
  m = m * instanceMatrix;
  vSeed = fract(instanceMatrix[3].x * 0.137 + instanceMatrix[3].z * 0.291);
  #endif
  vec4 w = m * vec4(position, 1.0);
  vPlace = w.xyz;
  vNormal2 = mat3(m) * normal;
  vPaint = paint;
  gl_Position = projectionMatrix * viewMatrix * w;
}`,
    fragmentShader: /* glsl */ `
${AIR}
uniform vec3 uOwn;
varying vec4 vPaint;
varying vec3 vNormal2;
varying vec3 vPlace;
varying float vSeed;
void main() {
  vec3 n = normalize(vNormal2);
  vec3 eye = normalize(cameraPosition - vPlace);
  bool isOwn = abs(vPaint.a - 2.0) < 0.5;
  vec3 paint = isOwn ? vPaint.rgb * uOwn : vPaint.rgb * (0.86 + 0.28 * vSeed);
  vec3 c = lit(paint, n, vPlace);
  if (vPaint.a > 0.5 && vPaint.a < 2.5) {
    float f = 0.05 + 0.75 * pow(1.0 - max(dot(n, eye), 0.0), 5.0);
    c += skyAt(reflect(-eye, n), 0.0) * f + uSunLight * pow(max(dot(n, normalize(uSun + eye)), 0.0), 90.0) * 0.9 * openAt(vPlace);
  }
  if (vPaint.a > 2.5) c += vec3(1.9, 1.12, 0.45) * uNight * step(0.25, vSeed + 0.2);
  gl_FragColor = vec4(throughAir(c, vPlace), 1.0);
}`,
  });
}
