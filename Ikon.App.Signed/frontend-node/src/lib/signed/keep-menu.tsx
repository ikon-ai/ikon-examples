import { useState } from 'react';
import type { CardData } from './example';
import { Icon } from './icons';
import { saveFile, toPdf, toPicture } from './save/keep';
import type { CardStore } from './store';

/** Saves the card on the device. */
export const KeepMenu = ({ store }: { store: CardStore }) => {
  const [isOpen, setIsOpen] = useState(false);
  const [isSaving, setIsSaving] = useState(false);
  const [problem, setProblem] = useState('');

  const save = async (make: () => Promise<Blob>, ending: string) => {
    setProblem('');
    setIsSaving(true);
    try {
      saveFile(await make(), `${store.cover!.title.replace(/[\\/:*?"<>|]/g, '').trim() || 'Card'}.${ending}`);
      setIsOpen(false);
    } catch (e) {
      console.warn('The card could not be saved:', e);
      setProblem("The file couldn't be saved. Try again.");
    } finally {
      setIsSaving(false);
    }
  };
  const data = (): CardData => ({ cover: store.cover!, signatures: store.signatures, spots: store.spots, song: store.song });

  return (
    <div className="sg-keep">
      {isOpen && (
        <div className="sg-choices">
          {problem && <p role="alert">{problem}</p>}
          <button type="button" disabled={isSaving} onClick={() => void save(() => toPdf(data()), 'pdf')}>To print, as PDF</button>
          <button type="button" disabled={isSaving} onClick={() => void save(() => toPicture(data()), 'jpg')}>One picture</button>
          {store.song && <button type="button" disabled={isSaving} onClick={() => void save(() => store.songFile(), 'mp3')}>The song</button>}
        </div>
      )}
      <button type="button" className="sg-hear" aria-expanded={isOpen} onClick={() => setIsOpen(!isOpen)}>
        <Icon name={isOpen ? 'close' : 'keep'} />
        {isSaving ? 'Saving' : 'Keep'}
      </button>
    </div>
  );
};
