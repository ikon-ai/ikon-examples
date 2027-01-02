import * as THREE from 'three';
import { INK, PAPER } from './look';
import { COLUMNS, groundAt, isPark, isRiver, middleOf, PLOT, ROWS } from './plan';

const MARGIN = 2.2;
export const WIDE = COLUMNS * PLOT + MARGIN * 2;
export const DEEP = ROWS * PLOT + MARGIN * 2;
const DOTS = 44; // of the picture for one metre

/** The printed map: streets, parks, a river, folds and plots that nobody has visited. */
export function makeGround(): THREE.Group {
  const canvas = document.createElement('canvas');
  canvas.width = WIDE * DOTS;
  canvas.height = DEEP * DOTS;
  const g = canvas.getContext('2d')!;
  g.scale(DOTS, DOTS);
  g.fillStyle = '#e9e2cb';
  g.fillRect(0, 0, WIDE, DEEP);
  g.translate(WIDE / 2, DEEP / 2);

  const half = PLOT * 0.39;
  for (let row = 0; row < ROWS; row++) for (let column = 0; column < COLUMNS; column++) {
    const { x, z } = middleOf(column, row);
    if (isRiver(column, row)) continue;
    g.fillStyle = isPark(column, row) ? '#a9d79a' : PAPER;
    round(g, x - half, z - half, half * 2, half * 2, 0.55);
    g.fill();
    if (isPark(column, row)) {
      g.strokeStyle = '#8fc583';
      g.lineWidth = 0.16;
      g.beginPath();
      g.arc(x, z, 1.05, 0, 7);
      g.stroke();
    } else {
      // The outline of a house that isn't there yet
      g.strokeStyle = '#cfc6a8';
      g.lineWidth = 0.07;
      g.setLineDash([0.28, 0.2]);
      round(g, x - 1.35, z - 1.2, 2.7, 2.1, 0.12);
      g.stroke();
      g.setLineDash([]);
    }
  }

  // The middle of the streets
  g.strokeStyle = '#fffdf6';
  g.lineWidth = 0.1;
  g.setLineDash([0.5, 0.45]);
  for (let row = 0; row < ROWS; row++) line(g, -WIDE / 2, middleOf(0, row).z + PLOT / 2, WIDE / 2, middleOf(0, row).z + PLOT / 2);
  for (let column = 0; column < COLUMNS - 1; column++) line(g, middleOf(column, 0).x + PLOT / 2, -DEEP / 2, middleOf(column, 0).x + PLOT / 2, DEEP / 2);
  g.setLineDash([]);

  river(g);
  compass(g, WIDE / 2 - 3.1, -DEEP / 2 + 3.1);

  // Where the paper was folded, the print is worn
  for (let i = -3; i <= 3; i++) {
    const x = i * PLOT * 1.75;
    if (Math.abs(x) > WIDE / 2) continue;
    const worn = g.createLinearGradient(x - 0.3, 0, x + 0.3, 0);
    worn.addColorStop(0, '#fff0');
    worn.addColorStop(0.5, '#ffffffb0');
    worn.addColorStop(1, '#fff0');
    g.fillStyle = worn;
    g.fillRect(x - 0.3, -DEEP / 2, 0.6, DEEP);
  }
  g.strokeStyle = '#ffffffd0';
  g.lineWidth = 0.7;
  g.strokeRect(-WIDE / 2, -DEEP / 2, WIDE, DEEP);

  const print = new THREE.CanvasTexture(canvas);
  print.colorSpace = THREE.SRGBColorSpace;
  print.anisotropy = 8;

  const top = new THREE.PlaneGeometry(WIDE, DEEP, 140, 1).rotateX(-Math.PI / 2);
  const at = top.getAttribute('position');
  for (let i = 0; i < at.count; i++) at.setY(i, groundAt(at.getX(i)));
  const flat = top.toNonIndexed();
  flat.computeVertexNormals();
  const paper = new THREE.Mesh(flat, new THREE.MeshStandardMaterial({ map: print, roughness: 0.95 }));
  paper.receiveShadow = true;
  paper.castShadow = true;

  // The table takes only the shadow, so that it has the colour of the page
  const table = new THREE.Mesh(new THREE.PlaneGeometry(200, 200).rotateX(-Math.PI / 2), new THREE.ShadowMaterial({ color: '#0c4a46', opacity: 0.3 }));
  table.position.y = -0.55;
  table.receiveShadow = true;

  const group = new THREE.Group();
  group.add(paper, table);
  return group;
}

function round(g: CanvasRenderingContext2D, x: number, y: number, w: number, h: number, r: number) {
  g.beginPath();
  g.roundRect(x, y, w, h, r);
}

function line(g: CanvasRenderingContext2D, x: number, y: number, x2: number, y2: number) {
  g.beginPath();
  g.moveTo(x, y);
  g.lineTo(x2, y2);
  g.stroke();
}

function river(g: CanvasRenderingContext2D) {
  const [left, top] = [-WIDE / 2, -DEEP / 2];
  for (const [width, paint] of [[4.6, '#dff1f2'], [4, '#8fd3ea'], [1.1, '#a9e0f1']] as const) {
    g.strokeStyle = paint;
    g.lineWidth = width;
    g.lineCap = 'round';
    g.beginPath();
    g.moveTo(left - 2, top + 11.2);
    g.bezierCurveTo(left + 5, top + 11.6, left + 4.2, top + 6.4, left + 7.6, top + 5.2);
    g.bezierCurveTo(left + 10, top + 4.4, left + 9.6, top + 1.5, left + 10.6, top - 3);
    g.stroke();
  }
}

function compass(g: CanvasRenderingContext2D, x: number, y: number) {
  g.save();
  g.translate(x, y);
  g.fillStyle = PAPER;
  g.beginPath();
  g.arc(0, 0, 1.75, 0, 7);
  g.fill();
  for (let i = 0; i < 8; i++) {
    g.rotate(Math.PI / 4);
    const long = i % 2 ? 1.4 : 0.8;
    g.fillStyle = i === 7 ? '#e4472f' : INK;
    g.beginPath();
    g.moveTo(0, -long);
    g.lineTo(0.2, 0);
    g.lineTo(-0.2, 0);
    g.fill();
  }
  g.restore();
}
