import { memo, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';

const text = (value: unknown) => (typeof value === 'string' ? value : '');

/** The sheet is always this large, however small it is shown, so that every drawing is as sharp. */
const [WIDE, TALL] = [1200, 900];
const PENS = ['#23222B', '#E8452C', '#F2A81D', '#3E9B4F', '#2F6FD6', '#8B4FC9', '#8A5A3C'];
const TIPS = [9, 18, 34];
const UNDOS = 20;

/** The drawing that was sent last, for a sheet that opens again before the drawing became a creature. It lives as long as the page. */
let sent: { image: ImageData; marks: number } | null = null;

/** A sheet of paper to draw a creature on with felt-tip pens, with a few drawings to start from. */
const PadView = memo(function PadView({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const props = node?.props ?? {};
  const onDoneId = text(props['onDoneId']);
  const startersJson = text(props['starters']);
  const starters = useMemo(() => (startersJson ? (JSON.parse(startersJson) as string[]) : []), [startersJson]);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const undoRef = useRef<{ image: ImageData; marks: number }[]>([]);
  const marksRef = useRef(0);
  const pointsRef = useRef<{ x: number; y: number }[]>([]);
  const [pen, setPen] = useState(PENS[0]!);
  const [tip, setTip] = useState(TIPS[1]!);
  const [isRubbing, setIsRubbing] = useState(false);
  const [marks, setMarks] = useState(0);
  const [isSent, setIsSent] = useState(false);
  const problem = text(props['problem']);
  const [problemSeen, setProblemSeen] = useState(problem);
  const keepsRef = useRef(props['keeps'] === true);

  // A drawing that was refused can be changed and sent again. The server clears the reason with every drawing, so the same reason twice is seen twice
  if (problem !== problemSeen) {
    setProblemSeen(problem);
    if (problem) setIsSent(false);
  }

  /** How many marks are on the sheet. An empty sheet can't be sent. */
  const mark = useCallback((count: number) => {
    marksRef.current = count;
    setMarks(count);
  }, []);

  const paper = useCallback(() => canvasRef.current!.getContext('2d', { willReadFrequently: true })!, []);

  const clear = useCallback(() => {
    const ctx = paper();
    ctx.globalCompositeOperation = 'source-over';
    ctx.fillStyle = '#FFFFFF';
    ctx.fillRect(0, 0, WIDE, TALL);
  }, [paper]);

  useEffect(() => {
    clear();
    // The drawing that was sent and refused after the sheet had closed is on the sheet again
    if (keepsRef.current && sent) {
      paper().putImageData(sent.image, 0, 0);
      mark(sent.marks);
    } else {
      sent = null;
    }
  }, [clear, paper, mark]);

  /** Keeps the sheet as it is, with its count of marks, for Undo. */
  const remember = useCallback(() => {
    undoRef.current.push({ image: paper().getImageData(0, 0, WIDE, TALL), marks: marksRef.current });
    if (undoRef.current.length > UNDOS) undoRef.current.shift();
  }, [paper]);

  const spot = (event: React.PointerEvent<HTMLCanvasElement>) => {
    const box = event.currentTarget.getBoundingClientRect();
    return { x: ((event.clientX - box.left) / box.width) * WIDE, y: ((event.clientY - box.top) / box.height) * TALL };
  };

  /** Draws the whole stroke again on the sheet as it was before it. One stroke is one line of the pen, so it doesn't get darker where its own pieces meet. */
  const stroke = () => {
    const [ctx, points, before] = [paper(), pointsRef.current, undoRef.current[undoRef.current.length - 1]];
    if (!before || points.length === 0) return;
    ctx.putImageData(before.image, 0, 0);
    // A felt-tip gets darker where it goes over another line, and the rubber leaves bare paper
    ctx.globalCompositeOperation = isRubbing ? 'source-over' : 'multiply';
    ctx.strokeStyle = isRubbing ? '#FFFFFF' : pen;
    ctx.lineWidth = isRubbing ? tip * 2.2 : tip;
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';
    ctx.beginPath();
    ctx.moveTo(points[0]!.x, points[0]!.y);
    for (const point of points) ctx.lineTo(point.x, point.y + 0.01);
    ctx.stroke();
  };

  const down = (event: React.PointerEvent<HTMLCanvasElement>) => {
    try {
      event.currentTarget.setPointerCapture(event.pointerId);
    } catch {
      // A pointer that can't be held still draws while it is over the sheet
    }
    remember();
    pointsRef.current = [spot(event)];
    stroke();
    mark(marksRef.current + 1);
  };

  const move = (event: React.PointerEvent<HTMLCanvasElement>) => {
    if (pointsRef.current.length === 0) return;
    pointsRef.current.push(spot(event));
    stroke();
  };

  const up = () => {
    pointsRef.current = [];
  };

  const back = () => {
    const before = undoRef.current.pop();
    if (!before) return;
    paper().putImageData(before.image, 0, 0);
    // The count from before the step, so that Undo after Clear has the drawing's marks again
    mark(before.marks);
  };

  const start = (url: string) => {
    const image = new Image();
    image.src = url;
    image.decode().then(
      () => {
        remember();
        clear();
        const scale = Math.min((WIDE * 0.8) / image.naturalWidth, (TALL * 0.8) / image.naturalHeight);
        const [w, h] = [image.naturalWidth * scale, image.naturalHeight * scale];
        paper().drawImage(image, (WIDE - w) / 2, (TALL - h) / 2, w, h);
        mark(1);
      },
      // The sheet stays as it is, and the person draws their own
      () => undefined,
    );
  };

  const done = () => {
    if (!onDoneId || marks === 0 || isSent) return;
    setIsSent(true);
    sent = { image: paper().getImageData(0, 0, WIDE, TALL), marks };
    context.dispatchAction(onDoneId, canvasRef.current!.toDataURL('image/jpeg', 0.92));
  };

  return (
    <div className={`doodle-pad ${className ?? ''}`}>
      <div className="doodle-pad-sheet">
        <canvas ref={canvasRef} width={WIDE} height={TALL} aria-label={text(props['content'])} onPointerDown={down} onPointerMove={move} onPointerUp={up} onPointerCancel={up} />
      </div>
      <div className="doodle-pad-tools">
        <div className="doodle-pad-row" role="group" aria-label="Pens">
          {PENS.map((colour) => (
            <button key={colour} type="button" className="doodle-pen" aria-label={`Pen ${colour}`} aria-pressed={!isRubbing && pen === colour} style={{ background: colour }} onClick={() => (setPen(colour), setIsRubbing(false))} />
          ))}
          <button type="button" className="doodle-pen doodle-rubber" aria-label="Rubber" aria-pressed={isRubbing} onClick={() => setIsRubbing(true)} />
        </div>
        <div className="doodle-pad-row" role="group" aria-label="Tips">
          {TIPS.map((size) => (
            <button key={size} type="button" className="doodle-tip" aria-label={`Tip ${size}`} aria-pressed={tip === size} onClick={() => setTip(size)}>
              <i style={{ width: size * 0.62 + 4, height: size * 0.62 + 4 }} />
            </button>
          ))}
          <button type="button" className="doodle-word" onClick={back}>
            Undo
          </button>
          <button type="button" className="doodle-word" onClick={() => (remember(), clear(), mark(0))}>
            Clear
          </button>
        </div>
        {starters.length > 0 && (
          <div className="doodle-pad-row" role="group" aria-label="Start from">
            {starters.map((url) => (
              <button key={url} type="button" className="doodle-starter" aria-label="Start from this drawing" onClick={() => start(url)}>
                <img src={url} alt="" />
              </button>
            ))}
          </div>
        )}
        {problem && (
          <p className="doodle-refused" role="alert">
            {problem}
          </p>
        )}
        <button type="button" className="doodle-go" onClick={done} disabled={marks === 0 || isSent}>
          Bring it to life
        </button>
      </div>
    </div>
  );
});

export function createPadResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'doodle-pad' ? PadView : undefined);
}
