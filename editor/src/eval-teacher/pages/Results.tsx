import { useEffect, useMemo, useState } from 'react';
import { agreementScale } from '../../eval/Artwork';
import { summarizeScales } from '../lib/insights';
import { Link, Status, useWorkspace, useDraft, errorText } from '../workspace';
import { EvaluationRequestError, type AiInsightResult, type Evaluation, type ResponseRow, type SummaryResult } from '../lib/api';
import { percent, scaleRows, scaleSteps, submissionsByDay, type ScaleRow } from '../lib/resultData';
import { AiMarkdown } from '../components/AiMarkdown';
import { RatingOverview } from '../components/RatingOverview';
import { ChoiceChart, Comments, Questions } from '../components/ResultDetails';
import { ResponseReader } from '../components/ResponseReader';
import { ResultIcon } from '../components/ResultIcon';

const views = [
  ['overview', 'Overblik', 'overview'],
  ['detail', 'Spørgsmål', 'list'],
  ['quotes', 'Tekstsvar', 'text'],
  ['individual', 'Besvarelser', 'responses'],
  ['ai', 'AI-indsigt', 'spark'],
] as const;
type View = typeof views[number][0];
type Results = { summary: SummaryResult; evaluation: Evaluation; responses: ResponseRow[] };

function Activity({ responses }: { responses: ResponseRow[] }) {
  const bins = useMemo(() => submissionsByDay(responses), [responses]);
  const max = Math.max(...bins.map(bin => bin.count));
  if (bins.length < 2) return null;
  return <section className="results-card r-question">
    <small>{responses.length} besvarelser</small>
    <h3>Hvornår kom svarene?</h3>
    <div className="r-histogram">
      {bins.map(({ label, count }, index) => <div key={index} tabIndex={0} aria-label={label + ' · ' + count + ' svar'}>
        <div><strong>{count}</strong><i style={{ height: 100 * count / max + '%' }} /></div>
        <span>{label}</span>
      </div>)}
    </div>
  </section>;
}

// Whole evaluation, even when the comparison panel is scoped to one section.
// Keep the mean per statement in sync with the presentation. Shares instead
// count actual ratings, so a skipped question never becomes a neutral vote.
function Metrics({ summary, rows, texts, open }: {
  summary: SummaryResult; rows: ScaleRow[]; texts: number; open: (view: View) => void;
}) {
  const stats = summarizeScales(rows);
  const agrees = rows.length > 0 && rows.every(r => agreementScale(scaleSteps(r).map(s => s.label)));
  const { above, below, total } = stats;
  return <div className="r-metrics">
    <button onClick={() => open('individual')}>
      <span>Besvarelser <ResultIcon name="next" /></span>
      <strong>{summary.totalResponses}</strong><small>anonyme</small>
    </button>
    {rows.length ? <>
      <div title={stats.mixed ? 'Gennemsnit af udsagnenes relative placering på hver skala' : 'Hvert udsagn med svar tæller lige meget'}>
        <span>Gennemsnit pr. udsagn</span>
        <strong>{stats.overall}</strong><small>{stats.mixed ? 'på tværs af skalaer' : 'skala ' + stats.range}</small>
      </div>
      <div>
        <span>{agrees ? 'Enig eller meget enig' : 'Over midten'}</span>
        <strong>{percent(above, total)}</strong><small>{above} af {total}</small>
      </div>
      <div>
        <span>{agrees ? 'Uenig eller meget uenig' : 'Under midten'}</span>
        <strong>{percent(below, total)}</strong><small>{below} af {total}</small>
      </div>
    </> : <button onClick={() => open('detail')}>
      <span>Spørgsmål <ResultIcon name="next" /></span>
      <strong>{summary.questions.length}</strong><small>i alt</small>
    </button>}
    {summary.questions.some(q => q.type === 'TEXT') && <button onClick={() => open('quotes')}>
      <span>Tekstsvar <ResultIcon name="next" /></span>
      <strong>{texts}</strong><small>i alt</small>
    </button>}
  </div>;
}

export default function ResultsPage({ id }: { id: string }) {
  const { api } = useWorkspace();
  const [view, setView] = useDraft<View>('view/' + id, 'overview');
  const [results, setResults] = useState<Results | null>(null);
  const [reload, setReload] = useState(0);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  const [aiTexts, setAiTexts] = useState<AiInsightResult | null>(null);
  const [aiReport, setAiReport] = useState<AiInsightResult | null>(null);
  const [aiLoading, setAiLoading] = useState<'texts' | 'report' | null>(null);
  const [aiError, setAiError] = useState('');

  useEffect(() => {
    let current = true;
    setLoading(true);
    setError('');
    Promise.all([api.summary(id), api.responses(id), api.getEvaluation(id)])
      .then(([summary, responses, evaluation]) => {
        if (current) setResults({ summary, responses, evaluation });
      })
      .catch(reason => {
        if (!current) return;
        // A temporary network error may keep the existing view. Loss of access may not.
        if (reason instanceof EvaluationRequestError && [401, 403, 404].includes(reason.status)) {
          setResults(null);
          setAiReport(null);
          setAiTexts(null);
        }
        setError(errorText(reason));
      })
      .finally(() => { if (current) setLoading(false); });
    return () => { current = false; };
  }, [id, api, reload]);

  const rows = useMemo(() => results ? scaleRows(results.summary.questions, results.evaluation.sections) : [], [results]);

  async function runAi(kind: 'texts' | 'report') {
    setAiLoading(kind);
    setAiError('');
    try {
      if (kind === 'texts') {
        const result = await api.aiTextsRecap(id);
        setAiTexts(result);
      } else {
        const result = await api.aiFullReport(id);
        setAiReport(result);
      }
    } catch (err) {
      setAiError(
        err instanceof Error ? err.message : 'AI-analysen fejlede',
      );
    } finally {
      setAiLoading(null);
    }
  }


  const refresh = <button type="button" className="btn ghost r-refresh" disabled={loading || !!aiLoading}
    onClick={() => setReload(value => value + 1)} aria-label="Opdatér resultater" title="Opdatér resultater">
    <ResultIcon name="refresh" /><span>{loading ? 'Henter…' : 'Opdatér'}</span>
  </button>;
  if (!results) return <div className="results-page">
    <Link href="/dashboard" className="brand">Evalueringer</Link>
    {loading ? <p role="status">Henter resultater…</p> :
      <div className="panel stack"><p role="alert" className="error">{error}</p>{refresh}</div>}
  </div>;

  const { summary, evaluation, responses } = results;
  const hasData = summary.totalResponses > 0;
  const textQuestions = summary.questions.filter(q => q.type === 'TEXT');
  const textCount = textQuestions.reduce((n, q) => n + q.answerCount, 0);
  const choices = summary.questions.filter(q => q.type !== 'SCALE' && q.type !== 'TEXT');
  const activeView = !textQuestions.length && view === 'quotes' ? 'overview' : view;
  const base = '/evaluations/' + id;

  return <div className="results-page">
    <div className="results-shell">
      <header className="r-header">
        <nav aria-label="Evaluering">
          <Link href="/dashboard" className="brand">Evalueringer</Link>
          <ResultIcon name="next" />
          <Link href={base}>Redigér evaluering</Link>
        </nav>
        <div className="r-title">
          <img width="66" height="66" src="/images/characters/lupp/reactions/thinking.webp" alt="" />
          <h1>{summary.title}</h1>
          {summary.classLabel && <span>{summary.classLabel}</span>}
          <Status status={summary.status} />
        </div>
        <div className="teacher-row">
          {refresh}
          <Link href={base + '/present'} className="btn ghost"><ResultIcon name="qr" />Vis QR-kode</Link>
          {hasData && <Link href={base + '/results/slideshow'} aria-label="Fremlæg resultater" className="btn"><ResultIcon name="present" />Fremlæg<span className="r-long">resultater</span></Link>}
        </div>
      </header>
      {error && <p role="alert" className="error">Opdateringen mislykkedes. Du ser stadig de tidligere resultater. {error}</p>}
      {loading && <span className="r-hidden" role="status">Henter nye resultater…</span>}
      {!hasData ? <div className="results-empty">
        <img src="/images/characters/lupp/reactions/listening.webp" width="116" height="116" alt="" />
        <h2>Ingen besvarelser endnu</h2>
        <p>{summary.status === 'OPEN' ? 'Del koden med holdet. Vælg Opdatér for at hente nye svar.' :
          'Åbn evalueringen for at indsamle svar fra holdet.'}</p>
        {summary.status === 'OPEN' ? <Link href={base + '/present'} className="btn">Vis QR-kode</Link> :
          <Link href={base} className="btn">Gå til evalueringen</Link>}
      </div> : <>
        <nav aria-label="Resultatvisning" className="r-views">
          {views.filter(([key]) => key !== 'quotes' || textQuestions.length).map(([key, title, icon]) =>
            <button type="button" key={key} aria-pressed={key === activeView} onClick={() => setView(key)}>
              <ResultIcon name={icon} />{title}
            </button>)}
        </nav>
        {responses.length !== summary.totalResponses && <p role="status" className="info">
          Antallet af svar har ændret sig. Vælg Opdatér for at hente de nyeste besvarelser.
        </p>}
        {activeView === 'overview' && <div className="result-overview" aria-busy={loading}>
          <Metrics summary={summary} rows={rows} texts={textCount} open={setView} />
          {rows.length > 0 && <RatingOverview id={id} rows={rows} />}
          <div className="r-other">
            {choices.map(q => <ChoiceChart key={q.questionId} q={q} />)}
            {responses.length === summary.totalResponses && <Activity responses={responses} />}
          </div>
          {textQuestions.length > 0 && <section className="results-card r-sample">
            <div className="r-tools"><h2>Tekstsvar</h2>
              <button type="button" className="r-more" onClick={() => setView('quotes')}>Se alle tekstsvar<ResultIcon name="next" /></button>
            </div>
            {!textCount && <p>Der er endnu ingen tekstsvar.</p>}
            <div className="results-quote-grid">{textQuestions.filter(q => q.texts?.length).slice(0, 3).map(q =>
              <div key={q.questionId}><h3>{q.text}</h3>
                <blockquote className="results-quote">{q.texts?.[0]}</blockquote></div>)}</div>
          </section>}
        </div>}
        {activeView === 'detail' && <Questions id={id} questions={summary.questions} />}
        {activeView === 'quotes' && <Comments id={id} questions={textQuestions} />}
        {activeView === 'individual' && <ResponseReader id={id} responses={responses} sections={evaluation.sections} />}
        {activeView === 'ai' ? (
          <div className="results-list">
            <section className="results-card results-ai-hero">
              <p className="results-q-index">OpenAI</p>
              <h2 className="results-q-title">AI-indsigt i evalueringen</h2>
              <p className="results-lead">
                Vælg et resumé af tekstsvarene eller en samlet rapport om alle svar.
              </p>
              <div className="results-ai-actions">
                <button
                  type="button"
                  className="btn"
                  disabled={aiLoading !== null || !textCount}
                  onClick={() => runAi('texts')}
                >
                  {aiLoading === 'texts'
                    ? 'Analyserer tekst…'
                    : 'Opsummér tekstsvar'}
                </button>
                <button
                  type="button"
                  className="btn secondary"
                  disabled={aiLoading !== null}
                  onClick={() => runAi('report')}
                >
                  {aiLoading === 'report'
                    ? 'Skriver rapport…'
                    : 'Lav en samlet rapport'}
                </button>
              </div>
              {aiError ? <div className="error">{aiError}</div> : null}
            </section>

            {aiTexts ? (
              <article className="results-card results-ai-output">
                <div className="results-card-head">
                  <span className="results-q-index">Tekstresumé</span>
                  <span className="muted">
                    {aiTexts.totalResponses} svar · {new Date(aiTexts.generatedAt).toLocaleString('da-DK')}
                  </span>
                </div>
                <h2 className="results-q-title">
                  Tendenser i de skriftlige svar
                </h2>
                <div className="results-ai-content">
                  <AiMarkdown content={aiTexts.content} />
                </div>
              </article>
            ) : null}

            {aiReport ? (
              <article className="results-card results-ai-output">
                <div className="results-card-head">
                  <span className="results-q-index">Fuld rapport</span>
                  <span className="muted">
                    {aiReport.totalResponses} svar · {new Date(aiReport.generatedAt).toLocaleString('da-DK')}
                  </span>
                </div>
                <h2 className="results-q-title">
                  AI-rapport for {aiReport.title}
                </h2>
                <div className="results-ai-content">
                  <AiMarkdown content={aiReport.content} />
                </div>
              </article>
            ) : null}
          </div>
        ) : null}


      </>}
    </div>
  </div>;
}
