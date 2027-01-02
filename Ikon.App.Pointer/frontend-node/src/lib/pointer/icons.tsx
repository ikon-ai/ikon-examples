const PATHS = {
  screen: 'M3 5h18v11H3zM9 20h6M12 16v4',
  picture: 'M4 4h16v16H4zM4 16l5-5 4 4 3-3 4 4M15.500 8.500v.01',
  cover: 'M4 4h16v16H4zM4 14L14 4M4 20L20 4M10 20L20 10',
  window: 'M3 5h18v14H3zM12 12h7v5h-7z',
  pause: 'M8 5v14M16 5v14',
  play: 'M7 4.500l12 7.500-12 7.500z',
  stop: 'M6 6h12v12H6z',
  close: 'M6 6l12 12M18 6L6 18',
  mic: 'M12 3a3 3 0 0 0-3 3v6a3 3 0 0 0 6 0V6a3 3 0 0 0-3-3zM5 11a7 7 0 0 0 14 0M12 18v3',
  shield: 'M12 3l7 3v5c0 5-3 8-7 10-4-2-7-5-7-10V6zM9 12l2 2 4-4',
  book: 'M4 5c3-1 6-1 8 1 2-2 5-2 8-1v14c-3-1-6-1-8 1-2-2-5-2-8-1zM12 6v14',
};

export function Icon({ name }: { name: keyof typeof PATHS }) {
  return (
    <svg className="pointer-icon" viewBox="0 0 24 24" aria-hidden>
      <path d={PATHS[name]} />
    </svg>
  );
}
