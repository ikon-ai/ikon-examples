import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { HANDS, INK_NAMES, INKS, PEN_NAMES, PENS, type Pen } from '../card';
import { Icon, type IconName } from '../icons';
import { STICKERS, stickerImage } from '../paint/stickers';
import { shrinkPhoto } from '../save/images';
import type { CardStore } from '../store';
import { Board } from './board';
import { drawPen } from './pens';

type Tray = 'pens' | 'stickers';

const Tool = ({ icon, label, isOn, ...rest }: { icon: IconName; label: string; isOn?: boolean; onClick: () => void; disabled?: boolean }) => (
  <button type="button" className={`sg-tool ${isOn ? 'is-on' : ''}`} aria-pressed={isOn} {...rest}>
    <Icon name={icon} />
    <span>{label}</span>
  </button>
);

const PenButton = ({ pen, color, isOn, onClick }: { pen: Pen; color: string; isOn: boolean; onClick: () => void }) => {
  const ref = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    const canvas = ref.current!;
    const ctx = canvas.getContext('2d')!;
    canvas.width = 88;
    canvas.height = 168;
    ctx.scale(2, 2);
    ctx.translate(22, 80);
    // The pen stands on its end in the tray, with its tip up
    ctx.translate(0, -76);
    ctx.scale(1.15, -1.15);
    drawPen(ctx, pen, color, 92);
  }, [pen, color]);
  return (
    <button type="button" className={`sg-pen ${isOn ? 'is-on' : ''}`} aria-label={PEN_NAMES[pen]} aria-pressed={isOn} onClick={onClick}>
      <canvas ref={ref} aria-hidden="true" />
    </button>
  );
};

const StickerButton = ({ kind, onClick }: { kind: number; onClick: () => void }) => {
  const ref = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    const canvas = ref.current!;
    canvas.width = canvas.height = 112;
    canvas.getContext('2d')!.drawImage(stickerImage(kind), 0, 0, 112, 112);
  }, [kind]);
  return (
    <button type="button" className="sg-sticker" aria-label={STICKERS[kind].name} onClick={onClick}>
      <canvas ref={ref} aria-hidden="true" />
    </button>
  );
};

const Colors = ({ color, onPick }: { color: number; onPick: (color: number) => void }) => (
  <div className="sg-colors" role="group" aria-label="Colors">
    {INKS.map((c, i) => (
      <button key={c} type="button" aria-label={INK_NAMES[i]} aria-pressed={i === color} className={i === color ? 'is-on' : ''} style={{ color: c }} onClick={() => onPick(i)} />
    ))}
  </div>
);

interface Props {
  store: CardStore;
  /** The panel for words is open. */
  isWriting: boolean;
  isChecking: boolean;
  /** Tells the server what was pressed: "words", "draw" or "done". */
  tell: (what: string) => void;
  /** The panel for words, which the server draws. */
  children: ReactNode;
}

/** The desk where one person writes on the card. */
export const SignBoard = ({ store, isWriting, isChecking, tell, children }: Props) => {
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const dockRef = useRef<HTMLDivElement>(null);
  const fileRef = useRef<HTMLInputElement>(null);
  const boardRef = useRef<Board | null>(null);
  const [tray, setTray] = useState<Tray>('pens');
  const [pen, setPen] = useState<Pen>('ink');
  const [color, setColor] = useState(() => store.mine?.color ?? 0);
  const [words, setWords] = useState(() => ({ hand: store.mine?.hand ?? 0, color: store.mine?.color ?? 0 }));
  const [picked, setPicked] = useState(-1);
  const [hasPhoto, setHasPhoto] = useState(() => !!store.mine?.photo);
  const [problem, setProblem] = useState('');

  useEffect(() => {
    const canvas = canvasRef.current!;
    const board = new Board(canvas, store);
    boardRef.current = board;
    board.color = store.mine?.color ?? 0;
    board.onPick = setPicked;
    const fit = () => board.resize(canvas.clientWidth, canvas.clientHeight, { top: canvas.clientWidth < 700 ? 14 : 34, bottom: (dockRef.current?.offsetHeight ?? 0) + 10 });
    const size = new ResizeObserver(fit);
    size.observe(canvas);
    size.observe(dockRef.current!);
    fit();
    const [down, move, up, cancel] = [board.down.bind(board), board.moveTo.bind(board), board.up.bind(board), board.cancel.bind(board)];
    canvas.addEventListener('pointerdown', down);
    canvas.addEventListener('pointermove', move);
    canvas.addEventListener('pointerup', up);
    canvas.addEventListener('pointercancel', cancel);
    const stop = store.listen((change) => {
      if (change.what === 'piece' && change.id === store.me) setHasPhoto(!!store.mine?.photo);
    });
    return () => {
      canvas.removeEventListener('pointerdown', down);
      canvas.removeEventListener('pointermove', move);
      canvas.removeEventListener('pointerup', up);
      canvas.removeEventListener('pointercancel', cancel);
      size.disconnect();
      stop();
      board.close();
    };
  }, [store]);

  const open = useCallback((next: Tray) => {
    const board = boardRef.current!;
    board.tool = next === 'stickers' ? 'sticker' : 'draw';
    board.pick(-1);
    setTray(next);
  }, []);

  const undo = useCallback(() => {
    const board = boardRef.current!;
    if (board.tool === 'sticker') {
      board.pick((store.mine?.stickers.length ?? 0) - 1);
      board.removeSticker();
    } else store.takeBackStroke();
  }, [store]);

  useEffect(() => {
    const press = (e: KeyboardEvent) => {
      const isTyping = e.target instanceof HTMLElement && (e.target.isContentEditable || /^(INPUT|TEXTAREA)$/.test(e.target.tagName));
      if (isTyping) return;
      if ((e.ctrlKey || e.metaKey) && e.key === 'z') {
        e.preventDefault();
        undo();
      } else if ((e.key === 'Delete' || e.key === 'Backspace') && boardRef.current!.picked >= 0) boardRef.current!.removeSticker();
    };
    window.addEventListener('keydown', press);
    return () => window.removeEventListener('keydown', press);
  }, [undo]);

  const addPhoto = async (file: File | undefined) => {
    if (!file) return;
    setProblem('');
    try {
      await store.setPhoto(await shrinkPhoto(file));
    } catch (e) {
      console.warn('A photo could not be read:', e);
      setProblem("That file isn't a photo. Choose another.");
    }
  };

  return (
    <div className="sg-board">
      <canvas ref={canvasRef} aria-label="Your place on the card. Draw here, or use Words to write with the keyboard" role="img" />
      <div className="sg-dock" ref={dockRef}>
        {problem && <p className="sg-problem" role="alert">{problem}</p>}
        {children}
        {isWriting && (
          <div className="sg-tray">
            <div className="sg-hands" role="group" aria-label="Handwriting">
              {HANDS.map((h, hand) => (
                <button key={h.font} type="button" aria-label={h.font} aria-pressed={hand === words.hand} className={hand === words.hand ? 'is-on' : ''} style={{ fontFamily: `"${h.font}"`, fontSize: h.size * 0.56 }} onClick={() => { store.change({ hand }); setWords({ ...words, hand }); }}>
                  Ab
                </button>
              ))}
            </div>
            <Colors color={words.color} onPick={(c) => { store.change({ color: c }); setWords({ ...words, color: c }); }} />
          </div>
        )}
        {!isWriting && tray === 'pens' && (
          <div className="sg-tray">
            <div className="sg-pens" role="group" aria-label="Pens">
              {PENS.map((p) => (
                <PenButton key={p} pen={p} color={INKS[color]} isOn={p === pen} onClick={() => { boardRef.current!.pen = p; setPen(p); }} />
              ))}
            </div>
            <Colors color={color} onPick={(c) => { boardRef.current!.color = c; setColor(c); }} />
          </div>
        )}
        {!isWriting && tray === 'stickers' && (
          <div className="sg-tray is-stickers" role="group" aria-label="Stickers">
            {picked >= 0 && <button type="button" className="sg-remove" onClick={() => boardRef.current!.removeSticker()}>Take it off</button>}
            {STICKERS.map((s, kind) => (
              <StickerButton key={s.name} kind={kind} onClick={() => (store.mine?.stickers.length ?? 0) < 10 && boardRef.current!.addSticker(kind)} />
            ))}
          </div>
        )}
        <div className="sg-tools">
          <Tool icon="words" label="Words" isOn={isWriting} onClick={() => tell('words')} />
          <Tool icon="pen" label="Pen" isOn={!isWriting && tray === 'pens'} onClick={() => { open('pens'); tell('draw'); }} />
          <Tool icon="sticker" label="Sticker" isOn={!isWriting && tray === 'stickers'} onClick={() => { open('stickers'); tell('draw'); }} />
          <Tool icon={hasPhoto ? 'close' : 'photo'} label={hasPhoto ? 'No photo' : 'Photo'} onClick={() => (hasPhoto ? void store.setPhoto(null) : fileRef.current!.click())} />
          <Tool icon="undo" label="Undo" onClick={undo} />
          <button type="button" className="sg-done" onClick={() => tell('done')}>{isChecking ? 'Checking' : 'Done'}</button>
        </div>
        <input ref={fileRef} type="file" accept="image/*" hidden onChange={(e) => { void addPhoto(e.target.files?.[0]); e.target.value = ''; }} />
      </div>
    </div>
  );
};
