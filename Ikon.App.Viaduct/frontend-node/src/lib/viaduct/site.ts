import * as THREE from 'three';

// The real place, built once: the ground with a map painted on it, and every building in one mesh.
// The site's metres run east (x) and north (y). In the scene X is east, Y is up and Z is south.

export type Pt = [number, number];

interface Way {
  cls: string;
  w?: number;
  tunnel?: boolean;
  pts: Pt[];
}

interface Area {
  kind?: string;
  w?: number;
  rings?: Pt[][];
  holes?: Pt[][];
  line?: Pt[];
}

interface Building {
  h: number;
  base?: number;
  heritage?: boolean;
  rings: Pt[][];
}

interface SiteData {
  size: { w: number; h: number };
  terrain: { cell: number; cols: number; rows: number };
  buildings: Building[];
  roads: Way[];
  rails: Way[];
  water: Area[];
  parks: Area[];
  protected: Area[];
}

const PAPER = '#f4efe7';
const WATER = '#bfd0d6';
const WALL = new THREE.Color('#fbf8f2');
const HERITAGE = new THREE.Color('#e9cdb4');
const IN_THE_WAY = new THREE.Color('#e0604a');

export class Site {
  private constructor(
    readonly data: SiteData,
    private readonly heights: Float32Array,
  ) {}

  static async load(): Promise<Site> {
    const [data, heights] = await Promise.all([fetch('/site/site.json'), fetch('/site/terrain.bin')]);
    if (!data.ok || !heights.ok) throw new Error('The site did not load');
    return new Site((await data.json()) as SiteData, new Float32Array(await heights.arrayBuffer()));
  }

  toScene(x: number, y: number, z: number): THREE.Vector3 {
    return new THREE.Vector3(x - this.data.size.w / 2, z, this.data.size.h / 2 - y);
  }

  fromScene(p: THREE.Vector3): Pt {
    return [p.x + this.data.size.w / 2, this.data.size.h / 2 - p.z];
  }

  ground(x: number, y: number): number {
    const { cell, cols, rows } = this.data.terrain;
    const fx = Math.min(Math.max(x / cell - 0.5, 0), cols - 1.001);
    const fy = Math.min(Math.max(y / cell - 0.5, 0), rows - 1.001);
    const c = Math.floor(fx);
    const r = Math.floor(fy);
    const [tx, ty] = [fx - c, fy - r];
    const at = (col: number, row: number) => this.heights[row * cols + col];
    return (at(c, r) * (1 - tx) + at(c + 1, r) * tx) * (1 - ty) + (at(c, r + 1) * (1 - tx) + at(c + 1, r + 1) * tx) * ty;
  }

  buildGround(): THREE.Mesh {
    const { cell, cols, rows } = this.data.terrain;
    const { w, h } = this.data.size;
    // Every second height is enough for the shape; the painted map shows the detail
    const step = 2;
    const nc = Math.floor((cols - 1) / step) + 1;
    const nr = Math.floor((rows - 1) / step) + 1;
    const positions = new Float32Array(nc * nr * 3);
    const uvs = new Float32Array(nc * nr * 2);
    const index: number[] = [];

    for (let r = 0; r < nr; r++) {
      for (let c = 0; c < nc; c++) {
        const i = r * nc + c;
        const x = (c * step + 0.5) * cell;
        const y = (r * step + 0.5) * cell;
        this.toScene(x, y, Math.max(this.heights[r * step * cols + c * step], -1)).toArray(positions, i * 3);
        uvs[i * 2] = x / w;
        uvs[i * 2 + 1] = y / h;
        if (r < nr - 1 && c < nc - 1) index.push(i, i + 1, i + nc, i + 1, i + nc + 1, i + nc);
      }
    }

    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.BufferAttribute(positions, 3));
    geometry.setAttribute('uv', new THREE.BufferAttribute(uvs, 2));
    geometry.setIndex(index);
    geometry.computeVertexNormals();
    const mesh = new THREE.Mesh(geometry, new THREE.MeshStandardMaterial({ map: this.paintMap(), roughness: 1 }));
    mesh.receiveShadow = true;
    return mesh;
  }

  private paintMap(): THREE.CanvasTexture {
    const { size } = this.data;
    const scale = 0.5; // pixels per metre
    const canvas = document.createElement('canvas');
    canvas.width = Math.round(size.w * scale);
    canvas.height = Math.round(size.h * scale);
    const g = canvas.getContext('2d')!;
    g.fillStyle = PAPER;
    g.fillRect(0, 0, canvas.width, canvas.height);

    const trace = (points: Pt[], close: boolean) => {
      points.forEach(([x, y], i) => (i === 0 ? g.moveTo(x * scale, canvas.height - y * scale) : g.lineTo(x * scale, canvas.height - y * scale)));
      if (close) g.closePath();
    };
    const fill = (rings: Pt[][], color: string) => {
      g.beginPath();
      rings.forEach((ring) => trace(ring, true));
      g.fillStyle = color;
      g.fill('evenodd');
    };
    const stroke = (points: Pt[], color: string, width: number) => {
      g.beginPath();
      trace(points, false);
      g.strokeStyle = color;
      g.lineWidth = width;
      g.stroke();
    };

    g.lineCap = 'round';
    g.lineJoin = 'round';
    this.data.parks.forEach((park) => fill(park.rings ?? [], '#e2e4d0'));
    // Reserves only: the bird bay is mostly water, and is marked over it below
    this.data.protected.filter((a) => a.kind === 'reserve').forEach((a) => fill(a.rings ?? [], '#d5dec4'));

    for (const water of this.data.water) {
      if (water.rings) fill([...water.rings, ...(water.holes ?? [])], WATER);
      if (water.line) stroke(water.line, WATER, Math.max(1, (water.w ?? 4) * scale));
    }

    const small = new Set(['service', 'cycleway', 'pedestrian']);
    const ways = this.data.roads.filter((road) => !road.tunnel);
    for (const road of [...ways.filter((r) => small.has(r.cls)), ...ways.filter((r) => !small.has(r.cls))]) {
      stroke(road.pts, small.has(road.cls) ? '#ebe3d6' : '#ddd2c2', Math.max(1, (road.w ?? 6) * scale * 0.9));
    }
    this.data.rails.filter((rail) => !rail.tunnel).forEach((rail) => stroke(rail.pts, '#b3a594', 1.6));

    for (const area of this.data.protected.filter((a) => a.kind === 'natura')) {
      fill(area.rings ?? [], 'rgba(116, 150, 98, 0.26)');
      g.setLineDash([9, 7]);
      (area.rings ?? []).forEach((ring) => stroke([...ring, ring[0]], '#6f8f5c', 2));
      g.setLineDash([]);
    }

    const texture = new THREE.CanvasTexture(canvas);
    texture.colorSpace = THREE.SRGBColorSpace;
    texture.anisotropy = 8;
    return texture;
  }

  buildBuildings(): Buildings {
    const positions: number[] = [];
    const starts: number[] = [];

    for (const building of this.data.buildings) {
      starts.push(positions.length / 3);
      const base = Math.max(building.base ?? 0, 0);
      const push = (p: Pt, z: number) => positions.push(...this.toScene(p[0], p[1], z).toArray());

      for (const ring of building.rings.filter((r) => r.length > 2)) {
        // One direction for every ring, so that all walls face outwards
        const outline = THREE.ShapeUtils.isClockWise(ring.map(([x, y]) => new THREE.Vector2(x, y))) ? [...ring].reverse() : ring;
        outline.forEach((p, i) => {
          const q = outline[(i + 1) % outline.length];
          push(p, base - 2);
          push(q, base - 2);
          push(q, base + building.h);
          push(p, base - 2);
          push(q, base + building.h);
          push(p, base + building.h);
        });
        for (const triangle of THREE.ShapeUtils.triangulateShape(outline.map(([x, y]) => new THREE.Vector2(x, y)), [])) {
          triangle.forEach((k) => push(outline[k], base + building.h));
        }
      }
    }
    starts.push(positions.length / 3);

    const geometry = new THREE.BufferGeometry();
    geometry.setAttribute('position', new THREE.Float32BufferAttribute(positions, 3));
    geometry.setAttribute('color', new THREE.Float32BufferAttribute(new Float32Array(positions.length), 3));
    geometry.computeVertexNormals();
    const mesh = new THREE.Mesh(geometry, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.95, side: THREE.DoubleSide }));
    mesh.castShadow = true;
    mesh.receiveShadow = true;
    return new Buildings(mesh, starts, this.data.buildings);
  }
}

export class Buildings {
  private marked = new Set<number>();
  private flat = false;
  private readonly standing: Float32Array;

  constructor(
    readonly mesh: THREE.Mesh,
    private readonly starts: number[],
    private readonly buildings: Building[],
  ) {
    this.standing = Float32Array.from(mesh.geometry.getAttribute('position').array);
    buildings.forEach((_, i) => this.paint(i, false));
  }

  /** While someone rides the line, the buildings it runs through lie flat, or the ride would go through their rooms. */
  flatten(flat: boolean) {
    this.flat = flat;
    this.mark([...this.marked]);
  }

  /** Shows the buildings a line runs through. */
  mark(inTheWay: number[]) {
    const next = new Set(inTheWay);
    this.marked.forEach((i) => !next.has(i) && this.paint(i, false));
    next.forEach((i) => this.paint(i, true));
    this.marked = next;
    this.mesh.geometry.getAttribute('position').needsUpdate = true;
    this.mesh.geometry.getAttribute('color').needsUpdate = true;
  }

  private paint(i: number, inTheWay: boolean) {
    const color = inTheWay ? IN_THE_WAY : this.buildings[i].heritage ? HERITAGE : WALL;
    const colors = this.mesh.geometry.getAttribute('color') as THREE.BufferAttribute;
    const positions = this.mesh.geometry.getAttribute('position') as THREE.BufferAttribute;
    const lowest = Math.max(this.buildings[i].base ?? 0, 0) - 1;
    for (let v = this.starts[i]; v < this.starts[i + 1]; v++) {
      colors.setXYZ(v, color.r, color.g, color.b);
      const y = this.standing[v * 3 + 1];
      positions.setY(v, inTheWay && this.flat ? Math.min(y, lowest) : y);
    }
  }
}
