export interface PosePoint {
  x: number;
  y: number;
  visibility?: number;
}

export interface Steer {
  phase: 'looking' | 'ready';
  /** 0 to 1 while the person stands still. */
  progress: number;
  /** What the person can do to be seen: step back, stand still, or come into the picture. */
  hint: 'back' | 'still' | 'nobody' | 'none';
  seen: boolean;
  lean: number;
  crouch: number;
  /** True in the one reading where the person jumped. */
  jump: boolean;
  /** Both arms are straight out. */
  arms: boolean;
  /** 0 hanging, 0.5 straight out, 1 straight up. */
  armLeft: number;
  armRight: number;
}

export interface Steering {
  read(points: PosePoint[] | null, time: number, aspect: number): Steer;
  again(): void;
}

export function createSteering(): Steering;
export function oneEuro(slowest: number, quickness: number): { next(raw: number, dt: number): number; reset(): void };
