import { useId, useLayoutEffect, useMemo, useRef } from 'react';
import type { ResponseRow, Section } from '../lib/api';
import { formatScaleAnswer } from '../lib/scale';
import { useDraft } from '../workspace';
import '../reader.css';

type Answer = ResponseRow['answers'][number];
type Props = { id: string; responses: ResponseRow[]; sections?: Section[] };

const shortDate = new Intl.DateTimeFormat('da-DK', { timeZone: 'Europe/Copenhagen', day: 'numeric', month: 'short' });
const fullDate = new Intl.DateTimeFormat('da-DK', { timeZone: 'Europe/Copenhagen', dateStyle: 'medium', timeStyle: 'medium' });

function valueOf(answer: Answer) {
  const q = answer.question;
  if (q.type === 'SCALE') return formatScaleAnswer(answer.scaleValue, q.scaleMin, q.scaleLabels);
  if (q.type === 'TEXT') return answer.textValue || '–';
  const options = q.type === 'YES_NO' ? ['Ja', 'Nej'] : q.choiceOptions ?? [];
  return answer.choiceIndexes?.map(i => options[i]).filter(Boolean).join(', ') || '–';
}

function AnswerSheet({ answers, sections }: { answers: Answer[]; sections?: Section[] }) {
  // Question order restarts in each section. Keep matrix rows under one heading.
  const groups = new Map<string, Answer[]>();
  for (const answer of answers) {
    const key = answer.question.id;
    if (!groups.has(key)) groups.set(key, []);
    groups.get(key)!.push(answer);
  }
  const order = new Map(sections?.flatMap(section => section.questions).map((q, i) => [q.id, i]));
  const rank = (a: Answer) => order.get(a.question.id) ?? order.size + a.question.order;
  const questions = [...groups.values()].sort(([a], [b]) => rank(a) - rank(b));

  if (!questions.length) return <p>Ingen svar i denne besvarelse.</p>;
  return <div className="reader-sheet">
    {questions.map(rows => {
      const q = rows[0].question;
      return <section key={q.id}>
        <h3>{q.text}</h3>
        {rows.sort((a, b) => (a.matrixItemIndex ?? 0) - (b.matrixItemIndex ?? 0)).map(answer => {
          const index = answer.matrixItemIndex;
          return <div key={answer.id} className="reader-answer">
            {index != null && <span>{q.matrixItems?.[index] || 'Udsagn ' + (index + 1)}</span>}
            {q.type === 'TEXT'
              ? <blockquote>{valueOf(answer)}</blockquote>
              : <strong>{valueOf(answer)}</strong>}
          </div>;
        })}
      </section>;
    })}
  </div>;
}

export function ResponseReader({ id, responses, sections }: Props) {
  const [query, setQuery] = useDraft('reader/query/' + id, '');
  const [textOnly, setTextOnly] = useDraft('reader/text/' + id, false);
  const [selectedId, setSelectedId] = useDraft('reader/selected/' + id, responses[0]?.id ?? '');
  const name = useId();
  const active = useRef<HTMLLabelElement>(null);

  // The API is newest first. Assign numbers before filtering or searching.
  const entries = useMemo(() => responses.map((row, i) => ({
    row,
    number: responses.length - i,
    texts: row.answers.filter(a => a.question.type === 'TEXT' && a.textValue?.trim()).length,
    values: row.answers.map(valueOf).join('\n').toLocaleLowerCase('da-DK'),
  })), [responses]);
  const filter = query.trim().toLocaleLowerCase('da-DK');
  const matches = entries.filter(entry => (!textOnly || entry.texts > 0) &&
    (!filter || filter === '#' + entry.number || filter === String(entry.number) || entry.values.includes(filter)));
  const position = Math.max(0, matches.findIndex(entry => entry.row.id === selectedId));
  const selected = matches[position];

  useLayoutEffect(() => {
    // Keep the selected row visible without moving the whole page on search.
    const item = active.current;
    const list = item?.parentElement;
    if (!item || !list) return;
    if (item.offsetTop < list.scrollTop) list.scrollTop = item.offsetTop;
    else if (item.offsetTop + item.offsetHeight > list.scrollTop + list.clientHeight)
      list.scrollTop = item.offsetTop + item.offsetHeight - list.clientHeight;
  }, [position, selected?.row.id, matches.length]);

  if (!responses.length) return <div className="results-empty">Ingen besvarelser at vise.</div>;

  return <div className="response-reader">
    <section className="reader-index" aria-label="Vælg besvarelse">
      <div className="reader-tools">
        <input type="search" autoComplete="off" spellCheck={false} aria-label="Søg i besvarelser"
          placeholder="Søg i svar eller skriv #3" value={query} onChange={e => setQuery(e.target.value)} />
        <div>
          <label><input type="checkbox" checked={textOnly} onChange={e => setTextOnly(e.target.checked)} />
            Kun med fritekst</label>
          <span role="status">{filter || textOnly ? matches.length + ' af ' + entries.length : entries.length + ' svar'}</span>
        </div>
      </div>
      {selected && <>
        <div className="reader-options" role="radiogroup" aria-label="Besvarelser">
          {matches.map(({ row, number, texts }, i) => (
            <label key={row.id} ref={i === position ? active : null} className="reader-option">
              <input type="radio" name={name} checked={i === position} onChange={() => setSelectedId(row.id)}
                aria-label={'Svar #' + number + (texts ? ', ' + texts + ' fritekstsvar' : '')} />
              <strong>Svar #{number}</strong>
              {texts > 0 && <span className="reader-texts" title={texts + ' fritekstsvar'}>
                <svg width="16" height="16" viewBox="0 0 24 24" aria-hidden="true">
                  <path d="M5 4h14a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2h-9l-6 4v-4a2 2 0 0 1-1-2V6a2 2 0 0 1 2-2Z M8 9h8 M8 13h5" />
                </svg>{texts}
              </span>}
              <time dateTime={row.submittedAt}>{shortDate.format(new Date(row.submittedAt))}</time>
            </label>
          ))}
        </div>
        <select className="reader-select" aria-label="Vælg besvarelse" value={selected.row.id}
          onChange={e => setSelectedId(e.target.value)}>
          {matches.map(({ row, number, texts }) =>
            <option key={row.id} value={row.id}>Svar #{number}{texts ? ' · ' + texts + ' fritekstsvar' : ''}</option>)}
        </select>
      </>}
    </section>
    {selected ? <article className="reader-detail">
      <header>
        <div>
          <h2 aria-live="polite">Svar #{selected.number}</h2>
          <time dateTime={selected.row.submittedAt}>{fullDate.format(new Date(selected.row.submittedAt))}</time>
        </div>
        <div className="reader-pager">
          <button type="button" aria-label="Forrige besvarelse" disabled={!position}
            onClick={() => setSelectedId(matches[position - 1].row.id)}>←</button>
          <span>{position + 1} / {matches.length}</span>
          <button type="button" aria-label="Næste besvarelse" disabled={position + 1 >= matches.length}
            onClick={() => setSelectedId(matches[position + 1].row.id)}>→</button>
        </div>
      </header>
      <AnswerSheet answers={selected.row.answers} sections={sections} />
    </article> : <div className="reader-empty">
      <h2>Ingen besvarelser matcher</h2>
      <button className="btn ghost" type="button" onClick={() => { setTextOnly(false); setQuery(''); }}>
        Ryd filtre
      </button>
    </div>}
  </div>;
}
