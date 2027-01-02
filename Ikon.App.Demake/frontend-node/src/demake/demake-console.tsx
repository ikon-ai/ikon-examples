import { useEffect, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps } from '@ikonai/sdk-react-ui';
import { appMessaging, type AppMessageType } from '@ikonai/sdk';
import {
  DEMAKE_FRAME_OPCODE,
  toProtocolMessageDemakeFrame,
  fromProtocolMessageDemakeFrameAsync,
  type DemakeFrame,
} from '../generated/protocol/demake-frame';
import {
  DEMAKE_PAD_OPCODE,
  toProtocolMessageDemakePad,
  fromProtocolMessageDemakePadAsync,
  type DemakePad,
} from '../generated/protocol/demake-pad';
import {
  DEMAKE_CART_OPCODE,
  toProtocolMessageDemakeCart,
  fromProtocolMessageDemakeCartAsync,
  type DemakeCart,
} from '../generated/protocol/demake-cart';
import {
  DEMAKE_READY_OPCODE,
  toProtocolMessageDemakeReady,
  fromProtocolMessageDemakeReadyAsync,
  type DemakeReady,
} from '../generated/protocol/demake-ready';
import {
  DEMAKE_SAY_OPCODE,
  toProtocolMessageDemakeSay,
  fromProtocolMessageDemakeSayAsync,
  type DemakeSay,
} from '../generated/protocol/demake-say';
import {
  DEMAKE_TAP_OPCODE,
  toProtocolMessageDemakeTap,
  fromProtocolMessageDemakeTapAsync,
  type DemakeTap,
} from '../generated/protocol/demake-tap';
import { IrisChip, SCREEN_H, SCREEN_W, siliconBytes, type FromChip, type ToChip } from './silicon';
import { DEMAKE_PROCESSOR } from './vox-worklet';
import { AnalogVideo, TUBE_MAX_H, TUBE_MAX_W } from './analog-video';
import { SurfacePass } from './surface-pass';
import { ANALOG_DEFAULTS, loadAnalogParams, saveAnalogParams, type AnalogParams } from './analog';
import { TuningPanel } from './tuning-panel';

const FrameMsg: AppMessageType<DemakeFrame> = {
  opcode: DEMAKE_FRAME_OPCODE,
  toProtocolMessage: toProtocolMessageDemakeFrame,
  fromProtocolMessage: fromProtocolMessageDemakeFrameAsync,
};

const PadMsg: AppMessageType<DemakePad> = {
  opcode: DEMAKE_PAD_OPCODE,
  toProtocolMessage: toProtocolMessageDemakePad,
  fromProtocolMessage: fromProtocolMessageDemakePadAsync,
};

const CartMsg: AppMessageType<DemakeCart> = {
  opcode: DEMAKE_CART_OPCODE,
  toProtocolMessage: toProtocolMessageDemakeCart,
  fromProtocolMessage: fromProtocolMessageDemakeCartAsync,
};

const ReadyMsg: AppMessageType<DemakeReady> = {
  opcode: DEMAKE_READY_OPCODE,
  toProtocolMessage: toProtocolMessageDemakeReady,
  fromProtocolMessage: fromProtocolMessageDemakeReadyAsync,
};

const TapMsg: AppMessageType<DemakeTap> = {
  opcode: DEMAKE_TAP_OPCODE,
  toProtocolMessage: toProtocolMessageDemakeTap,
  fromProtocolMessage: fromProtocolMessageDemakeTapAsync,
};

const SayMsg: AppMessageType<DemakeSay> = {
  opcode: DEMAKE_SAY_OPCODE,
  toProtocolMessage: toProtocolMessageDemakeSay,
  fromProtocolMessage: fromProtocolMessageDemakeSayAsync,
};

// Pad buttons — must match the Pad enum on the server.
const BTN_UP = 1;
const BTN_DOWN = 2;
const BTN_LEFT = 4;
const BTN_RIGHT = 8;
const BTN_A = 16;
const BTN_B = 32;
const BTN_START = 64;

/** The analog stage's knobs, in the order the crate's ABI documents them. */
function analogBlock(params: AnalogParams, into: Float32Array): Float32Array {
  into[0] = params.masterGain;
  into[1] = params.drive;
  into[2] = params.sag;
  into[3] = params.sagRecoveryMs;
  into[4] = params.slewHz;
  into[5] = params.resonanceHz;
  into[6] = params.resonanceDb;
  into[7] = params.highpassHz;
  into[8] = params.crushBits;
  into[9] = params.crushRate;
  into[10] = params.hiss;
  return into;
}

/**
 * The speaker.
 *
 * Everything audible — the five voices, the effects board, the narrator, the
 * amplifier, its supply rail and its converter — is the console crate running
 * on the audio thread. What is left here is a handle: power the context on a
 * user gesture, get the module to the worklet, and forward three kinds of
 * message. There is deliberately no Web Audio graph past the node: a stage
 * built out of browser nodes owns its own filter state, and one NaN reaching it
 * silences the console for the lifetime of the page with nothing in the log.
 */
class ConsoleAudio {
  private audio: AudioContext | null = null;
  private node: AudioWorkletNode | null = null;
  private params: AnalogParams = ANALOG_DEFAULTS;
  private bypass = false;
  private readonly knobs = new Float32Array(11);

  /** Frames that landed while the silicon was still loading — latest wins. */
  private pendingPage: { page: Uint8Array; seq: number } | null = null;
  private pendingSay: { script: Uint8Array; voice: Float32Array; interrupt: boolean } | null = null;

  readonly levels = [0, 0, 0, 0, 0];

  setParams(params: AnalogParams, bypass: boolean) {
    this.params = params;
    this.bypass = bypass;
    this.send({ t: 'analog', params: analogBlock(params, this.knobs), bypass });
  }

  /** Browsers only allow audio after a real gesture, so this is called on one. */
  unlock() {
    if (this.audio) {
      if (this.audio.state === 'suspended') {
        void this.audio.resume();
      }

      return;
    }

    const audio = new AudioContext();
    this.audio = audio;
    // Debug handle: lets a harness assert the speaker is actually powered.
    (window as unknown as { __demakeAudio?: AudioContext }).__demakeAudio = audio;

    void this.power(audio).catch((error: unknown) => {
      // Swallowed: there is no fallback chip, so the console is silent but
      // still playable, and the warning names what failed for a bug report.
      console.warn('the console did not power on, audio disabled', error);
    });
  }

  /** Take a frame's audio registers. The page is copied; it crosses a thread. */
  commit(page: Uint8Array, seq: number) {
    if (!this.audio) {
      return;
    }

    const copy = new Uint8Array(page);

    if (this.node) {
      this.send({ t: 'page', page: copy, seq });
    } else {
      this.pendingPage = { page: copy, seq };
    }
  }

  /**
   * Say something. `phonemes` is the wire's `[id, frames]` pairs and the voice
   * is its six knobs — the crate holds the phoneme ROM, so nothing here knows
   * what a formant is.
   */
  say(phonemes: Uint8Array, voice: Float32Array, interrupt: boolean) {
    if (!this.audio) {
      return;
    }

    const message = { script: new Uint8Array(phonemes), voice: new Float32Array(voice), interrupt };

    if (this.node) {
      this.send({ t: 'say', ...message });
    } else {
      this.pendingSay = message;
    }

    const w = window as unknown as { __demakeLastSay?: number; __demakeSpeaking?: number };
    w.__demakeLastSay = phonemes.length / 2;
    w.__demakeSpeaking = (w.__demakeSpeaking ?? 0) + 1;
  }

  dispose() {
    this.node?.port.close();
    this.node?.disconnect();
    this.node = null;

    if (this.audio) {
      void this.audio.close();
      this.audio = null;
    }
  }

  private async power(audio: AudioContext) {
    const bytes = await siliconBytes();
    const url = URL.createObjectURL(new Blob([DEMAKE_PROCESSOR], { type: 'application/javascript' }));

    try {
      await audio.audioWorklet.addModule(url);
    } finally {
      URL.revokeObjectURL(url);
    }

    const node = new AudioWorkletNode(audio, 'demake-one', {
      numberOfInputs: 0,
      numberOfOutputs: 1,
      outputChannelCount: [2],
    });

    node.onprocessorerror = (event) => {
      // A processor that throws is disabled for the lifetime of the node, so
      // this line is the difference between a diagnosable fault and a console
      // that quietly stops making sound.
      console.error('the sound chip faulted and is now silent', event);
    };

    node.port.onmessage = (event) => {
      const msg = event.data as FromChip;

      if (msg.t === 'fault') {
        // The chip trapped and rebooted itself. Worth a line: a register write
        // that can do this is one worth knowing about.
        console.warn('the sound chip trapped and restarted', msg.reason);
        return;
      }

      for (let i = 0; i < this.levels.length; i++) {
        this.levels[i] = msg.levels[i] ?? 0;
      }

      (window as unknown as { __demakeVoxLevels?: number[] }).__demakeVoxLevels = [...this.levels];
    };

    // The module's own bytes, not a URL: a worklet has no fetch to get them
    // with. Sliced because the buffer is shared with the video chip, and a
    // structured clone of it would be a copy either way.
    this.node = node;
    this.send({ t: 'wasm', bytes: bytes.slice(0) });
    node.connect(audio.destination);

    this.setParams(this.params, this.bypass);

    if (this.pendingPage) {
      this.send({ t: 'page', ...this.pendingPage });
      this.pendingPage = null;
    }

    if (this.pendingSay) {
      this.send({ t: 'say', ...this.pendingSay });
      this.pendingSay = null;
    }
  }

  private send(message: ToChip) {
    this.node?.port.postMessage(message);
  }
}

function DemakeConsoleRenderer({ context }: UiComponentRendererProps) {
  const client = context.client;
  const wrapperRef = useRef<HTMLDivElement>(null);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const videoRef = useRef<AnalogVideo | null>(null);
  const irisRef = useRef<IrisChip | null>(null);
  const passRef = useRef<SurfacePass | null>(null);
  const passCartRef = useRef<{ tileSize: number; mapW: number; mapH: number; surfaces: Uint8Array } | null>(null);
  const seqRef = useRef(0);
  const pictureRef = useRef<Uint8Array | null>(null);
  const insertedRef = useRef(false);
  const heldRef = useRef(0);
  const padSeqRef = useRef(0);
  const audioRef = useRef<ConsoleAudio | null>(null);
  const [coarsePointer] = useState(
    () => typeof window !== 'undefined' && window.matchMedia('(pointer: coarse)').matches,
  );

  const [params, setParams] = useState<AnalogParams>(() => loadAnalogParams());
  const [bypass, setBypass] = useState(false);
  const [panelOpen, setPanelOpen] = useState(false);
  const paramsRef = useRef(params);
  const bypassRef = useRef(bypass);

  if (!audioRef.current) {
    audioRef.current = new ConsoleAudio();
  }

  useEffect(() => {
    paramsRef.current = params;
    bypassRef.current = bypass;
    audioRef.current?.setParams(params, bypass);
    saveAnalogParams(params);
  }, [params, bypass]);

  useEffect(() => {
    if (!client) {
      return;
    }

    const messaging = appMessaging(client);

    const sendPad = () => {
      padSeqRef.current = (padSeqRef.current + 1) >>> 0;
      messaging.send(PadMsg, { Buttons: heldRef.current, Seq: padSeqRef.current });
    };

    let lastMapFrame = -1;
    let pendingCart: DemakeCart | null = null;
    const sayVoice = new Float32Array(6);

    // Debug/validation handle: the picture as IRIS drew it, before the tube.
    // On demand rather than every frame — a harness asks for it a handful of
    // times, and the console must not pay for it sixty times a second.
    (window as unknown as { __demakeSnapshot?: () => HTMLCanvasElement | null }).__demakeSnapshot = () => {
      const iris = irisRef.current;

      if (!iris) {
        return null;
      }

      const shot = document.createElement('canvas');
      shot.width = SCREEN_W;
      shot.height = SCREEN_H;
      const ctx = shot.getContext('2d');

      if (!ctx) {
        return null;
      }

      ctx.putImageData(new ImageData(new Uint8ClampedArray(iris.rgba()), SCREEN_W, SCREEN_H), 0, 0);
      return shot;
    };

    void IrisChip.create()
      .then((iris) => {
        irisRef.current = iris;

        if (pendingCart) {
          insertCart(iris, pendingCart);
          pendingCart = null;
        }
      })
      .catch((error: unknown) => {
        // Swallowed: nothing else can draw the picture, so the screen stays
        // dark — but the pad, the shelf and the audio path all still work, and
        // the warning names what failed.
        console.warn('the video chip did not load, the screen is dark', error);
      });

    const insertCart = (iris: IrisChip, cart: DemakeCart) => {
      iris.loadCart({
        // Old cart messages predate the field: 16 was the only silicon then.
        tileSize: cart.TileSize || 16,
        tilePixels: cart.SpriteSheet,
        tileBanks: cart.TileBanks,
        banks: cart.Banks,
        // Predates the field on old cart messages: no surfaces, all baked tiles.
        surfaces: cart.Surfaces ?? new Uint8Array(1),
        mapWidth: cart.MapWidth,
        mapHeight: cart.MapHeight,
        layers: cart.Layers.map((layer) => ({
          tiles: layer.Tiles,
          kind: layer.Kind ?? 0,
          fill: layer.Fill ?? 0,
          maskLayer: layer.MaskLayer ?? -1,
          maskSet: layer.MaskSet ?? 0,
        })),
      });

      pictureRef.current = null;
      passCartRef.current = {
        tileSize: cart.TileSize || 16,
        mapW: cart.MapWidth,
        mapH: cart.MapHeight,
        surfaces: cart.Surfaces ?? new Uint8Array(1),
      };
      passRef.current = null;
      insertedRef.current = true;
      lastMapFrame = -1;
    };

    // Executed on ARRIVAL, not at draw time. Two things depend on it: tile
    // RAM ops are stateful, so a frame coalesced away between animation
    // ticks would desync a scrolling world; and the sound registers ride the
    // same stream, so a coalesced frame would drop the notes it carried.
    // Only a STALE frame is skipped for the RAM ops — reordering on the
    // unreliable channel must not re-apply a shift the world already took.
    const ingestFrame = (commands: Uint8Array, seq: number) => {
      const iris = irisRef.current;

      if (!iris || !insertedRef.current) {
        return;
      }

      const fresh = seq > lastMapFrame || seq < lastMapFrame - 300;

      if (fresh) {
        lastMapFrame = seq;
      }

      const page = iris.frame(commands, seq, fresh);
      audioRef.current?.commit(page, seq);

      seqRef.current = seq;
      pictureRef.current = iris.rgba();

      // Debug/validation handle: what the chip made of this frame. A WebGL
      // canvas cannot be read back, so a harness has no other way to tell a
      // console that is drawing from one that is merely painted black.
      const counters = iris.counters();
      (window as unknown as { __demakeChip?: object }).__demakeChip = {
        frame: seq,
        bytes: commands.length,
        sprites: counters[0],
        spritesDropped: counters[1],
        strokes: counters[2],
        copperDropped: counters[4],
        bands: counters[5],
        desynced: counters[6] !== 0,
      };
    };

    const frameSub = messaging.on(FrameMsg, (frame) => {
      ingestFrame(frame.Commands, frame.Frame);
    });

    const cartSub = messaging.on(CartMsg, (cart) => {
      const iris = irisRef.current;

      if (iris) {
        insertCart(iris, cart);
      } else {
        pendingCart = cart;
      }
    });

    const saySub = messaging.on(SayMsg, (say) => {
      // Per-mille voice fields; 0 means an old server that predates them.
      sayVoice[0] = say.PitchHz;
      sayVoice[1] = (say.ThroatPm || 1000) / 1000;
      sayVoice[2] = (say.MouthPm || 1000) / 1000;
      sayVoice[3] = say.BreathPm / 1000;
      sayVoice[4] = say.DroopPm / 1000;
      sayVoice[5] = say.WobblePm / 1000;
      audioRef.current?.say(say.Phonemes, sayVoice, (say.Flags & 1) !== 0);
    });

    messaging.send(ReadyMsg, { Protocol: 1 });

    const keyBit = (key: string): number => {
      switch (key) {
        case 'ArrowUp':
        case 'w':
        case 'W':
          return BTN_UP;
        case 'ArrowDown':
        case 's':
        case 'S':
          return BTN_DOWN;
        case 'ArrowLeft':
        case 'a':
        case 'A':
          return BTN_LEFT;
        case 'ArrowRight':
        case 'd':
        case 'D':
          return BTN_RIGHT;
        case 'x':
        case 'X':
        case 'k':
        case 'K':
        case ' ':
          return BTN_A;
        case 'z':
        case 'Z':
        case 'j':
        case 'J':
          return BTN_B;
        case 'Enter':
          return BTN_START;
        default:
          return 0;
      }
    };

    // Keys typed into the page's own fields and buttons are not for the pad
    const isTyping = (e: KeyboardEvent) =>
      e.target instanceof HTMLElement && e.target.closest('input, textarea, select, [contenteditable="true"], [role="dialog"]') !== null;

    const onKeyDown = (e: KeyboardEvent) => {
      if (isTyping(e)) {
        return;
      }

      // The bench lives behind a key no pad uses.
      if (e.key === '`') {
        e.preventDefault();
        setPanelOpen((open) => !open);
        return;
      }

      const bit = keyBit(e.key);

      if (bit === 0) {
        return;
      }

      e.preventDefault();

      if ((heldRef.current & bit) === 0) {
        heldRef.current |= bit;
        sendPad();
      }
    };

    const onKeyUp = (e: KeyboardEvent) => {
      const bit = keyBit(e.key);

      if (bit === 0) {
        return;
      }

      if ((heldRef.current & bit) !== 0) {
        heldRef.current &= ~bit;
        sendPad();
      }
    };

    const onBlur = () => {
      if (heldRef.current !== 0) {
        heldRef.current = 0;
        sendPad();
      }
    };

    // Browsers only allow audio after a real user gesture — any key or pointer
    // press powers the speaker.
    const unlockAudio = () => audioRef.current?.unlock();
    window.addEventListener('keydown', unlockAudio);
    window.addEventListener('pointerdown', unlockAudio);

    // Capture phase: a focused chrome button (after a shelf click) swallows
    // bubbled arrow/letter keys — the pad must hear them regardless of focus.
    window.addEventListener('keydown', onKeyDown, true);
    window.addEventListener('keyup', onKeyUp, true);
    window.addEventListener('blur', onBlur);

    // Held state rides its own channel: resend it on a heartbeat so a dropped
    // packet cannot wedge a button.
    const heartbeat = window.setInterval(sendPad, 100);

    const resize = () => {
      const canvas = canvasRef.current;

      if (!canvas) {
        return;
      }

      // Cap the backing store at what the tube can cover, so the analog stage is
      // always drawn 1:1 and the picture is identical on any glass. Past that
      // the compositor does one final upscale of an already very dense image,
      // which is invisible next to rasterising the stage below the display.
      const ratio = window.devicePixelRatio || 1;
      const wanted = [canvas.clientWidth * ratio, canvas.clientHeight * ratio];
      const fit = Math.min(1, TUBE_MAX_W / Math.max(1, wanted[0]), TUBE_MAX_H / Math.max(1, wanted[1]));
      canvas.width = Math.max(1, Math.round(wanted[0] * fit));
      canvas.height = Math.max(1, Math.round(wanted[1] * fit));
    };

    const observer = new ResizeObserver(resize);

    if (canvasRef.current) {
      observer.observe(canvasRef.current);
    }

    resize();

    let raf = 0;

    const draw = () => {
      raf = requestAnimationFrame(draw);

      const canvas = canvasRef.current;
      const iris = irisRef.current;

      if (!canvas) {
        return;
      }

      if (!videoRef.current) {
        videoRef.current = new AnalogVideo(canvas);
      }

      const video = videoRef.current;

      if (!iris || !insertedRef.current || !video.ok) {
        return;
      }

      const params = paramsRef.current;
      const scale = Math.min(canvas.width / SCREEN_W, canvas.height / SCREEN_H);
      const rectWidth = Math.max(1, Math.round(SCREEN_W * scale));
      const rectHeight = Math.max(1, Math.round(SCREEN_H * scale));
      const options = {
        params,
        bypass: bypassRef.current,
        rect: {
          x: Math.round((canvas.width - rectWidth) / 2),
          y: Math.round((canvas.height - rectHeight) / 2),
          width: rectWidth,
          height: rectHeight,
        },
      };

      // The surface pass: build once per cart, render once per draw. It owns
      // the surface layers; the raster tags their pixels transparent.
      const spec = passCartRef.current;

      if (spec && video.gl2 && !passRef.current) {
        const pass = new SurfacePass(video.gl2);
        const master = iris.masterView();
        const palette = Array.from({ length: 128 }, (_, i) =>
          `#${[0, 1, 2].map((c) => master[i * 3 + c].toString(16).padStart(2, '0')).join('')}`);
        const on = pass.setCart(spec.surfaces, palette, spec.tileSize, spec.mapW, spec.mapH);
        iris.gpu(on);
        passRef.current = pass;
      }

      const pass = passRef.current;

      if (pass?.active && video.gl2 && spec) {
        const scrolls = new Int32Array(16);
        const blends = new Int32Array(8);
        // The meta registers are read LIVE, not from the cart message — a
        // LAYER_META write mid-session shows on the next frame.
        const kinds = new Int32Array(8);
        const fills = new Int32Array(8);
        const maskLayers = new Int32Array(8);
        const maskSets = new Int32Array(8);
        const trims = new Int32Array(32);
        const bendT = new Int32Array(32);
        const formA = new Int32Array(64);
        const formB = new Int32Array(64);
        let formLayers = 0;
        let formCount = 0;
        let regionLayer = -1;

        // Active forms pack to the front: the shader's loop breaks at the
        // count instead of scanning sixteen slots.
        for (let f = 0; f < 16; f++) {
          const layers = iris.form(f, 1);

          if (layers === 0) {
            continue;
          }

          formLayers |= layers;
          formA[formCount * 4] = iris.form(f, 0);
          formA[formCount * 4 + 1] = layers;
          formA[formCount * 4 + 2] = iris.form(f, 2);
          formA[formCount * 4 + 3] = iris.form(f, 3);
          formB[formCount * 4] = iris.form(f, 4);
          formB[formCount * 4 + 1] = iris.form(f, 5);
          formB[formCount * 4 + 2] = iris.form(f, 6);
          formCount++;
        }

        for (let layer = 0; layer < 8; layer++) {
          const [sx, sy] = iris.layerScroll(layer);
          scrolls[layer * 2] = sx;
          scrolls[layer * 2 + 1] = sy;
          blends[layer] = iris.layerBlend(layer);
          const meta = iris.layerMeta(layer);
          kinds[layer] = meta.kind;
          fills[layer] = meta.fill;
          maskLayers[layer] = meta.maskLayer;
          maskSets[layer] = meta.maskSet;
          const trim = iris.layerTrim(layer);
          trims[layer * 4] = (trim >>> 24) & 0xff;
          trims[layer * 4 + 1] = (trim >>> 16) & 0xff;
          trims[layer * 4 + 2] = (trim >>> 8) & 0xff;
          trims[layer * 4 + 3] = trim & 0xff;
          // The layer's resolved bend, its scroll folded into the offset —
          // one transform per layer reaches the shader.
          bendT[layer * 4] = (iris.bend(meta.bend, 0) + (sx << 16)) | 0;
          bendT[layer * 4 + 1] = (iris.bend(meta.bend, 1) + (sy << 16)) | 0;
          bendT[layer * 4 + 2] = iris.bend(meta.bend, 2);
          bendT[layer * 4 + 3] = iris.bend(meta.bend, 3);

          if (meta.kind === 1 && meta.maskLayer >= 0 && regionLayer < 0) {
            regionLayer = meta.maskLayer;
          }
        }

        const region = regionLayer >= 0
          ? iris.layerCellsView(regionLayer, spec.mapW * spec.mapH)
          : null;
        video.underlay = pass.render(
          options.rect.width,
          options.rect.height,
          (seqRef.current * 1092) | 0,
          iris.clearedTo(),
          iris.layersEnabled(),
          scrolls,
          blends,
          { kinds, fills, maskLayers, maskSets, trims, bends: bendT, formA, formB, formLayers, formCount },
          iris.banksView(),
          region,
        );
      } else {
        video.underlay = null;
      }

      const picture = pictureRef.current;

      if (picture) {
        // The raster HOLDS between frames — the chip drew it once and the tube
        // keeps presenting the same bytes, so the phosphor goes on decaying
        // over a still picture rather than the picture blinking out with it.
        video.present(picture, options);
      }
    };

    raf = requestAnimationFrame(draw);

    return () => {
      frameSub.close();
      cartSub.close();
      saySub.close();
      window.removeEventListener('keydown', unlockAudio);
      window.removeEventListener('pointerdown', unlockAudio);
      window.removeEventListener('keydown', onKeyDown, true);
      window.removeEventListener('keyup', onKeyUp, true);
      window.removeEventListener('blur', onBlur);
      window.clearInterval(heartbeat);
      observer.disconnect();
      cancelAnimationFrame(raf);
      videoRef.current?.dispose();
      videoRef.current = null;
      audioRef.current?.dispose();
      audioRef.current = null;
      irisRef.current = null;
      pictureRef.current = null;
      insertedRef.current = false;

      if (heldRef.current !== 0) {
        heldRef.current = 0;
        sendPad();
      }
    };
  }, [client]);

  const sendPadNow = () => {
    if (client) {
      padSeqRef.current = (padSeqRef.current + 1) >>> 0;
      appMessaging(client).send(PadMsg, { Buttons: heldRef.current, Seq: padSeqRef.current });
    }
  };

  const tapPicture = (e: React.PointerEvent<HTMLCanvasElement>) => {
    const box = e.currentTarget.getBoundingClientRect();
    const scale = Math.min(box.width / SCREEN_W, box.height / SCREEN_H);
    const x = Math.floor((e.clientX - box.left - (box.width - SCREEN_W * scale) / 2) / scale);
    const y = Math.floor((e.clientY - box.top - (box.height - SCREEN_H * scale) / 2) / scale);

    if (client && x >= 0 && y >= 0 && x < SCREEN_W && y < SCREEN_H) {
      appMessaging(client).send(TapMsg, { X: x, Y: y });
    }
  };

  const press = (bit: number) => (e: React.PointerEvent) => {
    e.preventDefault();
    heldRef.current |= bit;
    sendPadNow();
  };

  const release = (bit: number) => (e: React.PointerEvent) => {
    e.preventDefault();
    heldRef.current &= ~bit;
    sendPadNow();
  };

  // The D-pad is ONE control, not four buttons: a cross-shaped surface that
  // reads the thumb's position, so sliding across it changes direction
  // without lifting — real D-pad semantics. Diagonals work; a small dead
  // zone sits at the hub.
  const DIR_MASK = BTN_UP | BTN_DOWN | BTN_LEFT | BTN_RIGHT;

  const updateDpad = (e: React.PointerEvent<HTMLDivElement>) => {
    const rect = e.currentTarget.getBoundingClientRect();
    const nx = ((e.clientX - rect.left) / rect.width) * 2 - 1;
    const ny = ((e.clientY - rect.top) / rect.height) * 2 - 1;
    let bits = 0;

    if (Math.hypot(nx, ny) > 0.24) {
      if (nx < -0.34) {
        bits |= BTN_LEFT;
      }

      if (nx > 0.34) {
        bits |= BTN_RIGHT;
      }

      if (ny < -0.34) {
        bits |= BTN_UP;
      }

      if (ny > 0.34) {
        bits |= BTN_DOWN;
      }
    }

    const next = (heldRef.current & ~DIR_MASK) | bits;

    if (next !== heldRef.current) {
      heldRef.current = next;
      sendPadNow();
    }
  };

  const releaseDpad = (e: React.PointerEvent<HTMLDivElement>) => {
    e.preventDefault();

    if ((heldRef.current & DIR_MASK) !== 0) {
      heldRef.current &= ~DIR_MASK;
      sendPadNow();
    }
  };

  const dpadArrow = (label: string, style: React.CSSProperties) => (
    <div
      style={{
        position: 'absolute',
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'center',
        width: 44,
        height: 44,
        borderRadius: 8,
        background: 'rgba(255, 249, 238, 0.14)',
        color: '#FFF9EE',
        fontSize: 14,
        fontWeight: 700,
        pointerEvents: 'none',
        ...style,
      }}
    >
      {label}
    </div>
  );

  const touchButton = (bit: number, label: string, style: React.CSSProperties) => (
    <div
      style={{
        position: 'absolute',
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'center',
        borderRadius: 8,
        background: 'rgba(255, 249, 238, 0.14)',
        color: '#FFF9EE',
        fontSize: 14,
        fontWeight: 700,
        userSelect: 'none',
        WebkitUserSelect: 'none',
        WebkitTouchCallout: 'none',
        touchAction: 'none',
        ...style,
      }}
      onPointerDown={press(bit)}
      onPointerUp={release(bit)}
      onPointerLeave={release(bit)}
      onPointerCancel={release(bit)}
    >
      {label}
    </div>
  );

  return (
    <div
      ref={wrapperRef}
      style={{
        position: 'relative',
        width: '100%',
        height: '100%',
        userSelect: 'none',
        WebkitUserSelect: 'none',
        WebkitTouchCallout: 'none',
      }}
    >
      <canvas
        ref={canvasRef}
        onPointerDown={tapPicture}
        style={
          // An upright phone keeps the picture at the top and the buttons under it
          coarsePointer
            ? { display: 'block', width: '100%', aspectRatio: `${SCREEN_W} / ${SCREEN_H}`, maxHeight: '100%' }
            : { display: 'block', width: '100%', height: '100%' }
        }
      />
      {coarsePointer && (
        <>
          <div
            style={{
              position: 'absolute',
              left: 6,
              bottom: 'max(8px, 9vh)',
              width: 136,
              height: 128,
              userSelect: 'none',
              WebkitUserSelect: 'none',
              WebkitTouchCallout: 'none',
              touchAction: 'none',
            }}
            onPointerDown={(e) => {
              e.preventDefault();
              e.currentTarget.setPointerCapture(e.pointerId);
              updateDpad(e);
            }}
            onPointerMove={(e) => {
              if (e.currentTarget.hasPointerCapture(e.pointerId)) {
                updateDpad(e);
              }
            }}
            onPointerUp={releaseDpad}
            onPointerCancel={releaseDpad}
          >
            {dpadArrow('▲', { left: 46, top: 0 })}
            {dpadArrow('▼', { left: 46, bottom: 0 })}
            {dpadArrow('◀', { left: 0, top: 42 })}
            {dpadArrow('▶', { right: 0, top: 42 })}
          </div>
          {touchButton(BTN_B, 'B', { right: 66, bottom: 'calc(max(8px, 9vh) + 16px)', width: 52, height: 52 })}
          {touchButton(BTN_A, 'A', { right: 8, bottom: 'calc(max(8px, 9vh) + 48px)', width: 52, height: 52 })}
          {touchButton(BTN_START, 'START', { left: '50%', bottom: 10, width: 76, height: 26, marginLeft: -38, fontSize: 10 })}
        </>
      )}
      {panelOpen && (
        <TuningPanel
          params={params}
          bypass={bypass}
          onChange={(key, value) => setParams((current) => ({ ...current, [key]: value }))}
          onBypass={setBypass}
          onReset={() => setParams({ ...ANALOG_DEFAULTS })}
          onClose={() => setPanelOpen(false)}
        />
      )}
    </div>
  );
}

export function createDemakeConsoleResolver(): IkonUiComponentResolver {
  return (node) => (node.type !== 'demake-console' ? undefined : DemakeConsoleRenderer);
}
