import type { SummaryQuestion } from '../lib/resultData';
import { useDraft } from '../workspace';
import { Bars } from './RatingOverview';
import { questionTypeLabel } from '../lib/questionTypes';
import { DivergingScaleChart } from './DivergingScaleChart';

export function ChoiceChart({ q }: { q: SummaryQuestion }) {
  return <article className="results-card r-question">
    <small>{q.answerCount} svar · {q.type === 'MULTI_CHOICE' ? 'Flere valg muligt' : questionTypeLabel(q.type)}</small>
    <h3>{q.text}</h3>
    {q.answerCount ? <Bars total={q.answerCount} items={q.options || []} /> : <p>Ingen svar på spørgsmålet.</p>}
  </article>;
}

export function Comments({ id, questions }: { id: string; questions: SummaryQuestion[] }) {
  const [query, setQuery] = useDraft('comments/' + id, '');
  const [selected, setSelected] = useDraft('commentQuestion/' + id, '');
  const search = query.trim().toLocaleLowerCase('da-DK');
  const matches = questions.filter(q => !selected || selected === q.questionId)
    .map(q => ({ ...q, texts: q.texts?.filter(text => text.toLocaleLowerCase('da-DK').includes(search)) ?? [] }))
    .filter(q => q.texts.length);
  return <div className="results-list">
    <div className="r-filters">
      <input type="search" autoComplete="off" spellCheck={false} aria-label="Søg i tekstsvar" placeholder="Søg i tekstsvar" value={query} onChange={e => setQuery(e.target.value)} />
      {questions.length > 1 && <select aria-label="Vælg tekstspørgsmål" value={selected} onChange={e => setSelected(e.target.value)}>
        <option value="">Alle tekstspørgsmål</option>
        {questions.map(q => <option key={q.questionId} value={q.questionId}>{q.text}</option>)}
      </select>}
    </div>
    {!matches.length && <p role="status">Ingen tekstsvar fundet.</p>}
    {matches.map(q => <section key={q.questionId} className="results-card r-question">
      <small>{q.texts.length} tekstsvar</small>
      <h2>{q.text}</h2>
      <div className="results-quote-grid">{q.texts.map((text, i) => <blockquote key={i} className="results-quote">{text}</blockquote>)}</div>
    </section>)}
  </div>;
}

export function Questions({ id, questions }: { id: string; questions: SummaryQuestion[] }) {
  const [selected, setSelected] = useDraft('question/' + id, '');
  return <div className="results-list">
    {questions.length > 1 && <select aria-label="Vælg spørgsmål" value={selected} onChange={e => setSelected(e.target.value)}>
      <option value="">Alle spørgsmål ({questions.length})</option>
      {questions.map((q, i) => <option key={q.questionId} value={q.questionId}>{i + 1}. {q.text}</option>)}
    </select>}
    {questions.filter(q => !selected || q.questionId === selected).map(q => {
      if (q.type !== 'SCALE' && q.type !== 'TEXT') return <ChoiceChart q={q} key={q.questionId} />;
      return <article key={q.questionId} className="results-card r-question">
        <small>{q.answerCount} {q.type === 'TEXT' ? 'tekstsvar' : q.answerCount === 1 ? 'vurdering' : 'vurderinger'}</small>
        <h2>{q.text}</h2>
        {!q.answerCount ? <p>Ingen svar på spørgsmålet.</p> : q.type === 'SCALE'
          ? <DivergingScaleChart question={q} />
          : <div className="results-quote-grid">
            {q.texts?.map((text, i) => <blockquote className="results-quote" key={i}>{text}</blockquote>)}
          </div>}
      </article>;
    })}
  </div>;
}
