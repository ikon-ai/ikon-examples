import { useEffect, useState, type FormEvent } from 'react';
import { SHIFT_NAMES, type Act, type Board } from './types';

type Row = { key: string; id: string | null; name: string; hours: number; hasSkill: boolean };

const HOURS = [40, 37.5, 30, 22.5, 20, 15];

let nextKey = 0;
const newKey = () => `new-${nextKey++}`;

/** Each person works at most five shifts in seven days, so a day can't need more than this many of them. */
const mostADay = (people: number) => Math.max(1, Math.floor((people * 5) / 7));

/** A cover that a team of this size can fill: the largest shift is lowered until a day needs no more people than can work it. */
function fit(cover: number[], people: number): number[] {
  const fitted = [...cover];
  while (fitted.reduce((sum, count) => sum + count, 0) > mostADay(people)) fitted[fitted.indexOf(Math.max(...fitted))]--;
  return fitted;
}

/**
 * The manager's form for the team: its name, its people with their hours and whether they can take charge, and how many people each shift needs.
 * It stays open until the server has taken it, and shows a refusal with everything that was typed still there.
 */
export function TeamForm({ board, act, refusal, onClose }: { board: Board; act: Act; refusal: string; onClose: () => void }) {
  const [name, setName] = useState(board.team.name);
  const [rows, setRows] = useState<Row[]>(() => board.people.map((person) => ({ key: person.id, id: person.id, name: person.name, hours: person.hours ?? 40, hasSkill: person.hasSkill })));
  const [weekday, setWeekday] = useState(board.team.weekday);
  const [weekend, setWeekend] = useState(board.team.weekend);
  const [needsSkill, setNeedsSkill] = useState(board.team.needsSkill);
  const [start, setStart] = useState(board.team.start);
  const [weeks, setWeeks] = useState(board.team.days.length > 14 ? 4 : 2);
  const [pasted, setPasted] = useState('');
  const [fitted, setFitted] = useState('');
  // The team the form was opened on. The server refuses a form whose team has been changed from another page since
  const [version] = useState(board.team.v);
  const [sentAt, setSentAt] = useState<number | null>(null);
  // Sent and not answered. A refusal ends the sending, and the form stays with what was typed
  const isSending = sentAt !== null && !(refusal && !board.isSaving);

  useEffect(() => {
    if (sentAt !== null && board.formDone > sentAt) onClose();
  }, [board.formDone, sentAt, onClose]);
  const isExample = board.mode === 'example';
  const isFull = rows.length >= board.limits.people;

  const change = (key: string, more: Partial<Row>) => setRows((old) => old.map((row) => (row.key === key ? { ...row, ...more } : row)));

  const takePasted = () => {
    const names = pasted
      .split(/[\n,;]+/)
      .map((line) => line.trim().slice(0, board.limits.name))
      .filter((line) => line.length > 0)
      .slice(0, board.limits.people);
    if (names.length < 2) return;
    setRows(names.map((line) => ({ key: newKey(), id: null, name: line, hours: 40, hasSkill: false })));
    setPasted('');
    // Nobody in a pasted list can take charge yet, and the cover was set for the team before: both are fitted, so that the first plan can be made
    const cover = [fit(weekday, names.length), fit(weekend, names.length)];
    const isLower = cover[0].some((count, k) => count !== weekday[k]) || cover[1].some((count, k) => count !== weekend[k]);
    setWeekday(cover[0]);
    setWeekend(cover[1]);
    setFitted(`${needsSkill ? `Nobody in the list can ${board.team.skill.toLowerCase()} yet, so no shift needs it now. Tick “Charge” for those who can, then tick the need again. ` : ''}${isLower ? `The cover was lowered to what ${names.length} people can fill.` : ''}`);
    setNeedsSkill(false);
  };

  const save = (event: FormEvent) => {
    event.preventDefault();
    if (isSending) return;
    setSentAt(board.formDone);
    act('team', { form: { name, people: rows.map((row) => ({ id: row.id, name: row.name, hours: row.hours, hasSkill: row.hasSkill })), weekday, weekend, needsSkill, start, weeks, v: version } });
  };

  const cover = (label: string, values: number[], set: (values: number[]) => void) => (
    <div className="ro-cover-row">
      <span>{label}</span>
      {SHIFT_NAMES.map((shift, k) => (
        <label key={shift}>
          {shift}
          <input type="number" min={0} max={rows.length} value={values[k]} onChange={(event) => set(values.map((value, at) => (at === k ? Math.max(0, Math.min(rows.length, Number(event.target.value) || 0)) : value)))} />
        </label>
      ))}
    </div>
  );

  return (
    <div className="ro-veil" role="dialog" aria-modal="true" aria-label="Team">
      <form className="ro-form" onSubmit={save}>
        <header>
          <h2>Team</h2>
          <button type="button" className="ro-x" aria-label="Close" onClick={onClose}>
            ×
          </button>
        </header>
        <div className="ro-form-body">
          <label className="ro-field">
            Name
            <input value={name} maxLength={board.limits.name} onChange={(event) => setName(event.target.value)} />
          </label>
          {isExample && (
            <div className="ro-cover-row">
              <span>Plan</span>
              <label>
                From
                <input type="date" value={start} min={board.limits.startMin} max={board.limits.startMax} onChange={(event) => setStart(event.target.value)} />
              </label>
              <label>
                Weeks
                <select value={weeks} onChange={(event) => setWeeks(Number(event.target.value))}>
                  <option value={2}>2</option>
                  <option value={4}>4</option>
                </select>
              </label>
            </div>
          )}
          <h3>Each shift needs</h3>
          {cover('Mon–Fri', weekday, setWeekday)}
          {cover('Sat–Sun', weekend, setWeekend)}
          <label className="ro-check">
            <input type="checkbox" checked={needsSkill} onChange={(event) => setNeedsSkill(event.target.checked)} />
            One who can {board.team.skill.toLowerCase()} on every shift
          </label>
          <h3>
            People <small>{rows.length}</small>
          </h3>
          <ul className="ro-people">
            {rows.map((row) => (
              <li key={row.key}>
                <input aria-label="Name" value={row.name} maxLength={board.limits.name} data-ikon-private="" onChange={(event) => change(row.key, { name: event.target.value })} />
                <select aria-label="Hours a week" value={row.hours} onChange={(event) => change(row.key, { hours: Number(event.target.value) })}>
                  {HOURS.map((hours) => (
                    <option key={hours} value={hours}>
                      {hours} h
                    </option>
                  ))}
                </select>
                <label className="ro-check" title={board.team.skill}>
                  <input type="checkbox" checked={row.hasSkill} onChange={(event) => change(row.key, { hasSkill: event.target.checked })} />
                  Charge
                </label>
                {board.people.some((person) => person.id === row.id && person.isClaimed) && (
                  <button
                    type="button"
                    className="ro-mini"
                    title="Somebody with the link picked this name. Free it when it was the wrong person: they keep nothing, and the right person can pick it."
                    aria-label={`Free the name ${row.name}`}
                    onClick={() => act('unclaim', { person: row.id })}
                  >
                    Free name
                  </button>
                )}
                <button type="button" className="ro-x" aria-label={`Remove ${row.name}`} onClick={() => setRows((old) => old.filter((other) => other.key !== row.key))}>
                  ×
                </button>
              </li>
            ))}
          </ul>
          <button type="button" className="ro-mini" disabled={isFull} onClick={() => setRows((old) => [...old, { key: newKey(), id: null, name: '', hours: 40, hasSkill: false }])}>
            Add a person
          </button>
          <label className="ro-field">
            Or paste a list of names, one on a line. The list replaces the people above.
            <textarea rows={3} value={pasted} data-ikon-private="" onChange={(event) => setPasted(event.target.value)} />
          </label>
          {pasted.trim().length > 0 && (
            <button type="button" className="ro-mini" onClick={takePasted}>
              Use these names
            </button>
          )}
          {fitted && <p className="ro-fine is-warn">{fitted}</p>}
          <p className="ro-fine">
            {isExample
              ? `Nobody else sees these names until you save the plan as your team, and they are checked first. The AI that reads a wish gets them with it. A name typed over one of the example’s is a new person, without that nurse’s invented wishes. The example holds ${board.limits.people} people.`
              : 'New names are checked before the team sees them. A corrected name changes nothing else. Any other change is solved again from the plan there is, and Undo takes that back. Removing a person removes their wishes.'}
          </p>
        </div>
        {refusal && !isSending && (
          <p className="ro-form-refusal" role="alert">
            {refusal}
          </p>
        )}
        <footer>
          <button type="button" className="ro-button" onClick={onClose}>
            Cancel
          </button>
          <button type="submit" className="ro-button is-accent" disabled={isSending}>
            {isSending ? 'Saving' : 'Save'}
          </button>
        </footer>
      </form>
    </div>
  );
}
