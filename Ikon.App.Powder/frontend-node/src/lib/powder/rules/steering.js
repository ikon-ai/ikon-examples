// Turns a body seen by the camera into steering. It gets the 33 points of a pose, about 30 times a second,
// and knows nothing of cameras or models, so the tests can play it any movement.
//
// The picture is not mirrored: a person's own right is at the left of the picture.

const NOSE = 0;
const SHOULDERS = [11, 12];
const WRISTS = [15, 16];
const HIPS = [23, 24];
const ANKLES = [27, 28];

export const FEEL = {
  standStill: 1.7, // seconds of standing still that set what upright means
  crooked: 9, // degrees of leaning that can't be upright, so standing still like that sets nothing
  fullLean: 19, // degrees of leaning that turn as hard as possible
  deadLean: 2.2, // degrees that do nothing, because nobody stands perfectly straight
  fullCrouch: 0.5, // how far the hips sink for a full crouch, in lengths of the upper body
  jumpSpeed: 1.5, // how quickly the hips have to rise, in lengths of the upper body per second
  forget: 0.3, // seconds without a body before the board straightens
};

const clamp = (v, low, high) => (v < low ? low : v > high ? high : v);
const mix = (a, b, t) => a + (b - a) * t;

/** The One Euro filter: smooth when still, quick when moving. */
export function oneEuro(slowest, quickness) {
  let value = null;
  let speed = 0;
  const weight = (cutoff, dt) => 1 / (1 + 1 / (2 * Math.PI * cutoff * dt));
  return {
    next(raw, dt) {
      if (value === null) return (value = raw);
      speed = mix(speed, (raw - value) / dt, weight(1.5, dt));
      return (value = mix(value, raw, weight(slowest + quickness * Math.abs(speed), dt)));
    },
    reset() {
      value = null;
      speed = 0;
    },
  };
}

const middle = (points, [a, b], aspect) => ({
  x: ((points[a].x + points[b].x) / 2) * aspect,
  y: (points[a].y + points[b].y) / 2,
  sure: Math.min(points[a].visibility ?? 1, points[b].visibility ?? 1),
});

const isInside = (p, aspect) => p.x > 0.02 && p.x < aspect - 0.02 && p.y > 0.01 && p.y < 0.99;

export function createSteering() {
  const leanFilter = oneEuro(1.3, 0.9);
  const crouchFilter = oneEuro(1.6, 1.2);
  const hipFilter = oneEuro(5, 2);
  const armFilters = [oneEuro(2, 1), oneEuro(2, 1)];

  let upright = null; // what standing still looks like
  let held = [];
  let last = 0;
  let lastSeen = -10;
  let lastHip = null;
  let deepest = 0;
  let lastJump = -10;
  const out = { phase: 'looking', progress: 0, hint: 'back', seen: false, lean: 0, crouch: 0, jump: false, arms: false, armLeft: 0.12, armRight: 0.12 };

  const straighten = (dt) => {
    out.lean *= Math.exp(-dt * 7);
    out.crouch *= Math.exp(-dt * 7);
    out.arms = false;
  };

  const measure = (points, aspect) => {
    const shoulders = middle(points, SHOULDERS, aspect);
    const hips = middle(points, HIPS, aspect);
    const ankles = middle(points, ANKLES, aspect);
    const upper = Math.hypot(shoulders.x - hips.x, shoulders.y - hips.y);
    const hasBody = shoulders.sure > 0.5 && hips.sure > 0.5 && isInside(shoulders, aspect) && isInside(hips, aspect) && upper > 0.06;
    const hasLegs = ankles.sure > 0.6 && ankles.y < 1;
    const tilt = Math.atan2(shoulders.x - hips.x, hips.y - shoulders.y);
    const whole = hasLegs ? Math.atan2(shoulders.x - ankles.x, ankles.y - shoulders.y) : tilt;
    return { shoulders, hips, upper, hasBody, hasLegs, tilt: tilt * 0.7 + whole * 0.3, legs: hasLegs ? (ankles.y - hips.y) / upper : 0 };
  };

  const settle = (body, time) => {
    held.push({ time, ...body });
    const first = held.findIndex((h) => time - h.time <= FEEL.standStill);
    // Moving starts it again, but swaying a little is how people stand
    const moved = held.some((h) => Math.abs(h.hips.x - body.hips.x) > body.upper * 0.22 || Math.abs(h.hips.y - body.hips.y) > body.upper * 0.16);
    const isCrooked = (Math.abs(body.tilt) * 180) / Math.PI > FEEL.crooked;
    if (moved || isCrooked) held = [];
    else if (first > 0) {
      const typical = (pick) => held.map(pick).sort((a, b) => a - b)[held.length >> 1];
      upright = { tilt: typical((h) => h.tilt), hip: typical((h) => h.hips.y), upper: typical((h) => h.upper), legs: typical((h) => h.legs) };
      held = [];
      out.phase = 'ready';
      out.progress = 1;
      out.hint = 'none';
      return;
    }
    out.hint = 'still';
    out.progress = held.length ? clamp((time - held[0].time) / FEEL.standStill, 0, 1) : 0;
  };

  const steer = (points, body, time, dt, aspect) => {
    const degrees = (-(body.tilt - upright.tilt) * 180) / Math.PI;
    const beyond = Math.max(0, Math.abs(degrees) - FEEL.deadLean) / (FEEL.fullLean - FEEL.deadLean);
    out.lean = clamp(leanFilter.next(Math.sign(degrees) * Math.min(1.2, beyond), dt), -1, 1);

    const hip = hipFilter.next(body.hips.y, dt);
    let sunk = (hip - upright.hip) / upright.upper;
    // Legs that look shorter are bent, and that also holds when the person has come closer
    if (body.hasLegs && upright.legs > 0) sunk = (sunk + (upright.legs - body.legs)) / 2;
    const crouch = clamp(crouchFilter.next(clamp((sunk - 0.07) / (FEEL.fullCrouch - 0.07), 0, 1.2), dt), 0, 1);

    const rising = lastHip === null ? 0 : (lastHip - hip) / dt / upright.upper;
    lastHip = hip;
    deepest = Math.max(crouch, deepest - dt * 1.4);
    out.jump = time - lastJump > 0.55 && ((deepest > 0.35 && rising > FEEL.jumpSpeed) || (sunk < -0.13 && rising > 0.9));
    if (out.jump) {
      lastJump = time;
      deepest = 0;
    }
    out.crouch = crouch;

    // People drift about while they play, so upright follows them, but only while they stand upright
    if (crouch < 0.12 && Math.abs(out.lean) < 0.3 && !out.jump && Math.abs(rising) < 0.3) {
      upright.hip = mix(upright.hip, body.hips.y, dt / 5);
      upright.upper = mix(upright.upper, body.upper, dt / 5);
      upright.tilt = mix(upright.tilt, body.tilt, dt / 14);
    }

    const arms = [0, 1].map((i) => {
      const shoulder = points[SHOULDERS[i]];
      const wrist = points[WRISTS[i]];
      const sure = (wrist.visibility ?? 1) > 0.35;
      const across = (Math.abs(wrist.x - shoulder.x) * aspect) / upright.upper;
      const down = (wrist.y - shoulder.y) / upright.upper;
      return { sure, isOut: sure && across > 0.62 && Math.abs(down) < 0.5, raise: Math.atan2(across, down) / Math.PI };
    });
    out.arms = arms[0].isOut && arms[1].isOut;
    if (arms[0].sure) out.armLeft = clamp(armFilters[0].next(arms[0].raise, dt), 0, 1);
    if (arms[1].sure) out.armRight = clamp(armFilters[1].next(arms[1].raise, dt), 0, 1);
  };

  return {
    /** points: the pose, or null when nobody is seen. time: seconds. aspect: width of the picture through its height. */
    read(points, time, aspect) {
      const dt = clamp(time - last, 0.005, 0.2);
      last = time;
      out.jump = false;
      const body = points && points.length > ANKLES[1] ? measure(points, aspect) : null;
      out.seen = body?.hasBody === true;

      if (!out.seen) {
        lastHip = null;
        if (upright === null) {
          held = [];
          out.progress = 0;
          out.hint = body && body.shoulders.sure > 0.5 && (points[NOSE].visibility ?? 1) > 0.5 ? 'back' : 'nobody';
        } else if (time - lastSeen > FEEL.forget) {
          straighten(dt);
          leanFilter.reset();
          crouchFilter.reset();
          hipFilter.reset();
          deepest = 0;
          out.hint = 'nobody';
        }
        return out;
      }

      lastSeen = time;
      if (upright === null) settle(body, time);
      else {
        out.hint = 'none';
        steer(points, body, time, dt, aspect);
      }
      return out;
    },
    /** Stands the person up again: the next still moment sets what upright means. */
    again() {
      upright = null;
      held = [];
      lastHip = null;
      Object.assign(out, { phase: 'looking', progress: 0, lean: 0, crouch: 0, arms: false });
    },
  };
}
