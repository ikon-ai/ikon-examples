import type { Tool } from './watch';

/** The pictures on the tray. */
export function ToolIcon({ tool }: { tool: Tool }) {
  switch (tool) {
    case 'rain':
      return (
        <svg viewBox="0 0 48 48" aria-hidden="true">
          <path d="M13 29a8 8 0 0 1 .6-16A11 11 0 0 1 34.500 14.500 7.500 7.500 0 0 1 35 29Z" fill="#8fb6de" />
          <path d="M13 24a8 8 0 0 1 .6-11A11 11 0 0 1 34.500 14.500 7.500 7.500 0 0 1 40 20c-6 4-19 6-27 4Z" fill="#c9def2" />
          <path d="M16 33l-2.500 7M25 33l-2.500 7M34 33l-2.500 7" stroke="#3f8fd0" strokeWidth="3.400" strokeLinecap="round" />
        </svg>
      );
    case 'seed':
      return (
        <svg viewBox="0 0 48 48" aria-hidden="true">
          <path d="M24 42V24" stroke="#5d8f3a" strokeWidth="3.600" strokeLinecap="round" />
          <path d="M24 27C10 28 7 18 7 11c11-1 17 5 17 16Z" fill="#7dbb45" />
          <path d="M24 23c0-10 6-16 17-15 0 8-4 16-17 15Z" fill="#a5d75d" />
          <ellipse cx="24" cy="42" rx="10" ry="3.200" fill="#b07a4e" />
        </svg>
      );
    case 'star':
      return (
        <svg viewBox="0 0 48 48" aria-hidden="true">
          <path d="M24 5.500l5.400 11.600 12.700 1.600-9.400 8.700 2.500 12.600L24 33.700 12.800 40l2.500-12.600-9.400-8.700 12.700-1.600Z" fill="#ffc23d" stroke="#ffc23d" strokeWidth="3" strokeLinejoin="round" />
          <path d="M24 9l3.800 9.600L24 30Z" fill="#ffe08a" />
        </svg>
      );
    case 'fish':
      return (
        <svg viewBox="0 0 48 48" aria-hidden="true">
          <path d="M13 24L4 15c-.6 6-.6 12 0 18Z" fill="#ef6b45" stroke="#ef6b45" strokeWidth="2" strokeLinejoin="round" />
          <path d="M10 24c6-10 14-13 21-12 7 1 11 7 13 12-2 5-6 11-13 12-7 1-15-2-21-12Z" fill="#ff8f5a" />
          <path d="M12 26c8 5 21 6 31 0-2.500 4.500-6 9-12 10-7 1-14-2-19-10Z" fill="#ffc59a" />
          <circle cx="35" cy="21" r="2.400" fill="#2c1b3d" />
        </svg>
      );
  }
}
