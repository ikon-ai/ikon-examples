import { HandLandmarker } from '@mediapipe/tasks-vision';
import wasm from '@mediapipe/tasks-vision/vision_wasm_module_internal.wasm?url';
// Leaves ModuleFactory on the worker, so that MediaPipe has no script to fetch by itself
import ModuleFactory from '@mediapipe/tasks-vision/vision_wasm_module_internal.js';

/**
 * @property hands For each hand that was found 21 points of x, y and z, one after the other.
 * @property why Why a picture could not be read. The page still gets an answer, or it would wait for this one for good.
 */
export type FromWorker = { kind: 'ready'; delegate: string } | { kind: 'failed'; why: string } | { kind: 'hands'; hands: Float32Array[]; time: number; aspect: number; tookMs: number; why?: string };

let landmarker: HandLandmarker | null = null;
const send = (message: FromWorker) => postMessage(message);

async function load(model: Uint8Array) {
  let why = '';
  for (const delegate of ['GPU', 'CPU'] as const) {
    try {
      Object.assign(globalThis, { ModuleFactory });
      landmarker = await HandLandmarker.createFromOptions(
        { wasmLoaderPath: '', wasmBinaryPath: new URL(wasm, location.origin).href },
        {
          baseOptions: { modelAssetBuffer: model.slice(), delegate },
          canvas: new OffscreenCanvas(1, 1),
          runningMode: 'VIDEO',
          numHands: 2,
          minHandDetectionConfidence: 0.5,
          minHandPresenceConfidence: 0.5,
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
  let hands: Float32Array[] = [];
  let why: string | undefined;
  try {
    const result = landmarker?.detectForVideo(frame, time * 1000);
    hands = (result?.landmarks ?? []).map((hand) => Float32Array.from(hand.flatMap((p) => [p.x, p.y, p.z])));
  } catch (e) {
    // The graphics card can be taken away in the middle of everything
    why = String(e);
  } finally {
    frame.close();
    send({ kind: 'hands', hands, time, aspect, tookMs: performance.now() - began, why });
  }
};
