import { memo, useEffect, useMemo, useRef } from 'react';
import { type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import { drawFrames, makeCanvas, type Painting } from './painting';

const FRAME_MS = 140;

/** One painting, as large as whole pixels allow, moving when it has frames to move through. */
export const PaintingView = memo(function PaintingView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const source = node?.props?.['painting'];
  const download = Number(node?.props?.['download'] ?? 0);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const savedRef = useRef(download);
  const painting = useMemo(() => (typeof source === 'string' ? (JSON.parse(source) as Painting) : null), [source]);
  const frames = useMemo(() => (painting ? drawFrames(painting) : []), [painting]);

  useEffect(() => {
    const context2d = canvasRef.current?.getContext('2d');
    if (!context2d || !painting || frames.length === 0) return undefined;
    let frame = 0;
    const show = () => {
      context2d.clearRect(0, 0, painting.width, painting.height);
      context2d.drawImage(frames[frame % frames.length].picture, 0, 0);
      frame++;
    };
    show();
    if (frames.length === 1) return undefined;
    const timer = setInterval(show, FRAME_MS);
    return () => clearInterval(timer);
  }, [painting, frames]);

  useEffect(() => {
    if (download === savedRef.current || !painting) return;
    savedRef.current = download;
    const [sheet, context2d] = makeCanvas(painting.width * frames.length, painting.height);
    frames.forEach((frame, i) => context2d.drawImage(frame.picture, i * painting.width, 0));
    const link = document.createElement('a');
    link.href = sheet.toDataURL('image/png');
    link.download = `${painting.name.toLowerCase().replace(/[^a-z0-9]+/g, '-')}-${painting.width}x${painting.height}.png`;
    link.click();
  }, [download, painting, frames]);

  return (
    <div className={[...(node?.styleIds ?? []), className].filter(Boolean).join(' ')}>
      <canvas
        ref={canvasRef}
        width={painting?.width ?? 1}
        height={painting?.height ?? 1}
        role="img"
        aria-label={painting?.name}
        style={{ width: '100%', height: '100%', objectFit: 'contain', imageRendering: 'pixelated', display: 'block' }}
      />
    </div>
  );
});
