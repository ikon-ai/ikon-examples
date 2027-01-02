import { blob, box, buttonEye, card, type Ctx, cutCard, felt, feltBlob, feltBox, marker, patch, seam, shade } from './craft';
import { CARDBOARD, CARDBOARD_LIGHT, CREAM, FOX, GREEN, INK, MOUSE, MUSTARD, RED, SKIN, WOOL } from './palette';

/** How a puppet holds itself in one frame. */
export interface Pose {
  /** How far the mouth is open, 0 to 1. */
  talk: number;
  /** How far the eyelids are down, 0 to 1. */
  blink: number;
  /** Lean to the side, in radians. */
  tilt: number;
  /** How far an arm is raised, 0 to 1. */
  arm: number;
  /** Seconds since the page opened, for what never stops moving. */
  t: number;
}

const DARK_MOUTH = '#3A1512';

function mouth(ctx: Ctx, x: number, y: number, wide: number, talk: number) {
  const open = 2.5 + Math.max(0, talk) * wide * 0.6;
  blob(ctx, x, y + open * 0.4, wide, open);
  ctx.fillStyle = DARK_MOUTH;
  ctx.fill();
  if (talk > 0.3) {
    ctx.save();
    blob(ctx, x, y + open * 0.4, wide, open);
    ctx.clip();
    blob(ctx, x, y + open * 1.1, wide * 0.6, open * 0.6);
    ctx.fillStyle = felt(ctx, RED);
    ctx.fill();
    ctx.restore();
  }
}

function brow(ctx: Ctx, x: number, y: number, long: number, angle: number, thick = 6) {
  ctx.save();
  ctx.translate(x, y);
  ctx.rotate(angle);
  ctx.lineCap = 'round';
  ctx.lineWidth = thick;
  ctx.strokeStyle = INK;
  ctx.beginPath();
  ctx.moveTo(-long / 2, 0);
  ctx.lineTo(long / 2, 0);
  ctx.stroke();
  ctx.restore();
}

/** Cotton wool: a cloud of rounds, each with a little curl drawn on it. */
function wool(ctx: Ctx, spots: number[][]) {
  const material = felt(ctx, WOOL);
  for (const [x, y, r] of spots) {
    blob(ctx, x, y, r, r);
    patch(ctx, material, 5, 'rgba(120,100,70,0.16)');
    ctx.beginPath();
    ctx.arc(x, y, r * 0.55, 0.4, Math.PI * 1.5);
    ctx.arc(x + r * 0.1, y + r * 0.1, r * 0.25, Math.PI * 1.5, Math.PI * 0.4, true);
    ctx.lineWidth = 1.6;
    ctx.strokeStyle = 'rgba(120,100,70,0.35)';
    ctx.stroke();
  }
}

/** Judge Crumble: round, weary, in a wig of cotton wool. The origin is where the robe meets the bench. */
export function judge(ctx: Ctx, pose: Pose) {
  const ink = felt(ctx, INK);
  const skin = felt(ctx, SKIN);
  ctx.save();
  ctx.rotate(pose.tilt);
  feltBox(ctx, ink, -112, -150, 224, 190, 70, 'rgba(255,255,255,0.28)');
  feltBox(ctx, felt(ctx, CREAM), -24, -150, 22, 52, 5, '', 4);
  feltBox(ctx, felt(ctx, CREAM), 2, -150, 22, 52, 5, '', 4);
  ctx.translate(0, -218 - pose.talk * 3);
  ctx.rotate(Math.sin(pose.t * 0.7) * 0.025);
  wool(ctx, [[-70, 10, 26], [70, 10, 26], [-76, 44, 24], [76, 44, 24], [-70, 76, 22], [70, 76, 22]]);
  feltBlob(ctx, skin, 0, 0, 70, 62, 'rgba(150,100,50,0.35)');
  wool(ctx, [[-58, -34, 26], [-30, -54, 28], [0, -60, 30], [30, -54, 28], [58, -34, 26]]);
  buttonEye(ctx, -25, -6, 12, Math.max(0.42, pose.blink), skin, 0.12);
  buttonEye(ctx, 25, -6, 12, Math.max(0.42, pose.blink), skin, -0.12);
  brow(ctx, -27, -25, 30, 0.22, 7);
  brow(ctx, 27, -25, 30, -0.22, 7);
  feltBlob(ctx, felt(ctx, shade(SKIN, -0.1)), 0, 12, 13, 12, '', 4);
  mouth(ctx, 0, 34, 20, pose.talk);
  ctx.restore();
}

/** Sir Percival Puff: tall, puffed up, with a monocle and a moustache like a feather duster. */
export function puff(ctx: Ctx, pose: Pose) {
  const ink = felt(ctx, INK);
  const skin = felt(ctx, SKIN);
  ctx.save();
  ctx.rotate(pose.tilt);

  // The arm that makes the point, behind the body
  ctx.save();
  ctx.translate(58, -150);
  ctx.rotate(-0.5 - pose.arm * 1.7 + Math.sin(pose.t * 9) * 0.05 * pose.arm);
  feltBox(ctx, ink, -14, -4, 28, 100, 13, '', 5);
  feltBlob(ctx, skin, 0, 104, 17, 17, '', 4);
  feltBox(ctx, skin, -5, 110, 10, 30, 5, '', 2);
  ctx.restore();

  feltBox(ctx, ink, -76, -200, 152, 230, 46, 'rgba(255,255,255,0.28)');
  feltBlob(ctx, felt(ctx, MUSTARD), 0, -100, 46, 82, 'rgba(90,50,0,0.4)', 5);
  for (const y of [-140, -105, -70]) {
    feltBlob(ctx, ink, 0, y, 6, 6, '', 2);
  }

  // A bow tie
  ctx.beginPath();
  ctx.moveTo(0, -188);
  ctx.lineTo(-34, -206);
  ctx.lineTo(-34, -170);
  ctx.closePath();
  ctx.moveTo(0, -188);
  ctx.lineTo(34, -206);
  ctx.lineTo(34, -170);
  ctx.closePath();
  patch(ctx, felt(ctx, RED), 4);
  feltBlob(ctx, felt(ctx, shade(RED, -0.15)), 0, -188, 8, 9, '', 2);

  ctx.translate(0, -262 - pose.talk * 3);
  ctx.rotate(-0.04 + Math.sin(pose.t * 0.9) * 0.02);
  feltBlob(ctx, skin, 0, 0, 52, 60, 'rgba(150,100,50,0.35)');
  wool(ctx, [[-18, -56, 17], [8, -62, 20], [30, -50, 15]]);
  buttonEye(ctx, -20, -10, 10, pose.blink, skin);
  buttonEye(ctx, 20, -10, 10, pose.blink, skin);
  brow(ctx, -21, -31, 26, -0.25);
  brow(ctx, 21, -33, 26, 0.3);

  // The monocle, on its string
  blob(ctx, 20, -10, 17, 17);
  ctx.lineWidth = 4;
  ctx.strokeStyle = MUSTARD;
  ctx.stroke();
  ctx.beginPath();
  ctx.moveTo(36, -4);
  ctx.quadraticCurveTo(64, 30, 30, 78);
  ctx.lineWidth = 1.6;
  ctx.stroke();

  mouth(ctx, 0, 40, 15, pose.talk);

  // The moustache: two dusters of wool
  for (const way of [-1, 1]) {
    ctx.save();
    ctx.translate(way * 6, 22);
    ctx.rotate(way * (0.18 + pose.talk * 0.1));
    ctx.beginPath();
    ctx.moveTo(0, -8);
    ctx.quadraticCurveTo(way * 40, -26, way * 74, -6);
    ctx.quadraticCurveTo(way * 48, 22, 0, 10);
    ctx.closePath();
    patch(ctx, felt(ctx, WOOL), 5, 'rgba(120,100,70,0.2)');
    ctx.strokeStyle = 'rgba(120,100,70,0.4)';
    ctx.lineWidth = 1.4;
    for (let i = 1; i < 7; i++) {
      ctx.beginPath();
      ctx.moveTo(way * 4, 1);
      ctx.quadraticCurveTo(way * 30, -14 + i * 4, way * (38 + i * 5), -14 + i * 4.6);
      ctx.stroke();
    }
    ctx.restore();
  }
  feltBlob(ctx, felt(ctx, shade(SKIN, -0.1)), 0, 12, 11, 12, '', 4);
  ctx.restore();
}

/** Ms. Fennel Sly: a fox in a green jacket, with half-closed eyes. */
export function sly(ctx: Ctx, pose: Pose) {
  const fox = felt(ctx, FOX);
  const cream = felt(ctx, CREAM);
  ctx.save();
  ctx.rotate(pose.tilt);

  // The tail swishes behind her
  ctx.save();
  ctx.translate(52, -60);
  ctx.rotate(0.5 + Math.sin(pose.t * 2.2) * 0.2);
  ctx.beginPath();
  ctx.moveTo(0, 0);
  ctx.bezierCurveTo(70, -10, 96, -80, 56, -128);
  ctx.bezierCurveTo(40, -90, 24, -50, -6, -26);
  ctx.closePath();
  patch(ctx, fox, 6);
  ctx.beginPath();
  ctx.moveTo(56, -128);
  ctx.bezierCurveTo(78, -108, 80, -90, 70, -76);
  ctx.bezierCurveTo(60, -94, 52, -104, 56, -128);
  patch(ctx, cream, 2);
  ctx.restore();

  // The arm with her notes
  ctx.save();
  ctx.translate(-56, -130);
  ctx.rotate(0.45 + pose.arm * 1.5 + Math.sin(pose.t * 7) * 0.04 * pose.arm);
  feltBox(ctx, felt(ctx, GREEN), -13, -4, 26, 92, 12, '', 5);
  ctx.save();
  ctx.translate(0, 104);
  ctx.rotate(-0.5);
  box(ctx, -22, -30, 44, 58, 3);
  patch(ctx, CREAM, 4, 'rgba(0,0,0,0.08)');
  ctx.strokeStyle = 'rgba(43,33,26,0.45)';
  ctx.lineWidth = 2;
  for (let i = 0; i < 4; i++) {
    ctx.beginPath();
    ctx.moveTo(-14, -18 + i * 11);
    ctx.lineTo(i === 3 ? 2 : 14, -18 + i * 11);
    ctx.stroke();
  }
  ctx.restore();
  feltBlob(ctx, fox, 0, 94, 15, 15, '', 4);
  ctx.restore();

  feltBox(ctx, felt(ctx, GREEN), -66, -178, 132, 208, 40, 'rgba(255,255,255,0.3)');
  ctx.beginPath();
  ctx.moveTo(-26, -176);
  ctx.lineTo(26, -176);
  ctx.lineTo(0, -108);
  ctx.closePath();
  patch(ctx, cream, 3);
  feltBox(ctx, felt(ctx, INK), -6, -168, 12, 60, 5, '', 2);

  ctx.translate(0, -226 - pose.talk * 3);
  ctx.rotate(0.07 + Math.sin(pose.t * 1.1) * 0.03);
  for (const way of [-1, 1]) {
    ctx.beginPath();
    ctx.moveTo(way * 18, -34);
    ctx.lineTo(way * 50, -84);
    ctx.lineTo(way * 58, -18);
    ctx.closePath();
    patch(ctx, fox, 5);
    ctx.beginPath();
    ctx.moveTo(way * 41, -70);
    ctx.lineTo(way * 50, -84);
    ctx.lineTo(way * 53, -56);
    ctx.closePath();
    ctx.fillStyle = INK;
    ctx.fill();
  }
  ctx.beginPath();
  ctx.moveTo(0, -48);
  ctx.bezierCurveTo(48, -50, 76, -12, 70, 10);
  ctx.bezierCurveTo(50, 22, 22, 50, 0, 54);
  ctx.bezierCurveTo(-22, 50, -50, 22, -70, 10);
  ctx.bezierCurveTo(-76, -12, -48, -50, 0, -48);
  patch(ctx, fox, 10);
  ctx.beginPath();
  ctx.moveTo(0, -6);
  ctx.bezierCurveTo(26, 2, 44, 16, 52, 18);
  ctx.bezierCurveTo(36, 28, 18, 48, 0, 52);
  ctx.bezierCurveTo(-18, 48, -36, 28, -52, 18);
  ctx.bezierCurveTo(-44, 16, -26, 2, 0, -6);
  patch(ctx, cream, 3, 'rgba(120,100,70,0.14)');
  buttonEye(ctx, -24, -12, 10, Math.max(0.5, pose.blink), fox, 0.42);
  buttonEye(ctx, 24, -12, 10, Math.max(0.5, pose.blink), fox, -0.42);
  mouth(ctx, 0, 34, 11, pose.talk);

  // A smirk, when she is not talking
  if (pose.talk < 0.15) {
    ctx.beginPath();
    ctx.moveTo(-14, 34);
    ctx.quadraticCurveTo(4, 42, 18, 28);
    ctx.lineWidth = 2.5;
    ctx.lineCap = 'round';
    ctx.strokeStyle = INK;
    ctx.stroke();
  }
  feltBlob(ctx, felt(ctx, INK), 0, 16, 9, 7, '', 3);
  ctx.restore();
}

/** Dot, the court reporter: a mouse at a typewriter of card. */
export function dot(ctx: Ctx, pose: Pose, typing: number, lines: number) {
  const mouse = felt(ctx, MOUSE);
  ctx.save();
  feltBox(ctx, mouse, -34, -84, 68, 96, 26, 'rgba(255,255,255,0.3)');
  ctx.save();
  ctx.translate(0, -112);
  ctx.rotate(Math.sin(pose.t * 1.3) * 0.04 + typing * Math.sin(pose.t * 20) * 0.03);
  for (const way of [-1, 1]) {
    feltBlob(ctx, mouse, way * 32, -30, 22, 22, '', 5);
    feltBlob(ctx, felt(ctx, CREAM), way * 32, -30, 13, 13, '', 0);
  }
  feltBlob(ctx, mouse, 0, 0, 40, 34, 'rgba(255,255,255,0.3)');
  buttonEye(ctx, -15, -5, 7, pose.blink, mouse);
  buttonEye(ctx, 15, -5, 7, pose.blink, mouse);
  ctx.lineWidth = 2.5;
  ctx.strokeStyle = INK;
  for (const way of [-1, 1]) {
    blob(ctx, way * 15, -5, 12, 12);
    ctx.stroke();
  }
  ctx.beginPath();
  ctx.moveTo(-3, -5);
  ctx.lineTo(3, -5);
  ctx.stroke();
  feltBlob(ctx, felt(ctx, INK), 0, 14, 5, 4, '', 2);
  ctx.lineWidth = 1.2;
  for (const way of [-1, 1]) {
    for (const lift of [-4, 3]) {
      ctx.beginPath();
      ctx.moveTo(way * 8, 15);
      ctx.lineTo(way * 34, 15 + lift);
      ctx.stroke();
    }
  }
  ctx.restore();

  // The paper comes up out of the machine, a line for each thing said and three at most
  const shown = Math.min(lines, 3);
  const paper = 26 + shown * 9;
  box(ctx, -32, -52 - paper, 64, paper + 14, 3);
  patch(ctx, CREAM, 4, 'rgba(0,0,0,0.08)');
  ctx.strokeStyle = 'rgba(43,33,26,0.5)';
  ctx.lineWidth = 2;
  for (let i = 0; i < shown; i++) {
    ctx.beginPath();
    ctx.moveTo(-24, -52 - 8 - i * 9);
    ctx.lineTo(-24 + 30 + (((i + lines) * 37) % 18), -52 - 8 - i * 9);
    ctx.stroke();
  }
  box(ctx, -58, -52, 116, 60, 10);
  cutCard(ctx, card(ctx, CARDBOARD_LIGHT), 8);
  for (let row = 0; row < 2; row++) {
    for (let key = 0; key < 6; key++) {
      const down = typing > 0 && Math.floor(pose.t * 14 + row * 3) % 6 === key ? 3 : 0;
      feltBlob(ctx, felt(ctx, INK), -40 + key * 16 + row * 6, -30 + row * 18 + down, 6, 6, '', down ? 0 : 3);
    }
  }
  for (const way of [-1, 1]) {
    feltBlob(ctx, mouse, way * 30, -42 + (typing > 0 ? Math.max(0, Math.sin(pose.t * 22 + way)) * 8 : 0), 11, 9, '', 3);
  }
  ctx.restore();
}

/** A sock puppet, for a juror or for a side that nobody has taken. */
export function sock(ctx: Ctx, pose: Pose, stripe: string) {
  ctx.save();
  ctx.rotate(pose.tilt + Math.sin(pose.t * 1.7 + stripe.length) * 0.03);
  box(ctx, -34, -150, 68, 180, 34);
  patch(ctx, felt(ctx, CREAM), 8);
  ctx.save();
  box(ctx, -34, -150, 68, 180, 34);
  ctx.clip();
  ctx.fillStyle = felt(ctx, stripe);
  for (let y = -60; y < 40; y += 34) {
    ctx.fillRect(-40, y, 80, 16);
  }
  ctx.fillRect(-40, -156, 80, 26);
  ctx.restore();
  buttonEye(ctx, -15, -110, 9, pose.blink, CREAM);
  buttonEye(ctx, 15, -110, 9, pose.blink, CREAM);
  mouth(ctx, 0, -84, 20, pose.talk);
  ctx.restore();
}

/** A mitten puppet, with its thumb for an arm. */
export function mitten(ctx: Ctx, pose: Pose) {
  const red = felt(ctx, RED);
  ctx.save();
  ctx.rotate(pose.tilt + Math.sin(pose.t * 1.5) * 0.03);
  ctx.save();
  ctx.translate(34, -70);
  ctx.rotate(0.5 - pose.arm * 0.9 + Math.sin(pose.t * 6) * 0.05 * pose.arm);
  feltBox(ctx, red, -4, -40, 30, 56, 15, '', 5);
  ctx.restore();
  feltBox(ctx, red, -40, -150, 80, 160, 40, 'rgba(255,255,255,0.4)');
  box(ctx, -42, -10, 84, 40, 8);
  patch(ctx, felt(ctx, CREAM), 4);
  ctx.strokeStyle = 'rgba(120,100,70,0.35)';
  ctx.lineWidth = 2;
  for (let x = -32; x <= 32; x += 9) {
    ctx.beginPath();
    ctx.moveTo(x, -6);
    ctx.lineTo(x, 28);
    ctx.stroke();
  }
  buttonEye(ctx, -15, -108, 9, pose.blink, red);
  buttonEye(ctx, 15, -108, 9, pose.blink, red);
  mouth(ctx, 0, -80, 16, pose.talk);
  ctx.restore();
}

/** A peg doll for a friend: a wooden head, a felt coat in the colour of their side, and their initial. */
export function peg(ctx: Ctx, pose: Pose, color: string, initial: string, inkOnCoat: string) {
  ctx.save();
  ctx.rotate(pose.tilt + Math.sin(pose.t * 1.4 + initial.charCodeAt(0)) * 0.025);
  feltBox(ctx, felt(ctx, color), -36, -100, 72, 130, 26, inkOnCoat === INK ? 'rgba(60,30,0,0.4)' : 'rgba(255,255,255,0.4)');
  marker(ctx, initial, 0, -40, 44, inkOnCoat);
  ctx.translate(0, -132 - pose.talk * 2);
  feltBlob(ctx, card(ctx, CARDBOARD_LIGHT, false), 0, 0, 34, 34, '', 8);
  blob(ctx, -12, -4, 4.5, 4.5 * (1 - pose.blink * 0.8));
  ctx.fillStyle = INK;
  ctx.fill();
  blob(ctx, 12, -4, 4.5, 4.5 * (1 - pose.blink * 0.8));
  ctx.fill();
  blob(ctx, -20, 8, 6, 4);
  ctx.fillStyle = 'rgba(200,66,59,0.3)';
  ctx.fill();
  blob(ctx, 20, 8, 6, 4);
  ctx.fill();
  if (pose.talk > 0.12) {
    mouth(ctx, 0, 12, 9, pose.talk);
  } else {
    ctx.beginPath();
    ctx.arc(0, 8, 10, 0.2, Math.PI - 0.2);
    ctx.lineWidth = 2.5;
    ctx.lineCap = 'round';
    ctx.strokeStyle = INK;
    ctx.stroke();
  }
  ctx.restore();
}

/** The gavel, far too big: a head of red felt banded with card, on a handle of card. The origin is the hand that holds it. */
export function gavel(ctx: Ctx, angle: number) {
  ctx.save();
  ctx.rotate(angle);
  box(ctx, -12, -190, 24, 210, 10);
  cutCard(ctx, card(ctx, CARDBOARD), 8);
  ctx.translate(0, -200);
  feltBox(ctx, felt(ctx, RED), -120, -62, 240, 124, 26, 'rgba(255,255,255,0.4)', 14);
  for (const x of [-96, 70]) {
    box(ctx, x, -66, 26, 132, 6);
    cutCard(ctx, card(ctx, CARDBOARD_LIGHT), 4);
  }
  ctx.restore();
}

export { seam };
