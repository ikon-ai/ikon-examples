const PATHS = {
  play: 'M8 5.500v13l11-6.500z',
  stop: 'M7 7h10v10H7z',
  sound: 'M4 9.500v5h3.500L12 18.500v-13L7.500 9.500zM16 9a4.500 4.500 0 0 1 0 6M18.500 6.500a8 8 0 0 1 0 11',
  mute: 'M4 9.500v5h3.500L12 18.500v-13L7.500 9.500zM16.500 9.500l5 5M21.500 9.500l-5 5',
  back: 'M15 5l-7 7 7 7',
  next: 'M9 5l7 7-7 7',
  undo: 'M9 7L4 12l5 5M4 12h11a5 5 0 0 1 0 10h-2',
  pen: 'M4 20l1.200-5L16.500 3.700a2 2 0 0 1 2.800 0l1 1a2 2 0 0 1 0 2.800L9 18.800zM14 6.200l3.800 3.800',
  words: 'M5 6V4.500h14V6M12 4.500V19.500M9 19.500h6',
  sticker: 'M12 3.500a8.500 8.500 0 1 0 8.500 8.500zM12 3.500V8a4 4 0 0 0 4 4h4.500M8.500 14.500q2.500 2.500 5.500 1',
  photo: 'M4 8h3.500l1.500-2.500h6L16.500 8H20v11H4zM12 16.500a3.500 3.500 0 1 0 0-7 3.500 3.500 0 0 0 0 7z',
  keep: 'M12 4v11M7 11l5 5 5-5M5 20h14',
  close: 'M6 6l12 12M18 6L6 18',
};

export type IconName = keyof typeof PATHS;

export const Icon = ({ name }: { name: IconName }) => (
  <svg viewBox="0 0 24 24" className="sg-icon" aria-hidden="true">
    <path d={PATHS[name]} className={name === 'play' || name === 'stop' ? 'is-filled' : ''} />
  </svg>
);
