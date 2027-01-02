import './hum.css';

import { memo, useCallback, useEffect, useMemo, useRef, useState, type ButtonHTMLAttributes, type PointerEvent } from 'react';
import { type IkonUiComponentResolver, type UiComponentRendererProps, useUiNode } from '@ikonai/sdk-react-ui';
import type { BandInfo } from './band';
import type { EarProblem } from './ear';
import { Pads } from './pads';
import { Play } from './play';
import { CHOICES, DRUMS, PEOPLE, PLAYERS } from './players';
import { Stage, type Spot } from './scene/stage';
import { renderSong, save, toWav } from './sound/download';
import { TuneLine } from './tune-line';

type Humming = 'no' | 'asking' | 'tune' | 'part';

const PROBLEMS: Record<EarProblem, string> = {
  denied: 'The microphone is not allowed. Allow it in the browser, or play a player yourself.',
  missing: 'No microphone was found. Press a player to play it yourself.',
  broken: 'The microphone did not start. Try again.',
};
const NOTHING = 'No tune was heard. Come closer and hum again.';

/** A press this short was not meant to be held: the hum goes on until the next press. */
const TAP_MS = 380;

const ICONS = {
  mic: 'M12 3a3 3 0 0 0-3 3v6a3 3 0 0 0 6 0V6a3 3 0 0 0-3-3M5 11a7 7 0 0 0 14 0M12 18v3',
  undo: 'M9 7L4 12l5 5M4 12h11a5 5 0 0 1 0 10h-2',
  voice: 'M4 12h2M9 7v10M14 4v16M19 9v6M21 3v4M19 5h4',
  heart: 'M12 20s-7.5-4.6-7.5-10A4.3 4.3 0 0 1 12 7.3 4.3 4.3 0 0 1 19.5 10C19.5 15.4 12 20 12 20z',
  download: 'M12 4v11M7 11l5 5 5-5M5 20h14',
  sound: 'M4 9.5v5h3.5L12 18.5v-13L7.500 9.500zM16 9a4.500 4.500 0 0 1 0 6M18.500 6.500a8 8 0 0 1 0 11',
  mute: 'M4 9.5v5h3.5L12 18.5v-13L7.500 9.500zM16.500 9.500l5 5M21.500 9.500l-5 5',
  play: 'M8 5l11 7-11 7z',
};

const Icon = ({ name }: { name: keyof typeof ICONS }) => (
  <svg viewBox="0 0 24 24" className="hum-icon" aria-hidden="true">
    <path d={ICONS[name]} />
  </svg>
);

const Small = ({ icon, label, className = '', ...rest }: { icon: keyof typeof ICONS; label: string } & ButtonHTMLAttributes<HTMLButtonElement>) => (
  <button type="button" className={`hum-small ${className}`} {...rest}>
    <i><Icon name={icon} /></i>
    <span>{label}</span>
  </button>
);

const HumStage = memo(function HumStage({ nodeId, context, className }: UiComponentRendererProps) {
  const node = useUiNode(context.store, nodeId);
  const rootRef = useRef<HTMLDivElement>(null);
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const topRef = useRef<HTMLDivElement>(null);
  const dockRef = useRef<HTMLDivElement>(null);
  const playRef = useRef<Play | null>(null);
  const [humming, setHumming] = useState<Humming>('no');
  const [isTapped, setIsTapped] = useState(false);
  const [problem, setProblem] = useState('');
  const [isSoundOn, setIsSoundOn] = useState(false);
  const [isMuted, setIsMuted] = useState(false);
  const [isSaving, setIsSaving] = useState(false);
  const [menu, setMenu] = useState(-1);
  const [spots, setSpots] = useState<Spot[]>([]);
  const [isNarrow, setIsNarrow] = useState(false);

  const props = node?.props ?? {};
  const bandText = String(props.band ?? '');
  const me = Number(props.me ?? 0);
  const isMenuOpen = props.isMenuOpen === true;
  const sendVoiceFor = String(props.sendVoiceFor ?? '');
  const tellId = String(props.tellId ?? '');
  const band = useMemo(() => (bandText ? (JSON.parse(bandText) as BandInfo) : null), [bandText]);
  const { client } = context;
  const mine = band?.players.findIndex((p) => p.takenBy === me) ?? -1;
  const myColor = PEOPLE[band?.people.find((p) => p.client === me)?.color ?? 0];

  const tell = useCallback((what: string) => context.dispatchAction(tellId, what), [context, tellId]);

  useEffect(() => {
    const canvas = canvasRef.current!;
    if (!client) return;
    const isCalm = matchMedia('(prefers-reduced-motion: reduce)').matches;
    let stage: Stage;
    try {
      stage = new Stage(canvas, matchMedia('(pointer: coarse)').matches, isCalm);
    } catch (e) {
      console.warn('The stage can not be drawn:', e);
      canvas.dataset.failed = 'true';
      return;
    }
    const play = new Play(client, stage);
    playRef.current = play;
    play.onSound = setIsSoundOn;

    const covered = (): [number, number] => [topRef.current?.getBoundingClientRect().bottom ?? 0, canvas.clientHeight - (dockRef.current?.getBoundingClientRect().top ?? canvas.clientHeight)];
    const fit = () => {
      stage.resize(canvas.clientWidth, canvas.clientHeight, ...covered());
      setSpots(stage.spots());
      setIsNarrow(canvas.clientWidth < 700);
    };
    play.onSlow = () => stage.ease(...covered());
    const size = new ResizeObserver(fit);
    size.observe(canvas);
    size.observe(topRef.current!);
    size.observe(dockRef.current!);

    let last = performance.now();
    let frame = 0;
    const tick = (now: number) => {
      frame = requestAnimationFrame(tick);
      const dt = Math.min(0.1, Math.max(0.001, (now - last) / 1000));
      last = now;
      play.frame(dt);
    };
    frame = requestAnimationFrame(tick);
    const wake = () => play.live.wake();
    window.addEventListener('pointerdown', wake);
    window.addEventListener('keydown', wake);
    return () => {
      cancelAnimationFrame(frame);
      size.disconnect();
      window.removeEventListener('pointerdown', wake);
      window.removeEventListener('keydown', wake);
      play.close();
      playRef.current = null;
    };
  }, [client]);

  useEffect(() => {
    if (band) playRef.current?.setBand(band);
  }, [band, client]);

  // The music is sent when the page is there to receive it
  const openRef = useRef<unknown>(null);
  useEffect(() => {
    if (!client || !tellId || openRef.current === client) return;
    openRef.current = client;
    tell('open');
  }, [client, tellId, tell]);

  const sentRef = useRef('');
  useEffect(() => {
    if (!sendVoiceFor || sentRef.current === sendVoiceFor) return;
    sentRef.current = sendVoiceFor;
    const [song, take] = sendVoiceFor.split(':');
    playRef.current?.sendVoice(song, Number(take));
  }, [sendVoiceFor]);

  // Humming: hold and let go, or press once to begin and once to end

  const pressRef = useRef({ at: 0, isDown: false });

  const begin = useCallback(async (what: 'tune' | 'part') => {
    const play = playRef.current;
    if (!play || play.isHumming) return;
    setProblem('');
    setMenu(-1);
    setIsTapped(false);
    setHumming('asking');
    tell(`humming:${what}`);
    const wrong = await play.startHum(what);
    if (wrong || !play.isHumming) {
      setHumming('no');
      tell('humming:');
      if (wrong) setProblem(PROBLEMS[wrong]);
      return;
    }
    // The question about the microphone took the finger away, so the hum ends with another press
    if (!pressRef.current.isDown) setIsTapped(true);
    setHumming(what);
  }, [tell]);

  const end = useCallback(() => {
    const play = playRef.current;
    if (!play?.isHumming) return;
    const heard = play.finishHum();
    setHumming('no');
    setIsTapped(false);
    if (heard === 'nothing') {
      setProblem(NOTHING);
      tell('humming:');
    } else if (heard === 'tune') tell(`voice:${play.take}`);
  }, [tell]);

  useEffect(() => {
    if (!problem) return;
    const timer = window.setTimeout(() => setProblem(''), 7000);
    return () => window.clearTimeout(timer);
  }, [problem]);

  useEffect(() => {
    if (playRef.current) playRef.current.onHumOver = end;
  }, [end, client]);

  const press = useCallback((what: 'tune' | 'part') => {
    if (humming !== 'no') {
      pressRef.current.isDown = false;
      if (humming !== 'asking') end();
      return;
    }
    pressRef.current = { at: performance.now(), isDown: true };
    void begin(what);
  }, [humming, begin, end]);

  const release = useCallback(() => {
    if (!pressRef.current.isDown) return;
    pressRef.current.isDown = false;
    if (performance.now() - pressRef.current.at < TAP_MS || humming === 'asking') setIsTapped(true);
    else end();
  }, [humming, end]);

  // A finger can lift anywhere, and not every browser tells the button that it pressed. The window always hears it
  const releaseRef = useRef(release);
  releaseRef.current = release;
  useEffect(() => {
    const up = () => releaseRef.current();
    window.addEventListener('pointerup', up);
    window.addEventListener('pointercancel', up);
    window.addEventListener('blur', up);
    return () => {
      window.removeEventListener('pointerup', up);
      window.removeEventListener('pointercancel', up);
      window.removeEventListener('blur', up);
    };
  }, []);

  const isKeyboardFree = !isMenuOpen && menu < 0;
  useEffect(() => {
    if (!isKeyboardFree) return;
    const isForHum = (e: KeyboardEvent) => e.code === 'Space' && !(e.target instanceof HTMLElement && e.target.closest('input, textarea, button, a, [role="button"], [contenteditable="true"]'));
    const down = (e: KeyboardEvent) => {
      if (!isForHum(e)) return;
      e.preventDefault();
      if (!e.repeat) press('tune');
    };
    const up = (e: KeyboardEvent) => {
      if (e.code === 'Space') release();
    };
    window.addEventListener('keydown', down);
    window.addEventListener('keyup', up);
    return () => {
      window.removeEventListener('keydown', down);
      window.removeEventListener('keyup', up);
    };
  }, [isKeyboardFree, press, release]);

  const holdProps = (what: 'tune' | 'part') => ({
    onPointerDown: (e: PointerEvent<HTMLButtonElement>) => {
      if (e.button !== 0) return;
      e.currentTarget.setPointerCapture(e.pointerId);
      press(what);
    },
    onPointerUp: release,
    onPointerCancel: release,
    onKeyDown: (e: React.KeyboardEvent) => {
      if (e.key !== ' ' && e.key !== 'Enter') return;
      e.preventDefault();
      if (!e.repeat) press(what);
    },
    onKeyUp: (e: React.KeyboardEvent) => {
      if (e.key === ' ' || e.key === 'Enter') release();
    },
    onContextMenu: (e: React.MouseEvent) => e.preventDefault(),
  });

  const download = async () => {
    const cue = playRef.current?.live.latest;
    if (!cue || isSaving) return;
    setIsSaving(true);
    try {
      save(toWav(await renderSong(cue)), `${band?.name.replace(/[^\p{L}\p{N} -]/gu, '').trim() || 'My tune'}.wav`);
    } catch (e) {
      console.warn('The song could not be made into a file:', e);
      setProblem('The song could not be saved. Try again.');
    } finally {
      setIsSaving(false);
    }
  };

  const pressPad = useCallback((pad: number, loud: number) => {
    if (mine >= 0) playRef.current?.press(mine, pad, loud);
  }, [mine]);

  const choose = (what: string) => {
    setMenu(-1);
    tell(what);
  };

  if (!band) return null;

  const isBusy = humming !== 'no';
  const others = band.people.filter((p) => p.client !== me);
  const singer = others.find((p) => p.humming);
  const status = humming === 'asking' ? 'Allow the microphone' : isBusy ? (isTapped ? 'Press when you are done' : 'Let go when you are done') : singer ? `${PEOPLE[singer.color].name} is humming` : band.isThinking ? 'The band is thinking' : band.reply;
  const player = band.players[menu];

  return (
    <div className={`hum ${isBusy ? 'is-listening' : ''} ${className ?? ''}`} ref={rootRef}>
      <canvas ref={canvasRef} className="hum-stage" role="img" aria-label="Five fur puppets with their instruments on a round stage" />

      <div className="hum-top" ref={topRef}>
        <div className="hum-title">
          <h2>{isBusy ? (humming === 'part' ? 'Hum a second voice' : 'Hum, whistle or tap') : band.name || 'Your tune'}</h2>
          <p>{isBusy ? '\u00a0' : `${band.style}, ${band.key}, ${Math.round(band.tempo)} beats a minute`}</p>
        </div>
        <TuneLine key={band.isTapped ? 'tapped' : 'sung'} band={band} playRef={playRef} isHumming={isBusy} barsShown={isNarrow ? 4 : 8} tell={tell} />
      </div>

      {!isBusy && spots.map((s, i) => {
        const p = band.players[i];
        const by = band.people.find((x) => x.client === p.takenBy);
        return (
          <button
            key={PLAYERS[i].name}
            type="button"
            className={`hum-player ${p.isOut && !by ? 'is-out' : ''}`}
            style={{ left: s.x, top: s.y, width: s.width, height: s.height, zIndex: i === DRUMS ? 1 : i < 3 ? 2 : 3 }}
            aria-label={`${PLAYERS[i].name}: ${p.soundName}${p.isLead ? ', has the tune' : ''}${p.isOut && !by ? ', sits out' : ''}${by ? `, played by ${by.client === me ? 'you' : PEOPLE[by.color].name}` : ''}`}
            aria-expanded={menu === i}
            onClick={() => (mine === i ? undefined : setMenu(menu === i ? -1 : i))}
          >
            {by && <span className="hum-by" style={{ background: PEOPLE[by.color].color }}>{by.client === me ? 'You' : PEOPLE[by.color].name}</span>}
          </button>
        );
      })}

      {player && (
        <>
          <button type="button" className="hum-away" aria-label="Close" onClick={() => setMenu(-1)} />
          <div className="hum-menu" role="dialog" aria-label={PLAYERS[menu].name} style={{ '--x': `${spots[menu]?.x ?? 0}px`, '--y': `${(spots[menu]?.y ?? 0) + (spots[menu]?.height ?? 0) * 0.45}px`, '--player': PLAYERS[menu].color } as React.CSSProperties} onKeyDown={(e) => e.key === 'Escape' && setMenu(-1)}>
            {!player.takenBy && <button type="button" autoFocus onClick={() => choose(`take:${menu}`)}>Play it yourself</button>}
            {menu !== DRUMS && !player.isLead && <button type="button" onClick={() => choose(`lead:${menu}`)}>Give it the tune</button>}
            {!player.takenBy && <button type="button" onClick={() => choose(`${player.isOut ? 'in' : 'out'}:${menu}`)}>{player.isOut ? 'Come in' : 'Sit out'}</button>}
            {CHOICES[menu] && (
              <div className="hum-sounds">
                {CHOICES[menu].map(([id, name]) => (
                  <button key={id} type="button" aria-pressed={player.sound === id} onClick={() => choose(`sound:${id}`)}>{name}</button>
                ))}
              </div>
            )}
          </div>
        </>
      )}

      <div className={`hum-dock ${mine >= 0 ? 'has-pads' : ''}`} ref={dockRef}>
        {(problem || status) && <p className={`hum-status ${problem ? 'is-problem' : ''}`} role="status">{problem || status}</p>}
        {band.isWaiting ? (
          <button type="button" className="hum-big" onClick={() => choose('play')} aria-label={`Play ${band.name}`}>
            <Icon name="play" />
            <span>Play</span>
          </button>
        ) : mine >= 0 && !isBusy ? (
          <div className="hum-mine" style={{ '--player': PLAYERS[mine].color, '--me': myColor.color } as React.CSSProperties}>
            <Pads player={mine} isKeyboardFree={isKeyboardFree} onPress={pressPad} />
            <button type="button" className="hum-give" onClick={() => choose('give')}>{`Give ${PLAYERS[mine].name.toLowerCase()} back to the band`}</button>
          </div>
        ) : (
          <div className="hum-row">
            <div className="hum-side">
              {!isBusy && band.canUndo && <Small icon="undo" label="Undo" onClick={() => tell('undo')} />}
              {/* It stays in the page while it is held, only out of sight: a button that is taken away never hears the finger lift */}
              {!band.isGuestTune && <Small icon="voice" label="Add voice" style={isBusy ? { visibility: 'hidden' } : undefined} {...holdProps('part')} />}
            </div>
            <button type="button" className={`hum-big ${isBusy ? 'is-on' : ''}`} aria-label={isBusy ? 'Done' : 'Hum a tune'} {...holdProps('tune')}>
              <Icon name="mic" />
              <span>{isBusy ? (isTapped ? 'Done' : 'Let go') : 'Hold and hum'}</span>
            </button>
            <div className="hum-side">
              {!isBusy && !band.isGuestTune && (
                <>
                  <Small icon="heart" label={band.isKept ? 'Share' : 'Keep'} className={band.isKept ? 'is-kept' : ''} onClick={() => tell('keep')} />
                  <Small icon="download" label={isSaving ? 'Saving' : 'Download'} disabled={isSaving} onClick={() => void download()} />
                </>
              )}
            </div>
          </div>
        )}
      </div>

      <button type="button" className="hum-mute" aria-label={isMuted ? 'Sound on' : 'Sound off'} aria-pressed={isMuted} onClick={() => {
        playRef.current?.live.setMuted(!isMuted);
        setIsMuted(!isMuted);
      }}>
        <Icon name={isMuted ? 'mute' : 'sound'} />
      </button>

      {!isSoundOn && !band.isWaiting && !isBusy && <button type="button" className="hum-hear" onClick={() => playRef.current?.live.wake()}><Icon name="sound" />Tap to listen</button>}
      <p className="hum-blank">This browser can not draw the stage. Try another browser.</p>
    </div>
  );
});

export function createHumResolver(): IkonUiComponentResolver {
  return (node) => (node.type === 'hum-stage' ? HumStage : undefined);
}
