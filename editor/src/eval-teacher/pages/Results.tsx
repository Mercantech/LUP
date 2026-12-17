import { useEffect, useMemo, useState } from 'react';
import { averageTone, formatAverage, score, pctOf, summarizeScales } from '../lib/insights';
import { Link, Loading, Status, useWorkspace, useDraft } from '../workspace';
import { AiInsightResult,
  Evaluation,
  QuestionType,
  ResponseRow,
  SummaryResult,
} from '../lib/api';
import { formatScaleAnswer, labelForScaleValue } from '../lib/scale';
import { questionTypeLabel } from '../lib/questionTypes';
import { AiMarkdown } from '../components/AiMarkdown';
import { DivergingScaleChart } from '../components/DivergingScaleChart';

type View = 'insight' | 'scales' | 'quotes' | 'detail' | 'individual' | 'ai';

type ScaleRowInsight = {
  key: string;
  questionId: string;
  questionText: string;
  rowText: string;
  sectionTitle: string;
  average: number;
  answerCount: number;
  distribution: Record<string, number>;
  scaleMin: number;
  scaleMax: number;
  scaleLabels?: string[];
};

function DistributionBars({
  distribution,
  scaleMin,
  scaleLabels,
}: {
  distribution: Record<string, number>;
  scaleMin: number;
  scaleLabels?: string[];
}) {
  const total = Math.max(
    1,
    Object.values(distribution).reduce((a, b) => a + b, 0),
  );
  return (
    <div className="results-bars">
      {Object.entries(distribution).map(([value, count]) => {
        const pct = pctOf(count, total);
        const label = labelForScaleValue(Number(value), scaleMin, scaleLabels);
        return (
          <div className="results-bar" key={value}>
            <div className="results-bar-label">
              <strong>{value}</strong>
              {label ? <span className="muted">{label}</span> : null}
            </div>
            <div className="results-bar-track">
              <div className="results-bar-fill" style={{ width: `${pct}%` }} />
            </div>
            <div className="results-bar-count">
              <strong>{count}</strong>
              <span className="muted">{pct}%</span>
            </div>
          </div>
        );
      })}
    </div>
  );
}

export default function ResultsPage({ id }: { id: string }) {
  const { api } = useWorkspace();

  const [view, setView] = useDraft<View>('view/' + id, 'insight');
  const [summary, setSummary] = useState<SummaryResult | null>(null);
  const [evaluation, setEvaluation] = useState<Evaluation | null>(null);
  const [responses, setResponses] = useState<ResponseRow[]>([]);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  const [scaleSort, setScaleSort] = useDraft<'high' | 'low'>('sort/' + id, 'high');
  const [expandedRow, setExpandedRow] = useDraft<string | null>('expanded/' + id, null);
  const [aiTexts, setAiTexts] = useState<AiInsightResult | null>(null);
  const [aiReport, setAiReport] = useState<AiInsightResult | null>(null);
  const [aiLoading, setAiLoading] = useState<'texts' | 'report' | null>(null);
  const [aiError, setAiError] = useState('');

  useEffect(() => {
    Promise.all([
      api.summary(id),
      api.responses(id),
      api.getEvaluation(id),
    ])
      .then(([summaryData, responseData, evaluationData]) => {
        setSummary(summaryData);
        setResponses(responseData);
        setEvaluation(evaluationData);
      })
      .catch((err) => {
        setError(
          err instanceof Error ? err.message : 'Kunne ikke hente resultater',
        );
      })
      .finally(() => setLoading(false));
  }, [id, api]);


  const sectionByQuestion = useMemo(() => {
    const map = new Map<string, string>();
    for (const section of evaluation?.sections || []) {
      for (const q of section.questions || []) {
        map.set(q.id, section.title);
      }
    }
    return map;
  }, [evaluation]);

  const scaleRows = useMemo(() => {
    if (!summary) return [] as ScaleRowInsight[];
    const rows: ScaleRowInsight[] = [];
    for (const q of summary.questions) {
      if (q.type !== 'SCALE') continue;
      const source =
        q.rows && q.rows.length > 0
          ? q.rows
          : [
              {
                index: 0,
                text: q.text,
                answerCount: q.answerCount,
                average: q.average ?? null,
                distribution: q.distribution || {},
              },
            ];
      for (const row of source) {
        if (row.average === null || row.average === undefined) continue;
        rows.push({
          key: `${q.questionId}-${row.index}`,
          questionId: q.questionId,
          questionText: q.text,
          rowText: row.text,
          sectionTitle: sectionByQuestion.get(q.questionId) || 'Spørgsmål',
          average: row.average,
          answerCount: row.answerCount,
          distribution: row.distribution || {},
          scaleMin: q.scaleMin ?? 1,
          scaleMax: q.scaleMax ?? 4,
          scaleLabels: q.scaleLabels,
        });
      }
    }
    return rows;
  }, [summary, sectionByQuestion]);

  const insights = useMemo(() => {
    const sorted = [...scaleRows].sort((a, b) => score(b) - score(a));
    return {
      ...summarizeScales(scaleRows),
      top: sorted.slice(0, 3),
      bottom: sorted.reverse().slice(0, 3),
    };
  }, [scaleRows]);

  const sortedScaleRows = useMemo(() => {
    const list = [...scaleRows];
    list.sort((a, b) =>
      scaleSort === 'high' ? score(b) - score(a) : score(a) - score(b),
    );
    return list;
  }, [scaleRows, scaleSort]);

  const textQuestions = useMemo(
    () =>
      (summary?.questions || []).filter(
        (q) => q.type === 'TEXT' && (q.texts || []).length > 0,
      ),
    [summary],
  );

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

  if (loading) return <Loading />;
  if (!summary) return <Loading error={error || 'Resultaterne kunne ikke hentes.'} />;

  const hasData = summary.totalResponses > 0;
  const hasScales = scaleRows.length > 0;
  const activeView = !hasScales && (view === 'insight' || view === 'scales') ? 'detail' : view;
  const pulsePct = insights.position;

  return (
    <div className="results-page">
      <div className="shell results-shell">
        <div className="topbar">
          <Link href="/dashboard" className="brand">
            Evalueringer
          </Link>
          <div className="teacher-row">
            <Link href={`/evaluations/${id}`} className="btn ghost">
              Tilbage til evalueringen
            </Link>
            <Link
              href={`/evaluations/${id}/results/slideshow`}
              className="btn"
            >
              Fremlæg resultater
            </Link>
            <Link href={`/evaluations/${id}/present`} className="btn secondary">
              Vis QR-kode
            </Link>
          </div>
        </div>

        <header className="results-hero">
          <p className="status-kicker">Resultater</p>
          <div className="results-hero-top">
            <div>
              <h1 className="results-title">
                {summary?.title || 'Evaluering'}
              </h1>
              <p className="results-lead">
                {summary?.classLabel || 'Hold'} · anonyme svar fra holdet
              </p>
            </div>
            <Status status={summary.status} />
          </div>

          <div className="results-stats results-stats-4">
            <div className="results-stat">
              <span className="results-stat-value">
                {summary?.totalResponses ?? 0}
              </span>
              <span className="results-stat-label">svar</span>
            </div>
            {hasScales && <>
              <div className="results-stat">
                <span className="results-stat-value">{insights.overall}</span>
                <span className="results-stat-label">gns. ({insights.range})</span>
              </div>
              <div className="results-stat">
                <span className="results-stat-value">{insights.agreePct}%</span>
                <span className="results-stat-label">{insights.high}</span>
              </div>
              <div className="results-stat">
                <span className="results-stat-value">{insights.disagreePct}%</span>
                <span className="results-stat-label">{insights.low}</span>
              </div>
            </>}
          </div>

          {hasData && hasScales ? (
            <div className="results-pulse">
              <div className="results-pulse-labels">
                <span>Laveste værdi</span>
                <span>Højeste værdi</span>
              </div>
              <div className="results-pulse-track">
                <div
                  className="results-pulse-fill"
                  style={{ width: `${Math.max(4, Math.min(100, pulsePct))}%` }}
                />
                <span
                  className="results-pulse-marker"
                  style={{ left: `${Math.max(2, Math.min(98, pulsePct))}%` }}
                />
              </div>
            </div>
          ) : null}
        </header>

        {hasData ? (
          <div className="results-tabs results-tabs-wrap" role="tablist">
            {(
              [
                ['insight', 'Indblik'],
                ['scales', 'Rangering'],
                ['quotes', 'Citater'],
                ['ai', 'AI'],
                ['detail', 'Detaljer'],
                ['individual', 'Enkelte'],
              ] as const
            ).filter(([key]) => hasScales || (key !== 'insight' && key !== 'scales')).map(([key, label]) => (
              <button
                key={key}
                type="button"
                role="tab"
                aria-selected={activeView === key}
                className={`results-tab ${activeView === key ? 'active' : ''}`}
                onClick={() => setView(key)}
              >
                {label}
              </button>
            ))}
          </div>
        ) : null}

        {error ? <div className="error">{error}</div> : null}

        {!hasData ? (
          <div className="results-empty">
            <h2>Ingen svar endnu</h2>
            <p>
              Når eleverne har besvaret, får du indblik, rangering og citater
              her.
            </p>
            <Link href={`/evaluations/${id}/present`} className="btn">
              Åbn delingsskærm
            </Link>
          </div>
        ) : null}

        {hasData && activeView === 'insight' ? (
          <div className="results-insight-grid">
            <section className="results-card results-insight-main">
              <p className="results-q-index">Hurtigt indblik</p>
              <h2 className="results-q-title">Hvad siger tallene?</h2>
              <p className="results-lead" style={{ marginBottom: '1.25rem' }}>
                Gennemsnittet af de enkelte skalapunkter er <strong>{insights.overall}</strong> ({insights.range}).
                {insights.neutralPct > 0 && ' ' + insights.neutralPct + '% af skalasvarene ligger i midten.'}
              </p>
              <div className="results-split">
                <div className="results-split-col is-high">
                  <span className="results-split-pct">{insights.agreePct}%</span>
                  <span>{insights.high}</span>
                </div>
                <div className="results-split-col is-low">
                  <span className="results-split-pct">
                    {insights.disagreePct}%
                  </span>
                  <span>{insights.low}</span>
                </div>
              </div>
            </section>

            <section className="results-card">
              <p className="results-q-index">Stærkest</p>
              <h2 className="results-q-title">Højest bedømt</h2>
              <div className="results-rank-mini">
                {insights.top.map((row, i) => (
                  <button
                    type="button"
                    className="results-rank-mini-item"
                    key={row.key}
                    onClick={() => {
                      setView('scales');
                      setScaleSort('high');
                      setExpandedRow(row.key);
                    }}
                  >
                    <span className="results-rank-num">{i + 1}</span>
                    <span className="results-rank-text">
                      <strong>{row.rowText}</strong>
                      <span className="muted">{row.sectionTitle}</span>
                    </span>
                    <span className={`results-avg ${averageTone(row)}`}>
                      {formatAverage(row.average)}{insights.mixed && ' (' + row.scaleMin + '–' + row.scaleMax + ')'}
                    </span>
                  </button>
                ))}
              </div>
            </section>

            <section className="results-card">
              <p className="results-q-index">Fokus</p>
              <h2 className="results-q-title">Lavest bedømt</h2>
              <div className="results-rank-mini">
                {insights.bottom.map((row, i) => (
                  <button
                    type="button"
                    className="results-rank-mini-item"
                    key={row.key}
                    onClick={() => {
                      setView('scales');
                      setScaleSort('low');
                      setExpandedRow(row.key);
                    }}
                  >
                    <span className="results-rank-num">{i + 1}</span>
                    <span className="results-rank-text">
                      <strong>{row.rowText}</strong>
                      <span className="muted">{row.sectionTitle}</span>
                    </span>
                    <span className={`results-avg ${averageTone(row)}`}>
                      {formatAverage(row.average)}{insights.mixed && ' (' + row.scaleMin + '–' + row.scaleMax + ')'}
                    </span>
                  </button>
                ))}
              </div>
            </section>

            {textQuestions[0] ? (
              <section className="results-card results-insight-quote">
                <p className="results-q-index">Citater</p>
                <h2 className="results-q-title">{textQuestions[0].text}</h2>
                <div className="results-quotes">
                  {(textQuestions[0].texts || []).slice(0, 4).map((text, i) => (
                    <blockquote className="results-quote" key={i}>
                      {text}
                    </blockquote>
                  ))}
                </div>
                {(textQuestions[0].texts || []).length > 4 ? (
                  <button
                    type="button"
                    className="btn ghost"
                    onClick={() => setView('quotes')}
                  >
                    Se alle citater
                  </button>
                ) : null}
              </section>
            ) : null}
          </div>
        ) : null}

        {hasData && activeView === 'scales' ? (
          <div className="results-list">
            <div className="results-toolbar">
              <p className="muted" style={{ margin: 0 }}>
                {sortedScaleRows.length} skalapunkter sorteret efter {insights.mixed ? 'placering på skalaen' : 'gennemsnit'}
              </p>
              <div className="results-sort">
                <button
                  type="button"
                  className={`results-sort-btn ${scaleSort === 'high' ? 'active' : ''}`}
                  onClick={() => setScaleSort('high')}
                >
                  Højest først
                </button>
                <button
                  type="button"
                  className={`results-sort-btn ${scaleSort === 'low' ? 'active' : ''}`}
                  onClick={() => setScaleSort('low')}
                >
                  Lavest først
                </button>
              </div>
            </div>

            {sortedScaleRows.map((row, index) => {
              const span = Math.max(1, row.scaleMax - row.scaleMin);
              const fill = ((row.average - row.scaleMin) / span) * 100;
              const open = expandedRow === row.key;
              return (
                <article
                  className={`results-card results-rank-card ${open ? 'is-open' : ''}`}
                  key={row.key}
                >
                  <button
                    type="button"
                    className="results-rank-toggle"
                    onClick={() =>
                      setExpandedRow(open ? null : row.key)
                    }
                  >
                    <span className="results-rank-num">{index + 1}</span>
                    <span className="results-rank-body">
                      <span className="muted results-rank-section">
                        {row.sectionTitle}
                      </span>
                      <strong className="results-rank-title">
                        {row.rowText}
                      </strong>
                      {row.questionText !== row.rowText && <span className="muted">{row.questionText}</span>}
                      <div className="results-score-meter">
                        <div
                          className="results-score-fill"
                          style={{ width: `${fill}%` }}
                        />
                      </div>
                    </span>
                    <span className={`results-avg ${averageTone(row)}`}>
                      {formatAverage(row.average)}{insights.mixed && ' (' + row.scaleMin + '–' + row.scaleMax + ')'}
                    </span>
                  </button>
                  {open ? (
                    <div className="results-rank-detail">
                      <DistributionBars
                        distribution={row.distribution}
                        scaleMin={row.scaleMin}
                        scaleLabels={row.scaleLabels}
                      />
                    </div>
                  ) : null}
                </article>
              );
            })}
          </div>
        ) : null}

        {hasData && activeView === 'quotes' ? (
          <div className="results-list">
            {textQuestions.length === 0 ? (
              <div className="results-empty">
                <h2>Ingen tekstsvar</h2>
                <p>Der er endnu ingen frie tekstsvar at vise.</p>
              </div>
            ) : (
              textQuestions.map((q) => (
                <section className="results-card" key={q.questionId}>
                  <div className="results-card-head">
                    <span className="results-q-index">
                      {sectionByQuestion.get(q.questionId) || 'Tekst'}
                    </span>
                    <span className="results-type">
                      {(q.texts || []).length} citater
                    </span>
                  </div>
                  <h2 className="results-q-title">{q.text}</h2>
                  <div className="results-quote-grid">
                    {(q.texts || []).map((text, i) => (
                      <blockquote
                        className="results-quote"
                        key={`${q.questionId}-${i}`}
                      >
                        {text}
                      </blockquote>
                    ))}
                  </div>
                </section>
              ))
            )}
          </div>
        ) : null}

        {hasData && activeView === 'ai' ? (
          <div className="results-list">
            <section className="results-card results-ai-hero">
              <p className="results-q-index">OpenAI</p>
              <h2 className="results-q-title">AI-indsigt i evalueringen</h2>
              <p className="results-lead">
                Få et kort resumé af de skriftlige svar, eller en samlet
                rapport baseret på skalaer, valg og tekst.
              </p>
              <div className="results-ai-actions">
                <button
                  type="button"
                  className="btn"
                  disabled={aiLoading !== null || !textQuestions.length}
                  onClick={() => runAi('texts')}
                >
                  {aiLoading === 'texts'
                    ? 'Analyserer tekst…'
                    : 'Recap af skriftlige svar'}
                </button>
                <button
                  type="button"
                  className="btn secondary"
                  disabled={aiLoading !== null}
                  onClick={() => runAi('report')}
                >
                  {aiLoading === 'report'
                    ? 'Skriver rapport…'
                    : 'Fuld AI-rapport'}
                </button>
              </div>
              {aiError ? <div className="error">{aiError}</div> : null}
            </section>

            {aiTexts ? (
              <article className="results-card results-ai-output">
                <div className="results-card-head">
                  <span className="results-q-index">Tekstresumé</span>
                  <span className="muted">
                    {new Date(aiTexts.generatedAt).toLocaleString('da-DK')}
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
                    {new Date(aiReport.generatedAt).toLocaleString('da-DK')}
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

        {hasData && activeView === 'detail' && summary ? (
          <div className="results-list">
            {summary.questions.map((q, qIndex) => (
              <article className="results-card" key={q.questionId}>
                <div className="results-card-head">
                  <span className="results-q-index">
                    {sectionByQuestion.get(q.questionId) ||
                      `Spørgsmål ${qIndex + 1}`}
                  </span>
                  <span className="results-type">
                    {questionTypeLabel(q.type as QuestionType)}
                  </span>
                </div>
                <h2 className="results-q-title">{q.text}</h2>
                <p className="results-q-meta">
                  {q.answerCount}{' '}
                  {q.type === 'TEXT' ? 'tekstsvar' : 'besvarelser'}
                  {q.type === 'MULTI_CHOICE' && ' · Hver elev kunne vælge flere svar.'}
                </p>

                {q.type === 'SCALE' ? (
                  <DivergingScaleChart
                    scaleMin={q.scaleMin ?? 1}
                    scaleMax={q.scaleMax ?? 4}
                    scaleLabels={q.scaleLabels}
                    rows={(q.rows && q.rows.length > 0
                      ? q.rows
                      : [
                          {
                            index: 0,
                            text: q.text,
                            answerCount: q.answerCount,
                            average: q.average ?? null,
                            distribution: q.distribution || {},
                          },
                        ]
                    ).map((row) => ({
                      key: `${q.questionId}-${row.index}`,
                      text:
                        q.rows && q.rows.length > 1 ? row.text : 'Fordeling',
                      distribution: row.distribution || {},
                      average: row.average,
                      answerCount: row.answerCount,
                    }))}
                  />
                ) : null}

                {q.type === 'TEXT' ? (
                  <div className="results-quotes">
                    {(q.texts || []).map((text, i) => (
                      <blockquote
                        className="results-quote"
                        key={`${q.questionId}-${i}`}
                      >
                        {text}
                      </blockquote>
                    ))}
                  </div>
                ) : null}

                {q.type !== 'SCALE' && q.type !== 'TEXT' ? (
                  <div className="results-bars">
                    {(q.options || []).map((opt) => {
                      const pct = pctOf(opt.count, q.answerCount);
                      return (
                        <div className="results-bar" key={opt.index}>
                          <div className="results-bar-label">
                            <strong>{opt.label}</strong>
                          </div>
                          <div className="results-bar-track">
                            <div
                              className="results-bar-fill"
                              style={{ width: `${pct}%` }}
                            />
                          </div>
                          <div className="results-bar-count">
                            <strong>{opt.count}</strong>
                            <span className="muted">{pct}%</span>
                          </div>
                        </div>
                      );
                    })}
                  </div>
                ) : null}
              </article>
            ))}
          </div>
        ) : null}

        {hasData && activeView === 'individual' ? (
          <div className="results-list">
            {responses.map((response, index) => (
              <article
                className="results-card results-individual"
                key={response.id}
              >
                <div className="results-card-head">
                  <span className="results-q-index">
                    Svar #{responses.length - index}
                  </span>
                  <span className="muted">
                    {new Date(response.submittedAt).toLocaleString('da-DK')}
                  </span>
                </div>
                <div className="results-answers">
                  {response.answers
                    .slice()
                    .sort((a, b) => {
                      if (a.question.order !== b.question.order) {
                        return a.question.order - b.question.order;
                      }
                      return (
                        (a.matrixItemIndex ?? 0) - (b.matrixItemIndex ?? 0)
                      );
                    })
                    .map((answer) => {
                      const rowText =
                        answer.matrixItemIndex !== null &&
                        answer.matrixItemIndex !== undefined &&
                        answer.question.matrixItems?.[answer.matrixItemIndex]
                          ? answer.question.matrixItems[answer.matrixItemIndex]
                          : null;
                      const options =
                        answer.question.type === 'YES_NO'
                          ? ['Ja', 'Nej']
                          : answer.question.choiceOptions || [];
                      const choiceText = (answer.choiceIndexes || [])
                        .map((i) => options[i])
                        .filter(Boolean)
                        .join(', ');
                      const value =
                        answer.question.type === 'SCALE'
                          ? formatScaleAnswer(
                              answer.scaleValue,
                              answer.question.scaleMin,
                              answer.question.scaleLabels,
                            )
                          : answer.question.type === 'TEXT'
                            ? answer.textValue || '–'
                            : choiceText || '–';
                      return (
                        <div className="results-answer" key={answer.id}>
                          <div className="results-answer-q">
                            {answer.question.text}
                            {rowText ? (
                              <span className="results-answer-row">
                                {' '}
                                — {rowText}
                              </span>
                            ) : null}
                          </div>
                          <div className="results-answer-a">{value}</div>
                        </div>
                      );
                    })}
                </div>
              </article>
            ))}
          </div>
        ) : null}
      </div>
    </div>
  );
}
