import { appMessaging, type AppMessageType } from '@ikonai/sdk';
import {
  CITY_SNAPSHOT_OPCODE,
  toProtocolMessageCitySnapshot,
  fromProtocolMessageCitySnapshot,
  type CitySnapshot,
} from '../generated/protocol/city-snapshot';
import {
  CITY_COMMAND_OPCODE,
  toProtocolMessageCityCommand,
  fromProtocolMessageCityCommand,
  type CityCommand,
} from '../generated/protocol/city-command';

export const SnapshotMessage: AppMessageType<CitySnapshot> = {
  opcode: CITY_SNAPSHOT_OPCODE,
  toProtocolMessage: toProtocolMessageCitySnapshot,
  fromProtocolMessage: fromProtocolMessageCitySnapshot,
};

export const CommandMessage: AppMessageType<CityCommand> = {
  opcode: CITY_COMMAND_OPCODE,
  toProtocolMessage: toProtocolMessageCityCommand,
  fromProtocolMessage: fromProtocolMessageCityCommand,
};

export const messagingFor = appMessaging;

/** Bytes per car in the packed snapshot — must match the server's writer. */
export const CAR_STRIDE = 8;

/**
 * Street geometry, expressed against one block so that every city size draws
 * the same picture. These mirror the constants the simulation steps on; if one
 * side changes, cars stop lining up with their stop lines.
 */
export const INTERSECTION_HALF = 0.05;
export const LANE_OFFSET = 0.0235;
export const CAR_LENGTH = 0.042;
export const CAR_WIDTH = 0.0235;
export const TOP_SPEED = 0.33;

export function spacingFor(cols: number): number {
  return 1 / Math.max(1, cols - 0.3);
}

/**
 * How much wider a street is drawn, relative to its block, as the city grows.
 * Without this, the streets and cars of an 8x8 city would be too thin to see well.
 * The server uses the same factor, so cars stop where the stop lines are drawn.
 */
export function roadScaleFor(cols: number): number {
  return Math.sqrt(cols / 3);
}

export function marginFor(cols: number): number {
  return 0.35 * spacingFor(cols);
}

/** Centre of intersection `index` along one axis, in 0..1 world units. */
export function axisPosition(index: number, cols: number): number {
  return marginFor(cols) + index * spacingFor(cols);
}

export interface Car {
  s: number;
  speed: number;
  lane: number;
  axis: number;
  dir: number;
  kind: number;
  hue: number;
}

export interface Frame {
  time: number;
  cols: number;
  rows: number;
  lights: Uint8Array;
  paused: boolean;
  ids: Uint16Array;
  cars: Car[];
  byId: Map<number, number>;
}

export function decodeFrame(snapshot: CitySnapshot): Frame {
  const packed = snapshot.Cars ?? new Uint8Array(0);
  const count = Math.floor(packed.length / CAR_STRIDE);
  const view = new DataView(packed.buffer, packed.byteOffset, packed.byteLength);
  const ids = new Uint16Array(count);
  const cars: Car[] = new Array(count);
  const byId = new Map<number, number>();

  for (let i = 0; i < count; i++) {
    const at = i * CAR_STRIDE;
    const id = view.getUint16(at, true);
    const flags = packed[at + 6];
    ids[i] = id;
    cars[i] = {
      s: view.getUint16(at + 2, true) / 65535,
      speed: packed[at + 4] / 255,
      lane: packed[at + 5],
      axis: flags & 1,
      dir: flags & 2 ? -1 : 1,
      kind: (flags >> 2) & 3,
      hue: packed[at + 7] * 2,
    };
    byId.set(id, i);
  }

  // The lights are copied out: the decoder can hand back a view onto a receive
  // buffer the SDK reuses, and they outlive the callback.
  return {
    time: snapshot.Time ?? 0,
    cols: snapshot.Cols ?? 3,
    rows: snapshot.Rows ?? 3,
    lights: Uint8Array.from(snapshot.Lights ?? new Uint8Array(0)),
    paused: snapshot.Paused ?? false,
    ids,
    cars,
    byId,
  };
}

/**
 * Holds the last few snapshots and answers "where was the city at time t".
 * Rendering runs one interpolation delay behind the newest snapshot, so a car
 * braking at a stop line is drawn between two positions the server actually
 * computed rather than extrapolated past it and yanked back.
 */
export class FrameBuffer {
  private readonly frames: Frame[] = [];
  private offset: number | null = null;

  /** Seconds of deliberate lag — two snapshot intervals at 25 Hz. */
  static readonly Delay = 0.08;

  /** How far past the newest snapshot dead reckoning is allowed to run. */
  static readonly MaxExtrapolation = 0.12;

  /** Seconds behind the estimate at which the city is taken to have been paused. */
  static readonly Restart = 0.5;

  push(frame: Frame): void {
    const newest = this.frames[this.frames.length - 1];

    if (newest && frame.time <= newest.time) {
      return;
    }

    this.frames.push(frame);

    while (this.frames.length > 5) {
      this.frames.shift();
    }

    const arrivedAt = performance.now() / 1000;
    const observed = frame.time - arrivedAt;

    // Follow the snapshots that arrive soonest and let the estimate drift back
    // slowly, so one late datagram does not shift the whole render clock. A big
    // gap is a city that was paused, not a late datagram, so the clock starts over.
    this.offset =
      this.offset === null || observed > this.offset || this.offset - observed > FrameBuffer.Restart
        ? observed
        : this.offset + (observed - this.offset) * 0.02;
  }

  get latest(): Frame | null {
    return this.frames.length > 0 ? this.frames[this.frames.length - 1] : null;
  }

  /** The two frames to blend and how far between them, for the current instant. */
  sample(): { from: Frame; to: Frame; alpha: number; extrapolate: number } | null {
    if (this.frames.length === 0 || this.offset === null) {
      return null;
    }

    const newest = this.frames[this.frames.length - 1];
    const at = performance.now() / 1000 + this.offset - FrameBuffer.Delay;

    if (at >= newest.time) {
      return {
        from: newest,
        to: newest,
        alpha: 0,
        extrapolate: Math.min(at - newest.time, FrameBuffer.MaxExtrapolation),
      };
    }

    for (let i = this.frames.length - 1; i > 0; i--) {
      const to = this.frames[i];
      const from = this.frames[i - 1];

      if (at >= from.time) {
        const span = to.time - from.time;
        return { from, to, alpha: span > 0 ? (at - from.time) / span : 0, extrapolate: 0 };
      }
    }

    const from = this.frames[0];
    return { from, to: this.frames[Math.min(1, this.frames.length - 1)], alpha: 0, extrapolate: 0 };
  }
}
