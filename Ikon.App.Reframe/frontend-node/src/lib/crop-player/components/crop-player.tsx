import './crop-player.css';

import { memo, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { centreAt, clamp, type CropKey } from '../crop';

const MIN_ZOOM = 0.2;
const NUDGE = 0.02;

/** The window as fractions of the frame: its size and centre along the axis it slides on, and across it. */
interface Placement {
  zoom: number;
  cross: number;
  centre: number;
}

interface Drag extends Placement {
  resizing: boolean;
  done: boolean;
  startX: number;
  startY: number;
  from: Placement;
}

const CropPlayerRenderer = memo(function CropPlayerRenderer({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props;
  const src = props?.['src'] as string | undefined;
  const width = Number(props?.['width'] ?? 16);
  const height = Number(props?.['height'] ?? 9);
  const duration = Number(props?.['duration'] ?? 1);
  const slidesX = props?.['slidesX'] !== false;
  const windowWidth = Number(props?.['windowWidth'] ?? width);
  const windowHeight = Number(props?.['windowHeight'] ?? height);
  const zoom = Number(props?.['zoom'] ?? 1);
  const cross = Number(props?.['cross'] ?? 0.5);
  const shape = Number(props?.['shape'] ?? 1);
  const keys = useMemo(() => (props?.['keys'] as CropKey[] | undefined) ?? [], [props]);
  const cuts = useMemo(() => (props?.['cuts'] as number[] | undefined) ?? [], [props]);
  const actionId = props?.['onWindowChanged'] as string | undefined;

  // The window's size at zoom 1, as fractions of the frame
  const fullAlong = (slidesX ? windowWidth / width : windowHeight / height) / zoom;
  const fullAcross = (slidesX ? windowHeight / height : windowWidth / width) / zoom;

  const videoRef = useRef<HTMLVideoElement>(null);
  const sourceRef = useRef<HTMLDivElement>(null);
  const windowRef = useRef<HTMLDivElement>(null);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const headRef = useRef<HTMLDivElement>(null);
  const timelineRef = useRef<HTMLDivElement>(null);
  const dragRef = useRef<Drag | null>(null);
  const [playing, setPlaying] = useState(true);
  const [muted, setMuted] = useState(true);
  const [scene, setScene] = useState(0);

  const scenes = useMemo(() => {
    const starts = [0, ...cuts];
    return starts.map((from, index) => ({ from, to: starts[index + 1] ?? duration }));
  }, [cuts, duration]);

  const scenesRef = useRef(scenes);
  scenesRef.current = scenes;

  // A finished drag stays on screen until the server's answer arrives with the new crop
  useEffect(() => {
    if (dragRef.current?.done) {
      dragRef.current = null;
    }
  }, [keys, zoom, cross]);

  const placementAt = (time: number): Placement => {
    const held = dragRef.current;
    const size = fullAlong * (held?.zoom ?? zoom);
    return {
      zoom: held?.zoom ?? zoom,
      cross: held?.cross ?? cross,
      centre: clamp(held?.centre ?? centreAt(keys, time), size / 2, 1 - size / 2),
    };
  };

  const drawRef = useRef<(time: number) => void>(() => undefined);

  drawRef.current = (time) => {
    const video = videoRef.current;
    const canvas = canvasRef.current;
    const frame = windowRef.current;

    if (!video || !canvas || !frame) {
      return;
    }

    const placement = placementAt(time);
    const along = fullAlong * placement.zoom;
    const across = fullAcross * placement.zoom;
    const start = placement.centre - along / 2;
    const side = placement.cross * (1 - across);
    const [left, top, wide, tall] = slidesX ? [start, side, along, across] : [side, start, across, along];

    frame.style.left = `${left * 100}%`;
    frame.style.top = `${top * 100}%`;
    frame.style.width = `${wide * 100}%`;
    frame.style.height = `${tall * 100}%`;

    if (headRef.current) {
      headRef.current.style.left = `${(time / duration) * 100}%`;
    }

    const ratio = window.devicePixelRatio || 1;
    const pixelsWide = Math.round(canvas.clientWidth * ratio);
    const pixelsTall = Math.round(canvas.clientHeight * ratio);

    if (canvas.width !== pixelsWide || canvas.height !== pixelsTall) {
      canvas.width = pixelsWide;
      canvas.height = pixelsTall;
    }

    if (video.readyState >= HTMLMediaElement.HAVE_CURRENT_DATA) {
      canvas
        .getContext('2d')
        ?.drawImage(video, left * video.videoWidth, top * video.videoHeight, wide * video.videoWidth, tall * video.videoHeight, 0, 0, canvas.width, canvas.height);
    }
  };

  useEffect(() => {
    const video = videoRef.current;

    if (!video) {
      return;
    }

    // The time of the frame on screen. currentTime can already be past a scene change that is not shown
    // yet, and the window would then jump one frame too early.
    let shown: number | null = null;
    let request = 0;
    let animation = 0;
    const hasFrameTimes = 'requestVideoFrameCallback' in video;

    const onFrame = (_now: number, frame: { mediaTime: number }) => {
      shown = frame.mediaTime;
      request = video.requestVideoFrameCallback(onFrame);
    };

    const tick = () => {
      const time = shown ?? video.currentTime;
      drawRef.current(time);
      setScene(Math.max(0, scenesRef.current.filter((candidate) => time >= candidate.from).length - 1));
      animation = requestAnimationFrame(tick);
    };

    if (hasFrameTimes) {
      request = video.requestVideoFrameCallback(onFrame);
    }

    animation = requestAnimationFrame(tick);

    return () => {
      cancelAnimationFrame(animation);

      if (hasFrameTimes) {
        video.cancelVideoFrameCallback(request);
      }
    };
  }, [src]);

  const seek = (clientX: number) => {
    const box = timelineRef.current?.getBoundingClientRect();
    const video = videoRef.current;

    if (box && video) {
      video.currentTime = clamp((clientX - box.left) / box.width, 0, 1) * duration;
    }
  };

  const togglePlay = () => {
    const video = videoRef.current;

    if (video?.paused) {
      // Rejected when a pause comes before playback starts; the button then still shows Play
      video.play().catch(() => undefined);
    } else {
      video?.pause();
    }
  };

  const startDrag = (event: React.PointerEvent, resizing: boolean) => {
    const video = videoRef.current;

    if (!video) {
      return;
    }

    event.stopPropagation();
    event.preventDefault();
    event.currentTarget.setPointerCapture(event.pointerId);
    video.pause();
    dragRef.current = null;
    const from = placementAt(video.currentTime);
    dragRef.current = { ...from, from, resizing, done: false, startX: event.clientX, startY: event.clientY };
  };

  const moveDrag = (event: React.PointerEvent) => {
    const drag = dragRef.current;
    const box = sourceRef.current?.getBoundingClientRect();

    if (!drag || !box || !event.currentTarget.hasPointerCapture(event.pointerId)) {
      return;
    }

    const dx = (event.clientX - drag.startX) / box.width;
    const dy = (event.clientY - drag.startY) / box.height;
    const [along, across] = slidesX ? [dx, dy] : [dy, dx];

    if (drag.resizing) {
      // The window grows from its centre, so its edge moves by half of the change in size
      drag.zoom = clamp(drag.from.zoom + 2 * Math.max(along / fullAlong, across / fullAcross), MIN_ZOOM, 1);
      return;
    }

    const size = fullAlong * drag.zoom;
    const room = 1 - fullAcross * drag.zoom;
    drag.centre = clamp(drag.from.centre + along, size / 2, 1 - size / 2);
    drag.cross = room > 0.001 ? clamp(drag.from.cross + across / room, 0, 1) : drag.from.cross;
  };

  const send = (change: Partial<Placement>) => {
    if (actionId && Object.keys(change).length > 0) {
      context.dispatchAction(actionId, { at: videoRef.current?.currentTime ?? 0, ...change });
    }
  };

  const endDrag = () => {
    const drag = dragRef.current;

    if (!drag) {
      return;
    }

    const change: Partial<Placement> = {};

    for (const part of ['zoom', 'cross', 'centre'] as const) {
      if (Math.abs(drag[part] - drag.from[part]) > 0.001) {
        change[part] = drag[part];
      }
    }

    if (Object.keys(change).length === 0) {
      dragRef.current = null;
    } else {
      drag.done = true;
    }

    send(change);
  };

  const nudge = (event: React.KeyboardEvent) => {
    const step = { ArrowLeft: -NUDGE, ArrowUp: -NUDGE, ArrowRight: NUDGE, ArrowDown: NUDGE }[event.key];
    const video = videoRef.current;

    if (step && video) {
      event.preventDefault();
      video.pause();
      send({ centre: clamp(placementAt(video.currentTime).centre + step, 0, 1) });
    }
  };

  const ratios = { '--source-ratio': width / height, '--result-ratio': shape } as React.CSSProperties;

  return (
    <div className={`crop-player ${className ?? ''}`} style={ratios}>
      <div className="crop-player-stages">
        <div ref={sourceRef} className="crop-player-source">
          <video
            ref={videoRef}
            src={src}
            autoPlay
            loop
            muted={muted}
            playsInline
            preload="auto"
            onPlay={() => setPlaying(true)}
            onPause={() => setPlaying(false)}
          />
          <div
            ref={windowRef}
            className="crop-player-window"
            role="slider"
            tabIndex={0}
            aria-label="Crop position"
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={Math.round(centreAt(keys, scenes[scene]?.from ?? 0) * 100)}
            onKeyDown={nudge}
            onPointerDown={(event) => startDrag(event, false)}
            onPointerMove={moveDrag}
            onPointerUp={endDrag}
            onPointerCancel={endDrag}
          >
            <div
              className="crop-player-corner"
              onPointerDown={(event) => startDrag(event, true)}
              onPointerMove={moveDrag}
              onPointerUp={(event) => {
                event.stopPropagation();
                endDrag();
              }}
            />
          </div>
        </div>
        <div className="crop-player-result">
          <canvas ref={canvasRef} role="img" aria-label="Cropped video" />
        </div>
      </div>

      <div className="crop-player-bar">
        <button type="button" className="crop-player-button" onClick={togglePlay} aria-label={playing ? 'Pause' : 'Play'}>
          <svg width="16" height="16" viewBox="0 0 16 16" fill="currentColor">
            {playing ? <path d="M3 2h3.5v12H3zM9.5 2H13v12H9.5z" /> : <path d="M4 2l10 6-10 6z" />}
          </svg>
        </button>
        <div
          ref={timelineRef}
          className="crop-player-timeline"
          onPointerDown={(event) => {
            event.currentTarget.setPointerCapture(event.pointerId);
            seek(event.clientX);
          }}
          onPointerMove={(event) => event.currentTarget.hasPointerCapture(event.pointerId) && seek(event.clientX)}
        >
          {scenes.map(({ from, to }, index) => (
            <div
              key={from}
              className={`crop-player-scene${scene === index ? ' crop-player-scene-now' : ''}`}
              style={{ left: `${(from / duration) * 100}%`, width: `calc(${((to - from) / duration) * 100}% - 3px)` }}
            />
          ))}
          <div ref={headRef} className="crop-player-head" />
        </div>
        <button type="button" className="crop-player-button" onClick={() => setMuted(!muted)} aria-label={muted ? 'Sound on' : 'Sound off'}>
          <svg width="18" height="18" viewBox="0 0 18 18" fill="none" stroke="currentColor" strokeWidth="1.6" strokeLinecap="round">
            <path d="M2 7v4h3l4 3.5v-11L5 7z" fill="currentColor" />
            {muted ? <path d="M12 7l4 4M16 7l-4 4" /> : <path d="M12 6.5c1.3 1.3 1.3 3.7 0 5M14.3 4.5c2.4 2.4 2.4 6.6 0 9" />}
          </svg>
        </button>
      </div>
    </div>
  );
});

export function createCropPlayerResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'app.crop-player' ? CropPlayerRenderer : undefined);
}
