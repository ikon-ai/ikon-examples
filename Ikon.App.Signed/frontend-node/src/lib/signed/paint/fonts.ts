/** The fonts of the card. The page loads them itself, because a canvas doesn't wait for a font. */
const FONTS: [family: string, file: string][] = [
  ['Caveat', 'caveat'],
  ['Covered By Your Grace', 'coveredbyyourgrace'],
  ['Patrick Hand', 'patrickhand'],
  ['Gochi Hand', 'gochihand'],
  ['Kalam', 'kalam'],
  ['Reenie Beanie', 'reeniebeanie'],
  ['Shrikhand', 'shrikhand'],
  ['Gloock', 'gloock'],
  ['Bagel Fat One', 'bagelfatone'],
  ['Pacifico', 'pacifico'],
];

let loading: Promise<void> | null = null;

export function loadFonts() {
  loading ??= Promise.all(
    FONTS.map(async ([family, file]) => {
      try {
        document.fonts.add(await new FontFace(family, `url(/fonts/${file}.woff2)`, { weight: '100 900' }).load());
      } catch (e) {
        // The words are drawn in the font of the device
        console.warn(`${family} could not be loaded:`, e);
      }
    }),
  ).then(() => undefined);
  return loading;
}

/** Fonts for the title on the front. */
export const TITLES = [
  { font: 'Shrikhand', size: 1 },
  { font: 'Gloock', size: 1.04 },
  { font: 'Bagel Fat One', size: 1.02 },
  { font: 'Pacifico', size: 0.92 },
];

/** Letters that a font lacks come from the device. */
export const withSpare = (font: string) => `"${font}", system-ui, sans-serif`;
