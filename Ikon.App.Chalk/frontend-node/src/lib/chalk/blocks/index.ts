import { balance } from './balance';
import type { Block } from './block';
import { circle } from './circle';
import { circuit } from './circuit';
import { forces } from './forces';
import { fraction } from './fraction';
import { graph } from './graph';
import { light } from './light';
import { numberline } from './numberline';
import { opening } from './opening';
import { orbit } from './orbit';
import { particles } from './particles';
import { sketch } from './sketch';
import { timeline } from './timeline';
import { triangle } from './triangle';
import { wave } from './wave';

/** How to draw each kind of scene. The server's Blocks.cs says what each has in it. */
export const BLOCKS: Record<string, Block> = { balance, circle, circuit, forces, fraction, graph, light, numberline, opening, orbit, particles, sketch, timeline, triangle, wave };
