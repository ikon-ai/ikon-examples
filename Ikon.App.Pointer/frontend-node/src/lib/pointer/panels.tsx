import { type ReactNode, useEffect, useRef, useState } from 'react';
import { Icon } from './icons';
import type { Means } from './screen';
import type { Session } from './session';

function Panel({ title, onClose, children }: { title: string; onClose(): void; children: ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    ref.current!.showModal();
  }, []);
  return (
    <dialog ref={ref} className="pointer-panel" aria-label={title} onClose={onClose} onClick={(e) => e.target === ref.current && onClose()}>
      <div className="pointer-panel-in">
        <header>
          <h2>{title}</h2>
          <button type="button" className="pointer-round" aria-label="Close" onClick={onClose}><Icon name="close" /></button>
        </header>
        {children}
      </div>
    </dialog>
  );
}

const WHY: Record<string, string> = { ask: 'You asked', say: 'You said more', next: 'You pressed Next', lost: 'You said it was not there', changed: 'Your screen changed' };

/** The pictures exactly as they were sent. */
export function SentPanel({ session, onClose }: { session: Session; onClose(): void }) {
  return (
    <Panel title="Sent so far" onClose={onClose}>
      <p>These are the pictures the AI got, with the covers that were on them. They are deleted when you stop.</p>
      <div className="pointer-shots">
        {session.shots.map((shot) => (
          <figure key={shot.id}>
            <img src={shot.url} loading="lazy" alt={`Picture ${shot.id}, as it was sent`} />
            <figcaption>{`${shot.id}. ${WHY[shot.why] ?? ''}${shot.found > 0 ? `. Covered automatically: ${shot.found}` : ''}`}</figcaption>
          </figure>
        ))}
      </div>
    </Panel>
  );
}

export function PrivacyPanel({ means, onClose }: { means: Means; onClose(): void }) {
  return (
    <Panel title="What is sent" onClose={onClose}>
      <ul className="pointer-facts">
        <li>A picture of your screen goes to the AI when you ask, and when the screen changes during a step. Nothing goes while it stays the same.</li>
        <li>You can see every picture the AI got. Pause stops the sending at once.</li>
        <li>We keep no pictures, except those in a guide that you save. Claude, which runs at Amazon, looks at the pictures. Google makes the voice, and Groq turns what you say into text. None of them keeps anything or learns from it.</li>
        <li>Password dots, card numbers and the code beside them are covered before anything is sent. Pointer can miss some of them, so cover what matters yourself. A cover stays where you put it when a window moves.</li>
        <li>Friends you let in see your screen with the same covers, for as long as they are here and you haven&apos;t paused.</li>
        <li>Pointer never presses or types anything.</li>
      </ul>
      <h3>In this browser</h3>
      <ul className="pointer-facts">
        <li>{means.canShare ? 'You can share a window or the whole screen.' : means.isPhone ? 'A phone lets no web page see other apps. Take a screenshot and choose it here, one for each step.' : 'This browser can’t share a screen. Take a screenshot and choose it here.'}</li>
        {means.canShare && (
          <li>
            {means.small === 'window'
              ? 'A small window stays on top of your other programs and shows you the place.'
              : means.small === 'picture'
                ? 'A small picture stays on top of your other programs. It has no buttons, so talk or come back here. Chrome and Edge on a computer have a window with buttons.'
                : 'There is no small window here. Put this page beside your program, or use Chrome or Edge on a computer.'}
          </li>
        )}
        <li>The voice tells you each step, so you can keep your eyes on your work.</li>
      </ul>
      <p className="pointer-credit">The practice photo was made with AI. Letters: Lexend, SIL Open Font License.</p>
    </Panel>
  );
}

/** The guide before it is saved. Only the pictures that are still here when the person presses Save leave this page. */
export function GuidePanel({ session, onClose }: { session: Session; onClose(): void }) {
  const [left, setLeft] = useState<ReadonlySet<number>>(() => new Set());
  const steps = [...session.steps].sort(([a], [b]) => a - b);
  return (
    <Panel title="Your guide" onClose={onClose}>
      <p>Anybody with the link can see this for 90 days, or until you delete it. Leave out the pictures they should not see. An AI checks the guide before it gets a link.</p>
      <ol className="pointer-pages">
        {steps.map(([number, step]) => (
          <li key={number} className={left.has(number) ? 'is-out' : ''}>
            <h3><span>{number}</span>{step.say}</h3>
            <img src={step.url} alt="" />
            <button type="button" onClick={() => setLeft((was) => {
              const now = new Set(was);
              if (!now.delete(number)) now.add(number);
              return now;
            })}>{left.has(number) ? 'Use this picture' : 'Leave this picture out'}</button>
          </li>
        ))}
      </ol>
      <footer>
        <button type="button" className="pointer-main" onClick={() => {
          session.saveGuide(left);
          onClose();
        }}><Icon name="book" />Save and get a link</button>
      </footer>
    </Panel>
  );
}
