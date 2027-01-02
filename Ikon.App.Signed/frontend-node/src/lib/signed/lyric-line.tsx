import type { Lyric } from './use-stage';

/** The words that are sung now, large enough to sing along. */
export const LyricLine = ({ lyric }: { lyric: Lyric | null }) => (
  <p className={`sg-lyric ${lyric ? 'is-on' : ''}`} aria-live="off">
    {lyric?.line.words.map((w, i) => (
      <span key={`${w.start}-${w.text}`} className={i < lyric.word ? 'is-sung' : ''}>{`${w.text} `}</span>
    ))}
  </p>
);
