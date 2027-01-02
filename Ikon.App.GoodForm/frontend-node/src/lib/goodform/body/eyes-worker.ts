import { PoseLandmarker } from '@mediapipe/tasks-vision';
import wasm from '@mediapipe/tasks-vision/vision_wasm_module_internal.wasm?url';
// Leaves ModuleFactory on the worker, so that MediaPipe has no script to fetch by itself
import ModuleFactory from '@mediapipe/tasks-vision/vision_wasm_module_internal.js';
import { FROM_MEDIAPIPE, JOINTS } from './joints';

/**
 * @property world For each of the 17 joints x, y, z in metres from the middle of the hips, and how sure the model is that it is seen.
 * @property picture For each joint where it is in the picture, x and y from 0 to 1.
 * @property why Why a picture could not be read. The page still gets an answer, or it would wait for this one for good.
 */
export type FromWorker =
  | { kind: 'ready'; delegate: string }
  | { kind: 'failed'; why: string }
  | { kind: 'pose'; world: Float32Array | null; picture: Float32Array | null; time: number; aspect: number; tookMs: number; why?: string };

let landmarker: PoseLandmarker | null = null;
const send = (message: FromWorker) => postMessage(message);

async function load(model: Uint8Array) {
  let why = '';
  for (const delegate of ['GPU', 'CPU'] as const) {
    try {
      Object.assign(globalThis, { ModuleFactory });
      landmarker = await PoseLandmarker.createFromOptions(
        { wasmLoaderPath: '', wasmBinaryPath: new URL(wasm, location.origin).href },
        {
          baseOptions: { modelAssetBuffer: model.slice(), delegate },
          canvas: new OffscreenCanvas(1, 1),
          runningMode: 'VIDEO',
          numPoses: 1,
          minPoseDetectionConfidence: 0.5,
          minPosePresenceConfidence: 0.5,
          minTrackingConfidence: 0.5,
        },
      );
      // The first look takes seconds, because the graphics card gets its programs then
      landmarker.detectForVideo(new ImageData(64, 48), 1);
      return send({ kind: 'ready', delegate });
    } catch (e) {
      // Not every machine lets a worker use its graphics card. The processor is slower and works everywhere.
      why = String(e);
    }
  }
  send({ kind: 'failed', why });
}

onmessage = (e: MessageEvent<{ model: Uint8Array } | { frame: ImageBitmap; time: number }>) => {
  if ('model' in e.data) {
    void load(e.data.model);
    return;
  }
  const { frame, time } = e.data;
  const aspect = frame.width / frame.height;
  const began = performance.now();
  let world: Float32Array | null = null;
  let picture: Float32Array | null = null;
  let why: string | undefined;
  try {
    landmarker?.detectForVideo(frame, time * 1000, (result) => {
      const [inWorld, inPicture] = [result.worldLandmarks[0], result.landmarks[0]];
      if (!inWorld || !inPicture) return;
      world = new Float32Array(JOINTS * 4);
      picture = new Float32Array(JOINTS * 2);
      FROM_MEDIAPIPE.forEach((from, j) => {
        world!.set([inWorld[from].x, inWorld[from].y, inWorld[from].z, inWorld[from].visibility ?? 0], j * 4);
        picture!.set([inPicture[from].x, inPicture[from].y], j * 2);
      });
    });
  } catch (e) {
    // The graphics card can be taken away in the middle of a set
    why = String(e);
  } finally {
    frame.close();
    send({ kind: 'pose', world, picture, time, aspect, tookMs: performance.now() - began, why });
  }
};
