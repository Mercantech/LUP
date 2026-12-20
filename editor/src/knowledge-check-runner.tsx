import { Fragment, useEffect, useId, useMemo, useRef, useState } from 'react';
import type { KeyboardEvent, MouseEvent, ReactNode, Ref } from 'react';
import { MissionHeader, MissionIcon, MissionScene, MissionScore } from './knowledge-check-mission';
import type { CharacterHostPresentation, Mission } from './knowledge-check-mission';
import { questionHint } from './knowledge-check-coaching';
export type { CharacterHostPresentation } from './knowledge-check-mission';

type Question = { id: string; prompt: string; kind: 'single' | 'multiple' | 'boolean' | 'short'; options: string[] };
type Answer = { questionId: string; selectedOptions: number[]; text: string | null };
type Review = {
  questionId: string;
  correct: boolean;
  correctOptions: number[];
  acceptedAnswers: string[];
  explanation?: string | null;
  learnMoreUrl?: string | null;
  optionExplanations?: string[] | null;
  learnMoreTitle?: string | null;
  learnMoreDescription?: string | null;
  comment?: string | null;
};
type Attempt = {
  id: string;
  status: 'started' | 'submitted' | 'graded';
  revision: number;
  questionIndex: number;
  questions: Question[];
  answers: Answer[];
  score: number | null;
  results: Review[] | null;
  checkedResults?: Review[] | null;
};
type Publication = {
  id: string;
  title: string;
  description: string;
  topic: string;
  estimatedMinutes: number | null;
  questionCount: number;
  holdId: string | null;
  holdName: string | null;
  maxAttempts: number | null;
  feedbackMode?: string;
  isActive: boolean;
  activeAttemptId: string | null;
  latestAttemptId: string | null;
  attemptsUsed: number;
  characterHost?: { slug: string; intro: string; difficulty: string } | null;
};
type Draft = Pick<Attempt, 'questionIndex' | 'answers'>;

export type KnowledgeCheckRunnerProps = {
  distributionId: string;
  apiBase: string;
  getToken: (rejectedAccess?: string) => Promise<string | null>;
  inline?: boolean;
  pageId?: string;
  blockId?: string;
  attemptId?: string | null;
  characterHosts?: CharacterHostPresentation[];
};

class KnowledgeCheckError extends Error {
  constructor(readonly status: number, readonly code: string) {
    super(code);
  }
}

function message(error: unknown, fallback: string) {
  if (!(error instanceof KnowledgeCheckError)) return fallback;
  if (error.status === 401) return 'Log ind igen for at fortsætte.';
  if (error.status === 403 || error.status === 404) return 'Videnstjekket er ikke tilgængeligt for dig her.';
  if (error.code === 'attempt_limit') return 'Du har brugt dine forsøg på denne udgivelse.';
  if (error.code === 'incomplete_attempt') return 'Besvar alle spørgsmål, før du afleverer.';
  if (error.code === 'invalid_answer') return 'Et af svarene kunne ikke gemmes. Gennemgå dine svar og prøv igen.';
  if (error.code === 'publication_closed') return 'Denne udgivelse er lukket for nye besvarelser.';
  return fallback;
}

function makeApi(props: KnowledgeCheckRunnerProps) {
  const base = props.apiBase.replace(/\/+$/, '');
  const root = `${base}/knowledge-checks/publications/${encodeURIComponent(props.distributionId)}`;
  async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
    const url = new URL(root + path, window.location.origin);
    if (props.pageId && props.blockId) {
      url.searchParams.set('pageId', props.pageId);
      url.searchParams.set('blockId', props.blockId);
    }
    const send = (token: string) => fetch(url, {
      ...init,
      cache: 'no-store',
      headers: {
        Accept: 'application/json',
        Authorization: `Bearer ${token}`,
        ...(init.body ? { 'Content-Type': 'application/json' } : {}),
      },
    });
    const token = await props.getToken();
    if (!token) throw new KnowledgeCheckError(401, 'unauthorized');
    let response = await send(token);
    if (response.status === 401) {
      const refreshed = await props.getToken(token);
      if (refreshed && refreshed !== token) response = await send(refreshed);
    }
    if (!response.ok) {
      const failure = await response.json().catch(() => null);
      throw new KnowledgeCheckError(response.status, typeof failure?.error === 'string' ? failure.error : '');
    }
    return response.json() as Promise<T>;
  }
  const attemptPath = (id: string) => `/attempts/${encodeURIComponent(id)}`;
  return {
    publication: (signal?: AbortSignal) => request<Publication>('', { signal }),
    attempt: (id: string, signal?: AbortSignal) => request<Attempt>(attemptPath(id), { signal }),
    start: (requestId: string) => request<Attempt>('/attempts', {
      method: 'POST', body: JSON.stringify({ requestId }),
    }),
    save: (attempt: Attempt, draft: Draft) => request<Attempt>(attemptPath(attempt.id), {
      method: 'PUT', body: JSON.stringify({ ...draft, revision: attempt.revision }),
    }),
    check: (attempt: Attempt, answer: Answer) => request<Attempt>(attemptPath(attempt.id) + '/check', {
      method: 'POST', body: JSON.stringify({ revision: attempt.revision, answer }),
    }),
    submit: (attempt: Attempt) => request<Attempt>(attemptPath(attempt.id) + '/submit', {
      method: 'POST', body: JSON.stringify({ revision: attempt.revision }),
    }),
  };
}

type CheckApi = ReturnType<typeof makeApi>;

function endpoint(distributionId: string) {
  return '/videnstjek/' + encodeURIComponent(distributionId);
}

export function KnowledgeCheckRunner(props: KnowledgeCheckRunnerProps) {
  const { distributionId, apiBase, pageId, blockId, attemptId, inline = false } = props;
  const tokenGetter = useRef(props.getToken);
  tokenGetter.current = props.getToken;
  const api = useMemo(() => makeApi({
    distributionId, apiBase, pageId, blockId, getToken: rejected => tokenGetter.current(rejected),
  }), [distributionId, apiBase, pageId, blockId]);
  const [publication, setPublication] = useState<Publication | null>(null);
  const [attempt, setAttempt] = useState<Attempt | null>(null);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  const [starting, setStarting] = useState(false);
  const [reload, setReload] = useState(0);
  const requestId = useRef<string | null>(null);
  const headingId = useId();
  const openUrl = endpoint(distributionId);

  useEffect(() => {
    const abort = new AbortController();
    setLoading(true);
    setError('');
    setPublication(null);
    setAttempt(null);
    requestId.current = null;

    async function load() {
      try {
        const item = await api.publication(abort.signal);
        const recent = item.isActive || item.activeAttemptId !== item.latestAttemptId ? item.latestAttemptId : null;
        const resume = attemptId || (item.isActive ? item.activeAttemptId : null) || recent;
        const saved = resume ? await api.attempt(resume, abort.signal) : null;
        if (!abort.signal.aborted) {
          setPublication(item);
          setAttempt(saved);
        }
      } catch (failure) {
        if (!abort.signal.aborted) setError(message(failure, 'Videnstjekket kunne ikke hentes. Prøv igen.'));
      } finally {
        if (!abort.signal.aborted) setLoading(false);
      }
    }
    void load();
    return () => abort.abort();
  }, [api, attemptId, reload]);

  async function start() {
    if (starting || !publication) return;
    setStarting(true);
    setError('');
    requestId.current ??= crypto.randomUUID();
    try {
      const next = await api.start(requestId.current);
      requestId.current = null;
      if (practice && attemptId) {
        const target = new URL(window.location.href);
        target.searchParams.set('forsog', next.id);
        window.location.assign(target.href);
        return;
      }
      setAttempt(next);
      setPublication(current => current && next.status === 'started' && current.activeAttemptId !== next.id
        ? { ...current, activeAttemptId: next.id, latestAttemptId: next.id, attemptsUsed: current.attemptsUsed + 1 }
        : current);
    } catch (failure) {
      setError(message(failure, 'Forsøget kunne ikke startes. Prøv igen.'));
    } finally {
      setStarting(false);
    }
  }

  const onAttemptChanged = (next: Attempt) => {
    setAttempt(next);
    if (next.status !== 'started') {
      void api.publication().then(setPublication).catch(() => null);
    }
  };
  const mayStart = publication?.isActive
    && (publication.maxAttempts == null || publication.attemptsUsed < publication.maxAttempts);
  const practice = !inline && publication?.holdId === null && publication.feedbackMode !== 'manual';
  const characterHost = practice ? publication?.characterHost : null;
  const mission: Mission | undefined = practice && publication ? {
    id: headingId, title: publication.title, meta: <PublicationMeta publication={publication} />,
    host: props.characterHosts?.find(host => host.slug === characterHost?.slug), intro: characterHost?.intro,
  } : undefined;
  const practiceStage = !attempt ? 'is-intro' : attempt.status === 'started' ? 'is-answering' : 'is-reviewing';
  const anotherAttemptIsActive = practice && publication?.activeAttemptId && publication.activeAttemptId !== attempt?.id;
  const retryLabel = anotherAttemptIsActive ? 'Fortsæt igangværende forsøg' : 'Nyt forsøg';

  return <section className={`lup-knowledge-player${inline ? ' is-inline' : ' is-standalone'}${practice ? ' is-practice ' + practiceStage : ''}`}
    aria-labelledby={headingId}>
    {mission ? attempt?.status !== 'started' &&
      <MissionHeader mission={mission} mood={attempt?.status === 'graded' ? 'complete' : 'thinking'} />
    : <header className="lup-knowledge-header">
      <div>
        <h2 id={headingId}>{publication?.title ?? 'Videnstjek'}</h2>
        {publication && <PublicationMeta publication={publication} />}
      </div>
      {inline && publication && attempt?.status !== 'started' &&
        <a className="secondary" href={openUrl}>Åbn på egen side</a>}
    </header>}
    {loading && <p role="status">Henter videnstjek…</p>}
    {error && <div className="lup-knowledge-error" role="alert">
      <p>{error}</p>
      {!publication && <button type="button" className="secondary" onClick={() => setReload(current => current + 1)}>Prøv igen</button>}
    </div>}
    {publication && !attempt && <div className="lup-knowledge-intro">
      {mission?.host && <MissionScene host={mission.host} complete={false} />}
      {publication.description && <p className="lup-knowledge-description">{publication.description}</p>}
      {practice && <p className="lup-knowledge-intro-note">Når du tjekker et svar, bliver det låst, og du får facit med det samme.</p>}
      {mission && <div className="kc-brief">
        <p><MissionIcon name="hint" /> Få et hint, hvis du går i stå.</p>
        <p><MissionIcon name="remove" /> Streg svar ud, og hent dem tilbage igen.</p>
        <p><MissionIcon name="star" /> Du får en stjerne for hvert rigtigt svar.</p>
      </div>}
      {!practice && !inline && <p className="lup-knowledge-intro-note">
        Du kan ændre dine svar indtil aflevering. {publication.feedbackMode === 'manual'
          ? 'Underviseren frigiver facit senere.' : 'Du får facit, når dine svar er bedømt.'}
      </p>}
      {publication.maxAttempts != null && <p className="lup-knowledge-meta">
        {publication.maxAttempts === 1 ? 'Ét forsøg' : `Op til ${publication.maxAttempts} forsøg`}
      </p>}
      {mayStart
        ? <button type="button" className="action" onClick={start} disabled={starting}>{starting ? 'Starter…' : 'Start videnstjek'}</button>
        : <p>Der kan ikke startes et forsøg på denne udgivelse.</p>}
    </div>}
    {attempt?.status === 'started' &&
      <AttemptForm key={attempt.id} initialAttempt={attempt} api={api} onAttempt={onAttemptChanged}
        openUrl={inline ? openUrl : undefined} mission={mission} />}
    {attempt && attempt.status !== 'started' &&
      <AttemptReview key={attempt.id} attempt={attempt} inline={inline} actions={
        <>
          {attemptId && !practice ? <a className="secondary" href={openUrl}>Tilbage til videnstjekket</a>
            : mayStart && <button type="button" className={attempt.results?.some(item => !item.correct) && !inline ? 'secondary' : 'action'} onClick={start} disabled={starting}>
              {starting ? 'Starter…' : retryLabel}
            </button>}
          {!attempt.results && <button type="button" className="secondary"
            onClick={() => setReload(current => current + 1)}>Opdatér resultat</button>}
        </>
      } />}
  </section>;
}

function PublicationMeta({ publication }: { publication: Publication }) {
  const facts = [publication.holdName || publication.topic, `${publication.questionCount} spørgsmål`,
    publication.estimatedMinutes ? `Ca. ${publication.estimatedMinutes} min.` : ''].filter(Boolean);
  return <p className="lup-knowledge-meta">
    {facts.map((fact, index) => <span key={index}>{fact}</span>)}
  </p>;
}

function questionOf(attempt: Attempt, index: number) {
  return attempt.questions[Math.max(0, Math.min(index, attempt.questions.length - 1))];
}

function draftOf(attempt: Attempt): Draft {
  return { questionIndex: Math.max(0, Math.min(attempt.questionIndex, attempt.questions.length - 1)), answers: attempt.answers };
}

function answered(answer: Answer) {
  return answer.selectedOptions.length > 0 || Boolean(answer.text?.trim());
}

function optionsOf(question: Question) {
  return question.kind === 'boolean' && question.options.length === 0 ? ['Sandt', 'Falsk'] : question.options;
}

function DraftStatus({ busy, error, dirty, retry }: { busy: boolean; error: string; dirty: boolean; retry: () => void }) {
  if (error) return <div className="lup-knowledge-error" role="alert">
    <p>{error}</p>
    <button type="button" className="secondary" onClick={retry} disabled={busy}>Prøv igen</button>
  </div>;
  return <p className="lup-knowledge-meta" role="status">{busy || dirty ? 'Gemmer…' : 'Gemt'}</p>;
}

// Markers belong to this attempt in this tab. Never put answers or corrections in web storage.
function readMarks(attempt: Attempt) {
  try {
    const ids = JSON.parse(sessionStorage.getItem('lup-knowledge-marks:' + attempt.id) ?? '[]');
    if (Array.isArray(ids)) return new Set(attempt.questions.map(q => q.id).filter(id => ids.includes(id)));
  } catch { /* Storage is optional. */ }
  return new Set<string>();
}

function useMarks(attempt: Attempt) {
  const [marked, setMarked] = useState(() => readMarks(attempt));
  function toggleMark(id: string) {
    const next = new Set(marked);
    if (!next.delete(id)) next.add(id);
    setMarked(next);
    const key = 'lup-knowledge-marks:' + attempt.id;
    try {
      if (next.size) sessionStorage.setItem(key, JSON.stringify([...next]));
      else sessionStorage.removeItem(key);
    } catch { /* Keep the marks in memory even in private browsers. */ }
  }
  return { marked, toggleMark };
}

function MarkButton({ active, onClick, disabled }: { active: boolean; onClick: () => void; disabled?: boolean }) {
  return <button type="button" className="lup-knowledge-flag" aria-pressed={active} onClick={onClick} disabled={disabled}
    title={active ? 'Fjern markering' : 'Markér til senere'}>
    <Bookmark /><span>{active ? 'Markeret' : 'Markér til senere'}</span>
  </button>;
}

// Keep the current number visible in a long, independently scrolling desktop overview.
function useOverview(index: number) {
  const ref = useRef<HTMLElement>(null);
  useEffect(() => {
    const nav = ref.current;
    if (!nav || nav.scrollHeight <= nav.clientHeight) return;
    const current = nav.querySelector('[aria-current="step"]')?.getBoundingClientRect();
    if (!current) return;
    const bounds = nav.getBoundingClientRect();
    if (current.top < bounds.top || current.bottom > bounds.bottom) {
      nav.scrollTop += current.top - bounds.top - (nav.clientHeight - current.height) / 2;
    }
  }, [index]);
  return ref;
}

function AnswerSummary({ question, answer }: { question: Question; answer?: Answer }) {
  if (!answer || !answered(answer)) return <span className="lup-knowledge-empty">Ikke besvaret</span>;
  if (question.kind === 'short') return <QuestionText text={answer.text ?? ''} />;
  const options = optionsOf(question);
  return <>{answer.selectedOptions.map(index => <span className="lup-knowledge-choice" key={index}>
    <span>{String.fromCharCode(65 + index)}</span><QuestionText text={options[index] ?? ''} />
  </span>)}</>;
}

function AttemptForm({ initialAttempt, api, onAttempt, openUrl, mission }: {
  initialAttempt: Attempt; api: CheckApi; onAttempt: (attempt: Attempt) => void; openUrl?: string; mission?: Mission;
}) {
  const practice = Boolean(mission);
  const [hintFor, setHintFor] = useState('');
  const hintId = useId();
  const [excluded, setExcluded] = useState<Record<string, number[]>>({});
  const [draft, setDraft] = useState(() => draftOf(initialAttempt));
  const [checkedResults, setCheckedResults] = useState<Review[]>(() => initialAttempt.checkedResults ?? []);
  const [saving, setSaving] = useState(false);
  const [checking, setChecking] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [confirming, setConfirming] = useState(false);
  const [saveError, setSaveError] = useState('');
  const [checkError, setCheckError] = useState('');
  const [submitError, setSubmitError] = useState('');
  const latest = useRef(initialAttempt);
  const savedDraft = useRef(draft);
  const currentDraft = useRef(draft);
  const timer = useRef<number | null>(null);
  const writer = useRef<Promise<Attempt | null> | null>(null);
  const checkPending = useRef(false);
  const live = useRef(true);
  const standalone = !openUrl;
  const { marked, toggleMark } = useMarks(initialAttempt);
  const overview = useOverview(draft.questionIndex);
  const focusNext = useRef(standalone);
  const focusFeedback = useRef(false);
  const prompt = useRef<HTMLDivElement>(null);
  const feedback = useRef<HTMLHeadingElement>(null);
  const progressId = useId();
  const question = questionOf(initialAttempt, draft.questionIndex);
  const questionResult = checkedResults.find(item => item.questionId === question?.id);

  useEffect(() => {
    live.current = true;
    return () => {
      live.current = false;
      if (timer.current !== null) clearTimeout(timer.current);
    };
  }, []);

  useEffect(() => {
    if (!focusNext.current) return;
    focusNext.current = false;
    const node = prompt.current;
    node?.focus({ preventScroll: practice });
    if (practice && node) {
      const bounds = node.getBoundingClientRect();
      if (bounds.top < 105 || bounds.top > window.innerHeight * .65)
        node.closest('.lup-knowledge-player')?.scrollIntoView({ block: 'start' });
    }
  }, [draft.questionIndex, confirming, practice]);

  useEffect(() => {
    if (!questionResult || !focusFeedback.current) return;
    focusFeedback.current = false;
    const heading = feedback.current;
    heading?.focus({ preventScroll: true });
    const panel = heading?.closest('.lup-knowledge-answer-feedback');
    if (panel && panel.getBoundingClientRect().bottom + 82 > window.innerHeight)
      panel.scrollIntoView({ block: 'center' });
  }, [questionResult]);

  function receiveAttempt(next: Attempt) {
    if (next.status !== 'started') {
      onAttempt(next);
      return;
    }
    latest.current = next;
    setCheckedResults(next.checkedResults ?? []);
    const serverDraft = draftOf(next);
    currentDraft.current = savedDraft.current = serverDraft;
    setDraft(serverDraft);
    setConfirming(false);
  }

  async function adoptServerAttempt() {
    const next = await api.attempt(latest.current.id);
    if (live.current) receiveAttempt(next);
  }

  async function flush(): Promise<Attempt | null> {
    if (timer.current !== null) {
      clearTimeout(timer.current);
      timer.current = null;
    }
    if (writer.current) return writer.current;
    if (currentDraft.current === savedDraft.current) {
      setSaveError('');
      return latest.current;
    }

    setSaving(true);
    setSaveError('');
    const work = (async () => {
      try {
        while (currentDraft.current !== savedDraft.current) {
          const sent = currentDraft.current;
          const next = await api.save(latest.current, sent);
          latest.current = next;
          savedDraft.current = sent;
          if (live.current) setCheckedResults(next.checkedResults ?? []);
          if (next.status !== 'started') {
            if (live.current) onAttempt(next);
            return null;
          }
        }
        return latest.current;
      } catch (failure) {
        if (!live.current) return null;
        if (failure instanceof KnowledgeCheckError && failure.code === 'attempt_changed') {
          try {
            await adoptServerAttempt();
            setSaveError('Forsøget er blevet opdateret. De senest gemte svar er hentet.');
            return null;
          } catch (refreshError) {
            setSaveError(message(refreshError, 'De senest gemte svar kunne ikke hentes. Prøv igen.'));
            return null;
          }
        }
        setSaveError(message(failure, 'Svaret eller fremdriften kunne ikke gemmes. Prøv igen.'));
        return null;
      }
    })();
    writer.current = work;
    try { return await work; }
    finally {
      writer.current = null;
      if (live.current) setSaving(false);
    }
  }

  function update(next: Draft, wait = 0) {
    currentDraft.current = next;
    setDraft(next);
    setCheckError('');
    setSubmitError('');
    if (timer.current !== null) clearTimeout(timer.current);
    timer.current = window.setTimeout(() => { void flush(); }, wait);
  }

  function choose(answer: Answer, wait = 0) {
    if (checkPending.current || latest.current.checkedResults?.some(item => item.questionId === answer.questionId)) return;
    const previous = currentDraft.current;
    const answers = previous.answers.filter(current => current.questionId !== answer.questionId);
    if (answered(answer)) answers.push(answer);
    update({ ...previous, answers }, wait);
  }

  function move(index: number) {
    if (checkPending.current) return;
    if (index === currentDraft.current.questionIndex && !confirming) {
      prompt.current?.focus();
      return;
    }
    focusNext.current = true;
    setHintFor('');
    setConfirming(false);
    update({ ...currentDraft.current, questionIndex: index });
  }

  async function checkAnswer() {
    if (!practice || !question || checkPending.current || submitting || confirming || questionResult) return;
    const selected = currentDraft.current.answers.find(answer => answer.questionId === question.id);
    if (!selected || !answered(selected)) return;

    checkPending.current = true;
    setChecking(true);
    setCheckError('');
    try {
      const saved = await flush();
      if (!saved || !live.current) return;
      const next = await api.check(saved, selected);
      if (!live.current) return;
      focusFeedback.current = next.checkedResults?.some(item => item.questionId === question.id) ?? false;
      receiveAttempt(next);
    } catch (failure) {
      if (!live.current) return;
      if (failure instanceof KnowledgeCheckError && failure.code === 'attempt_changed') {
        try {
          await adoptServerAttempt();
          if (live.current) setCheckError('Forsøget er opdateret fra en anden fane. Gennemgå dit svar.');
        } catch (refreshError) {
          if (live.current) setCheckError(message(refreshError, 'De senest gemte svar kunne ikke hentes. Prøv igen.'));
        }
      } else {
        setCheckError(message(failure, 'Svaret kunne ikke tjekkes. Prøv igen.'));
      }
    } finally {
      checkPending.current = false;
      if (live.current) setChecking(false);
    }
  }

  async function submit() {
    if (submitting || checkPending.current) return;
    setSubmitting(true);
    setSubmitError('');
    try {
      const saved = await flush();
      if (!saved) return;
      const result = await api.submit(saved);
      if (live.current) onAttempt(result);
    } catch (failure) {
      if (!live.current) return;
      if (failure instanceof KnowledgeCheckError && failure.code === 'attempt_changed') {
        try {
          await adoptServerAttempt();
          setSubmitError('Forsøget er blevet opdateret. Gennemgå svarene inden aflevering.');
        } catch (refreshError) {
          setSubmitError(message(refreshError, 'De senest gemte svar kunne ikke hentes. Prøv igen.'));
        }
      } else {
        setSubmitError(message(failure, 'Forsøget kunne ikke afleveres. Prøv igen.'));
      }
    } finally {
      if (live.current) setSubmitting(false);
    }
  }

  async function open(event: MouseEvent<HTMLAnchorElement>) {
    if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    const href = event.currentTarget.href;
    if (await flush()) window.location.assign(href);
  }

  if (!question) return <p>Der er ingen spørgsmål i dette videnstjek.</p>;
  const count = initialAttempt.questions.length;
  const resultsById = new Map(checkedResults.map(item => [item.questionId, item]));
  const answeredIds = new Set([...draft.answers.filter(answered).map(answer => answer.questionId), ...resultsById.keys()]);
  const finishedIds = practice ? resultsById : answeredIds;
  const missing = initialAttempt.questions.findIndex(item => !finishedIds.has(item.id));
  const finishedCount = finishedIds.size;
  const selected = (questionResult ? latest.current.answers : draft.answers).find(answer => answer.questionId === question.id);
  const options = optionsOf(question);
  const disabled = checking || submitting;
  const locked = Boolean(questionResult);
  const canCheck = Boolean(selected && answered(selected));
  const showHint = practice && !locked && hintFor === question.id;
  const excludedOptions = (excluded[question.id] ?? []).filter(i => !selected?.selectedOptions.includes(i));
  const correctCount = checkedResults.filter(item => item.correct).length;
  const mood = confirming && missing === -1 ? 'complete'
    : questionResult ? questionResult.correct ? 'correct' : 'retry'
    : showHint ? 'hint' : canCheck ? 'ready' : 'thinking';
  const hasNext = draft.questionIndex + 1 < count;
  const QuestionSection = standalone ? 'section' : 'div';
  const markedIndex = initialAttempt.questions.findIndex((q, index) => index > draft.questionIndex && marked.has(q.id));
  const nextMarked = markedIndex >= 0 ? markedIndex : initialAttempt.questions.findIndex(q => marked.has(q.id));

  function confirmSubmission() {
    focusNext.current = true;
    setHintFor('');
    setConfirming(true);
    void flush();
  }

  function next() {
    if (hasNext) move(draft.questionIndex + 1);
    else confirmSubmission();
  }

  function primaryAction() {
    if (practice && !questionResult) {
      void checkAnswer();
    } else {
      next();
    }
  }

  const position = confirming ? 'Aflevering' : `Spørgsmål ${draft.questionIndex + 1} af ${count}`;
  const progress = <div className="lup-knowledge-attempt-progress">
      <div className="lup-knowledge-topline">
        <span>{position}</span>
        <label className="lup-knowledge-progress-count" htmlFor={progressId}>
          {finishedCount} af {count} {practice ? 'tjekket' : 'besvaret'}
        </label>
        {openUrl && <a className="secondary" href={openUrl} onClick={open}>Åbn på egen side</a>}
      </div>
      <progress className="lup-knowledge-progress" id={progressId} max={count} value={finishedCount} />
    </div>;
  return <>
    {mission ? <MissionHeader mission={mission} mood={mood} index={draft.questionIndex}
      count={count} done={finishedCount}>{progress}</MissionHeader> : progress}
    <div className={standalone ? 'lup-knowledge-workspace' : undefined}>
      <QuestionSection className={standalone ? 'lup-knowledge-question' : undefined} aria-label={standalone ? 'Aktuelt spørgsmål' : undefined}
        aria-busy={checking || undefined} onKeyDown={standalone && !disabled && !confirming
          ? event => answerShortcut(event, question, selected, locked, choose, primaryAction, excludedOptions) : undefined}>
        {standalone && !confirming && <div className="lup-knowledge-tools">
          {mission && !locked && <button className="kc-hint-button" type="button" aria-expanded={showHint}
            aria-controls={hintId} disabled={disabled} onClick={() => setHintFor(showHint ? '' : question.id)}>
            <MissionIcon name="hint" />{showHint ? 'Skjul hint' : 'Få et hint'}
          </button>}
          <MarkButton active={marked.has(question.id)} onClick={() => toggleMark(question.id)} disabled={disabled} />
          <button type="button" className="lup-knowledge-show-nav" onClick={() => {
            const current = overview.current?.querySelector<HTMLButtonElement>('[aria-current="step"]');
            current?.focus();
          }} disabled={disabled}>Oversigt</button>
        </div>}
        <div className="lup-knowledge-prompt" tabIndex={-1} ref={prompt}>
          {confirming ? <h3>Aflever videnstjek</h3> : <QuestionText key={question.id} text={question.prompt} copyCode={standalone} />}
        </div>
        {showHint && !confirming && <div id={hintId} className="kc-hint" role="status">
          <MissionIcon name="hint" />
          <div><strong>{mission?.host ? 'Hint fra ' + mission.host.name : 'Et lille hint'}</strong>
            <p>{questionHint(mission?.host?.slug, question)}</p>
          </div>
        </div>}
        {confirming ? <>
          {missing === -1 && <p>Du har {practice ? 'tjekket' : 'besvaret'} alle spørgsmål. Du kan ikke ændre svarene efter aflevering.</p>}
          {standalone && marked.size > 0 && <p>
            Du har markeret {marked.size} spørgsmål. <button type="button" className="lup-knowledge-jump"
              disabled={disabled} onClick={() => move(nextMarked)}>Se markerede</button>
          </p>}
          {missing !== -1 && <p>{practice ? 'Tjek alle svar, før du afleverer.' : 'Besvar alle spørgsmål, før du afleverer.'}</p>}
          <div className="lup-knowledge-actions">
            <button type="button" className="secondary" onClick={() => move(missing === -1 ? draft.questionIndex : missing)} disabled={disabled}>
              {missing === -1 ? 'Gennemgå svar' : practice ? 'Gå til første utjekkede svar' : 'Gå til første ubesvarede'}
            </button>
            <button type="button" className="action" onClick={submit} disabled={disabled || missing !== -1}>
              {submitting ? 'Afleverer…' : 'Aflever'}
            </button>
          </div>
          {standalone && <ol className="lup-knowledge-before-submit" aria-label="Dine svar før aflevering">
            {initialAttempt.questions.map((item, index) => {
              const answer = draft.answers.find(value => value.questionId === item.id);
              return <li key={item.id}>
                <div>
                  <button type="button" className="lup-knowledge-jump" disabled={disabled} onClick={() => move(index)}>
                    Spørgsmål {index + 1}{marked.has(item.id) && <span className="lup-knowledge-marked"><Bookmark />Markeret</span>}
                  </button>
                  {practice && answer && !resultsById.has(item.id) && <span className="lup-knowledge-empty">Mangler tjek</span>}
                </div>
                <div className="lup-knowledge-preview"><QuestionText text={item.prompt} /></div>
                <AnswerSummary question={item} answer={answer} />
              </li>;
            })}
          </ol>}
        </> : <>
          <AnswerFields question={question} selected={selected} disabled={disabled} locked={locked} shortcuts={standalone}
            result={practice ? questionResult : undefined} choose={choose}
            exclude={mission ? {
              options: excludedOptions,
              toggle: index => setExcluded({ ...excluded, [question.id]: excludedOptions.includes(index)
                ? excludedOptions.filter(i => i !== index) : [...excludedOptions, index] }),
            } : undefined}
            onBlur={() => { if (currentDraft.current !== savedDraft.current && !saveError) void flush(); }} />
          {practice && questionResult && <AnswerFeedback question={question} review={questionResult} answer={selected}
            mission={mission} heading={feedback} />}
          {!practice && locked && <p className="lup-knowledge-meta">Svaret er tjekket og låst.</p>}
          <div className="lup-knowledge-actions">
            <button type="button" className="secondary" disabled={disabled || draft.questionIndex === 0}
              onClick={() => move(draft.questionIndex - 1)}>Forrige</button>
            {practice && !locked && count > 1 && <button type="button" className="lup-knowledge-jump" disabled={disabled}
              onClick={next}>Spring over</button>}
            <button type="button" className="action" disabled={disabled || (practice && !locked && !canCheck)} onClick={primaryAction}
              aria-keyshortcuts={standalone ? 'Enter' : undefined}>
              {checking ? 'Tjekker…' : practice && !locked ? 'Tjek svar' : hasNext ? 'Næste' : 'Gå til aflevering'}
              {mission && <MissionIcon name={!locked ? 'check' : 'arrow'} />}
            </button>
          </div>
        </>}
        {checkError && <p className="lup-knowledge-error" role="alert">{checkError}</p>}
        {submitError && <p className="lup-knowledge-error" role="alert">{submitError}</p>}
        <div className="lup-knowledge-save-row">
          {standalone && !confirming && !locked && options.length > 1 && question.kind !== 'short' && <p className="lup-knowledge-key-hint">
            <kbd>A</kbd>–<kbd>{String.fromCharCode(64 + options.length)}</kbd> vælger svar. <kbd>Enter</kbd> {practice ? 'tjekker svaret.' : 'går videre.'}
          </p>}
          <DraftStatus busy={saving || submitting} error={saveError} dirty={draft !== savedDraft.current} retry={() => { void flush(); }} />
        </div>
      </QuestionSection>
      {standalone && <nav ref={overview} className="lup-knowledge-question-nav" aria-label="Spørgsmålsoversigt">
        {mission ? <div className="kc-map-title">
          <h3><MissionIcon name="map" /> Din rute</h3>
          <MissionScore correct={correctCount} />
        </div> : <h3>Spørgsmålsoversigt</h3>}
        <ol className={mission && count === 6 ? 'kc-trail' : undefined}>
          {initialAttempt.questions.map((item, index) => {
            const result = resultsById.get(item.id);
            const picked = answeredIds.has(item.id);
            const status = result ? result.correct ? 'korrekt' : 'forkert' : picked ? practice ? 'svar valgt' : 'besvaret' : 'ubesvaret';
            const css = result ? `is-answered ${result.correct ? 'is-correct' : 'is-incorrect'}` : picked ? practice ? 'is-in-progress' : 'is-answered' : undefined;
            const here = !confirming && index === draft.questionIndex;
            return <li key={item.id}>
              <button type="button" aria-current={here ? 'step' : undefined}
                aria-label={`Spørgsmål ${index + 1}, ${status}${marked.has(item.id) ? ', markeret' : ''}`}
                className={css} disabled={disabled} onClick={() => move(index)}>
                {index + 1}{(result || (!practice && picked)) && <span aria-hidden="true">{result?.correct === false ? '×' : '✓'}</span>}
                {marked.has(item.id) && <Bookmark />}
              </button>
            </li>;
          })}
        </ol>
        <p className="lup-knowledge-remaining">{missing === -1
          ? practice ? 'Alle svar er tjekket' : 'Alle spørgsmål er besvaret'
          : practice ? `${count - finishedCount} svar tilbage` : `Du mangler at besvare ${count - finishedCount} spørgsmål`}</p>
        {nextMarked !== -1 && (nextMarked !== draft.questionIndex || confirming) && <button type="button" className="lup-knowledge-jump" disabled={disabled}
          onClick={() => move(nextMarked)}>Næste markerede ({marked.size})</button>}
        {!confirming && missing !== -1 && missing !== draft.questionIndex && <button type="button" className="lup-knowledge-jump"
          disabled={disabled} onClick={() => move(missing)}>{practice ? 'Første utjekkede' : 'Første ubesvarede'}</button>}
        {!confirming && missing === -1 && hasNext && <button type="button" className="lup-knowledge-jump"
          disabled={disabled} onClick={confirmSubmission}>Se aflevering</button>}
        {mission?.host && <MissionScene host={mission.host} complete={missing === -1} />}
      </nav>}
    </div>
  </>;
}

function Bookmark() {
  return <svg className="lup-knowledge-bookmark" viewBox="0 0 16 20" fill="none" stroke="currentColor"
    strokeWidth="1.8" strokeLinejoin="round" aria-hidden="true">
    <path d="M2 2h12v16l-6-4-6 4z" />
  </svg>;
}

function optionAnswer(question: Question, selected: Answer | undefined, index: number, checked: boolean): Answer {
  const previous = selected?.selectedOptions ?? [];
  const selectedOptions = question.kind !== 'multiple' ? [index]
    : checked ? [...previous, index].sort((a, b) => a - b) : previous.filter(value => value !== index);
  return { questionId: question.id, selectedOptions, text: null };
}

function answerShortcut(event: KeyboardEvent<HTMLElement>, question: Question, selected: Answer | undefined,
  locked: boolean, choose: (answer: Answer) => void, primaryAction: () => void, excluded: number[] = []) {
  if (event.defaultPrevented || event.repeat || event.nativeEvent.isComposing
      || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
  if (!(event.target instanceof HTMLElement) || event.target.closest(
    'button, a, textarea, select, summary, [contenteditable], input:not([type=radio]):not([type=checkbox])',
  )) return;
  if (event.key === 'Enter') {
    event.preventDefault();
    primaryAction();
    return;
  }
  const letter = event.key.toLowerCase();
  if (locked || question.kind === 'short' || !/^[a-z]$/.test(letter)) return;
  const index = letter.charCodeAt(0) - 97;
  if (index >= optionsOf(question).length || excluded.includes(index)) return;
  event.preventDefault();
  choose(optionAnswer(question, selected, index, !selected?.selectedOptions.includes(index)));
}

function AnswerFields({ question, selected, result, choose, locked, disabled = false, shortcuts, onBlur, exclude }: {
  question: Question; selected?: Answer; result?: Review; choose: (answer: Answer, wait?: number) => void;
  locked: boolean; disabled?: boolean; shortcuts: boolean; onBlur?: () => void;
  exclude?: { options: number[]; toggle: (index: number) => void };
}) {
  const fieldId = useId();
  if (question.kind === 'short') return <label className="lup-knowledge-short">
    <span>Dit svar{shortcuts && !locked && <span aria-hidden="true">{selected?.text?.length ?? 0} / 1000</span>}</span>
    <textarea rows={3} maxLength={1000} value={selected?.text ?? ''} disabled={disabled || locked}
      onChange={event => choose({ questionId: question.id, selectedOptions: [], text: event.target.value }, 350)}
      onBlur={onBlur} />
  </label>;

  const options = optionsOf(question);
  const tiles = options.length <= 4 && options.every(text => text.length <= 86 && !text.includes('\n'));
  return <fieldset className={'lup-knowledge-options' + (tiles ? ' kc-tiles' : '')} disabled={disabled || locked}>
    <legend>{locked ? 'Svarmuligheder' : question.kind === 'multiple' ? 'Vælg alle korrekte svar' : 'Vælg ét svar'}
      {shortcuts && !locked && <span>
        {question.kind === 'multiple' && <span>{selected?.selectedOptions.length ?? 0} valgt</span>}
        {!!selected?.selectedOptions.length && <button type="button" className="lup-knowledge-jump" disabled={disabled}
          onClick={event => {
            const first = event.currentTarget.closest('fieldset')?.querySelector<HTMLInputElement>('input:enabled');
            choose({ questionId: question.id, selectedOptions: [], text: null });
            first?.focus();
          }}>Ryd valg</button>}
      </span>}
    </legend>
    {options.map((option, index) => {
      const checked = selected?.selectedOptions.includes(index) ?? false;
      const letter = String.fromCharCode(65 + index);
      const isCorrect = result?.correctOptions.includes(index);
      const status = isCorrect ? 'is-correct' : result && checked ? 'is-incorrect' : '';
      const muted = !locked && exclude?.options.includes(index);
      const label = <label className={[checked ? 'is-selected' : '', status, muted ? 'is-excluded' : ''].filter(Boolean).join(' ')} key={index}>
        <input name={fieldId + '-' + question.id} type={question.kind === 'multiple' ? 'checkbox' : 'radio'} checked={checked}
          disabled={muted} aria-keyshortcuts={shortcuts && !locked && !muted ? letter : undefined}
          onChange={event => choose(optionAnswer(question, selected, index, event.target.checked))} />
        {shortcuts && <kbd className="lup-knowledge-option-letter" aria-hidden="true">{letter}</kbd>}
        <QuestionText text={option} />
        {status && <span className="lup-knowledge-option-feedback" aria-hidden="true">{isCorrect ? '✓' : '×'}</span>}
      </label>;
      if (!exclude) return label;
      return <div key={index} data-tone={index % 4} className="kc-option">
        {label}
        {!locked && <button type="button" className="kc-eliminate" disabled={checked || disabled}
          aria-label={(muted ? 'Gendan svar ' : 'Udeluk svar ') + letter}
          title={muted ? 'Gendan svar' : checked ? 'Dit valgte svar' : 'Udeluk svar'}
          onClick={() => exclude.toggle(index)}>
          <MissionIcon name={checked ? 'check' : muted ? 'restore' : 'remove'} />
        </button>}
      </div>;
    })}
  </fieldset>;
}

function AnswerFeedback({ question, review, answer, heading, mission }: {
  question: Question; review: Review; answer?: Answer; heading: Ref<HTMLHeadingElement>; mission?: Mission;
}) {
  const id = useId();
  const expression = review.correct ? mission?.host?.correct : mission?.host?.retry;
  return <section className={`lup-knowledge-answer-feedback ${review.correct ? 'is-correct' : 'is-incorrect'}`} aria-labelledby={id}>
    <div className="lup-knowledge-feedback-header">
      {expression ? <img src={expression} width="50" height="50" alt="" />
        : <span className="lup-knowledge-feedback-mark" aria-hidden="true">{review.correct ? '✓' : '×'}</span>}
      <h3 id={id} tabIndex={-1} ref={heading}>{review.correct ? 'Korrekt' : 'Forkert'}</h3>
      {mission && review.correct && <span className="kc-earned"><MissionIcon name="star" /> 1 stjerne</span>}
    </div>
    <div className="lup-knowledge-feedback-body">
      <ReviewDetails question={question} review={review} answer={answer} immediate compare />
    </div>
  </section>;
}

function CopyableCode({ code }: { code: string }) {
  const [status, setStatus] = useState('');

  async function copy() {
    try {
      await navigator.clipboard.writeText(code);
      setStatus('Koden er kopieret.');
    } catch {
      setStatus('Koden kunne ikke kopieres. Markér den for at kopiere manuelt.');
    }
  }

  return <span className="lup-knowledge-code-block">
    <span className="lup-knowledge-code"><code>{code}</code></span>
    <button className="secondary" type="button" onClick={copy}>Kopiér kode</button>
    <span role="status" className="lup-knowledge-copy-status">{status}</span>
  </span>;
}

function QuestionText({ text, copyCode = false }: { text: string; copyCode?: boolean }) {
  let parts = text.split(/\x60{3}[^\r\n\x60]*\r?\n([\s\S]*?)\x60{3}/g);
  if (copyCode && parts.length === 1) {
    // The legacy C# prompts put complete examples directly after the question.
    const example = /^([\s\S]+?[?:])\s+([\s\S]+[;}])(\?)?$/.exec(text);
    const startsWithCode = /^(?:(?:for|foreach|while|if|switch)\s*\(|(?:public\s+)?(?:bool|int|string|var|double|[A-Z]\w*)\s+[A-Za-z_]\w*\s*[=(]|Console\.Write(?:Line)?\s*\()/;
    if (example && startsWithCode.test(example[2])) {
      const [, intro, code, suffix] = example;
      if (!suffix) parts = [intro, code];
      else if (intro.endsWith(':')) parts = [intro.slice(0, -1) + suffix, code];
    }
  }
  return <span className="lup-knowledge-text">
    {parts.map((part, index) => index % 2
      ? copyCode ? <CopyableCode key={index} code={part.trimEnd()} />
        : <span className="lup-knowledge-code" key={index}><code>{part.trimEnd()}</code></span>
      : <Fragment key={index}>{part.split(/\x60([^\x60\r\n]+)\x60/g).map((word, i) =>
        i % 2 ? <code key={i}>{word}</code> : <Fragment key={i}>{word}</Fragment>)}</Fragment>)}
  </span>;
}

function learnMore(value: string | null | undefined): URL | null {
  if (!value) return null;
  try {
    const url = new URL(value, window.location.origin);
    return url.origin === window.location.origin || url.protocol === 'https:' ? url : null;
  } catch {
    return null;
  }
}

function OptionExplanations({ items, review, answer }: {
  items: { option: string; explanation: string; index: number }[]; review?: Review; answer?: Answer;
}) {
  if (!items.length) return null;
  return <ul className="lup-knowledge-option-explanations" aria-label="Forklaringer til svarmuligheder">
    {items.map(({ option, explanation, index }) => {
      const state = review?.correctOptions.includes(index) ? 'is-correct' : answer?.selectedOptions.includes(index) ? 'is-incorrect' : '';
      return <li key={index} className={state}>
        <strong>{review && <span>{String.fromCharCode(65 + index)} · </span>}<QuestionText text={option} /></strong>
        <p><QuestionText text={explanation} copyCode={Boolean(review)} /></p>
      </li>;
    })}
  </ul>;
}

function ReviewDetails({ question, review, answer, immediate = false, compare = false }: {
  question: Question; review: Review; answer?: Answer; immediate?: boolean; compare?: boolean;
}) {
  const options = optionsOf(question);
  const selection = answer?.text || answer?.selectedOptions.map(index => options[index]).filter(Boolean).join(', ');
  const expected = (review.acceptedAnswers?.length ? review.acceptedAnswers
    : review.correctOptions?.map(index => options[index]).filter(Boolean))?.join(', ');
  const link = learnMore(review.learnMoreUrl);
  const allExplanations = options.flatMap((option, index) => {
    const explanation = review.optionExplanations?.[index];
    return explanation ? [{ option, explanation, index }] : [];
  });
  const relevant = new Set([...review.correctOptions, ...(answer?.selectedOptions ?? [])]);
  const shownExplanations = immediate ? allExplanations.filter(item => relevant.has(item.index)) : allExplanations;
  const otherExplanations = immediate ? allExplanations.filter(item => !relevant.has(item.index)) : [];

  const showKey = expected && (!review.correct || expected !== selection);

  return <>
    {compare ? <div className="lup-knowledge-compare">
      <div className={review.correct ? 'is-correct' : 'is-incorrect'}>
        <strong>Dit svar</strong>
        <AnswerSummary question={question} answer={answer} />
      </div>
      {showKey && <div className="is-correct">
        <strong>{review.acceptedAnswers.length > 1 ? 'Godkendte svar' : 'Facit'}</strong>
        {question.kind === 'short' ? review.acceptedAnswers.map((text, index) => <QuestionText key={index} text={text} />)
          : <AnswerSummary question={question} answer={{ questionId: question.id, text: null, selectedOptions: review.correctOptions }} />}
      </div>}
    </div> : <>
      {selection && <p className="lup-knowledge-answer-row"><strong>Dit svar</strong> <QuestionText text={selection} /></p>}
      {showKey && <p className="lup-knowledge-answer-row"><strong>Facit</strong> <QuestionText text={expected} /></p>}
    </>}
    {review.explanation && <p className="lup-knowledge-explanation">
      {compare && <strong>Forklaring</strong>}<QuestionText text={review.explanation} copyCode={compare} />
    </p>}
    <OptionExplanations items={shownExplanations} review={compare ? review : undefined} answer={compare ? answer : undefined} />
    {otherExplanations.length > 0 && <details className="lup-knowledge-extra-explanations">
      <summary>Se forklaringer til de øvrige svar</summary>
      <OptionExplanations items={otherExplanations} />
    </details>}
    {review.comment && <p className="lup-knowledge-feedback"><strong>Underviserens kommentar</strong> {review.comment}</p>}
    {link && <div className="lup-knowledge-source">
      <a href={link.href} target={compare ? '_blank' : undefined} title={compare ? 'Åbner i en ny fane' : undefined}
        rel={link.origin === window.location.origin ? 'noopener' : 'noreferrer'}>{review.learnMoreTitle || 'Læs mere'}</a>
      {review.learnMoreDescription && <p>{review.learnMoreDescription}</p>}
    </div>}
  </>;
}

export type RehearsalItem = { question: Question; result: Review; title?: string };

// Only rehearse automatically gradable questions for which the server has already released a key.
function canRehearse({ question, result }: RehearsalItem) {
  return question.id === result.questionId && !result.correct
    && (question.kind === 'short' ? result.acceptedAnswers.length > 0 : result.correctOptions.length > 0);
}

function matchesKey(answer: Answer, { question, result }: RehearsalItem) {
  if (question.kind === 'short') {
    const normalize = (text: string) => text.trim().replace(/\s+/gu, ' ').normalize('NFC').toUpperCase();
    return result.acceptedAnswers.some(expected => normalize(expected) === normalize(answer.text ?? ''));
  }
  return result.correctOptions.length === answer.selectedOptions.length
    && result.correctOptions.every(option => answer.selectedOptions.includes(option));
}

export function Rehearsal({ items, onExit, exitLabel = 'Tilbage til resultatet' }: {
  items: RehearsalItem[]; onExit: () => void; exitLabel?: string;
}) {
  const [round, setRound] = useState(() => items.filter(canRehearse));
  const [again, setAgain] = useState<RehearsalItem[]>([]);
  const [index, setIndex] = useState(0);
  const [answer, setAnswer] = useState<Answer>();
  const [feedback, setFeedback] = useState<Review>();
  const prompt = useRef<HTMLDivElement>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  const item = round[index];
  const checked = index + Number(Boolean(feedback));
  const choose = (next: Answer) => setAnswer(next);

  useEffect(() => {
    if (feedback || !item) heading.current?.focus();
    else prompt.current?.focus();
  }, [index, feedback, item]);

  function advance() {
    if (!answer || !answered(answer) || !item) return;
    if (!feedback) {
      const correct = matchesKey(answer, item);
      if (!correct) setAgain(previous => [...previous, item]);
      // A teacher's comment belongs to the submitted answer, not the rehearsal.
      setFeedback({ ...item.result, correct, comment: null });
    } else {
      setAnswer(undefined);
      setFeedback(undefined);
      setIndex(index + 1);
    }
  }

  return <section className="lup-knowledge-question lup-knowledge-rehearsal" aria-label="Øv fejl"
    onKeyDown={item ? event => answerShortcut(event, item.question, answer, Boolean(feedback), choose, advance) : undefined}>
    <div className="lup-knowledge-topline">
      <span>Øv fejl</span>
      {item && <span>Spørgsmål {index + 1} af {round.length}</span>}
    </div>
    {!!round.length && <progress className="lup-knowledge-progress" max={round.length} value={checked}
      aria-label={`${checked} af ${round.length} tjekket`} />}
    <p className="lup-knowledge-meta">Du øver dig i denne fane. Det bruger ingen forsøg og ændrer ikke dine resultater.</p>
    {item ? <>
      {item.title && <p className="lup-knowledge-origin">{item.title}</p>}
      <div className="lup-knowledge-prompt" tabIndex={-1} ref={prompt}>
        <QuestionText key={index} text={item.question.prompt} copyCode />
      </div>
      <AnswerFields question={item.question} selected={answer} result={feedback} locked={Boolean(feedback)} shortcuts choose={choose} />
      {feedback && <AnswerFeedback question={item.question} review={feedback} answer={answer} heading={heading} />}
    </> : <h3 ref={heading} tabIndex={-1}>{round.length
      ? `${round.length - again.length} af ${round.length} rigtige i øverunden`
      : 'Der er ingen fejl at øve lige nu.'}</h3>}
    <div className="lup-knowledge-actions">
      <button type="button" className="secondary" onClick={onExit}>{exitLabel}</button>
      {item ? <button type="button" className="action" disabled={!answer || !answered(answer)} onClick={advance} aria-keyshortcuts="Enter">
        {!feedback ? 'Tjek svar' : index + 1 === round.length ? 'Se resultat' : 'Næste'}
      </button> : again.length > 0 && <button type="button" className="action"
        onClick={() => { setRound(again); setAgain([]); setIndex(0); }}>Øv resten igen ({again.length})</button>}
    </div>
  </section>;
}

type ReviewFilter = 'all' | 'wrong' | 'marked';

function AttemptReview({ attempt, actions, inline }: { attempt: Attempt; actions: ReactNode; inline: boolean }) {
  const [filter, setFilter] = useState<ReviewFilter>('all');
  const [query, setQuery] = useState('');
  const [single, setSingle] = useState(!inline);
  const [currentId, setCurrentId] = useState<string>();
  const { marked, toggleMark } = useMarks(attempt);
  const [rehearsing, setRehearsing] = useState<'all' | 'one'>();
  const heading = useRef<HTMLHeadingElement>(null);
  const activePrompt = useRef<HTMLDivElement>(null);
  const focusQuestion = useRef(false);

  const results = attempt.status === 'graded' ? attempt.results : null;
  const rows = useMemo(() => {
    const reviews = new Map(results?.map(item => [item.questionId, item]));
    const answers = new Map(attempt.answers.map(item => [item.questionId, item]));
    return attempt.questions.flatMap((question, index) => {
      const result = reviews.get(question.id);
      if (!result) return [];
      return [{ question, index, result, answer: answers.get(question.id) }];
    });
  }, [attempt, results]);
  const wrongCount = rows.filter(row => !row.result.correct).length;
  const mistakes = rows.filter(canRehearse);
  const percent = rows.length ? Math.round((rows.length - wrongCount) / rows.length * 100) : 0;
  const term = query.trim().toLocaleLowerCase('da');
  const visible = rows.filter(({ question, result }) => {
    if (filter === 'wrong' && result.correct || filter === 'marked' && !marked.has(question.id)) return false;
    return !term || question.prompt.toLocaleLowerCase('da').includes(term);
  });
  const position = Math.max(0, visible.findIndex(row => row.question.id === currentId));
  const active = visible[position];
  const overview = useOverview(single && !rehearsing ? position : -1);

  useEffect(() => {
    if (!inline && !rehearsing && !focusQuestion.current) heading.current?.focus();
  }, [inline, rehearsing]);

  useEffect(() => {
    if (rehearsing || !focusQuestion.current) return;
    focusQuestion.current = false;
    const target = activePrompt.current ?? heading.current;
    target?.focus({ preventScroll: true });
    target?.scrollIntoView({ block: 'nearest' });
  });

  if (rehearsing) return <Rehearsal items={rehearsing === 'one' ? [active] : mistakes}
    exitLabel={rehearsing === 'one' ? 'Tilbage til spørgsmålet' : 'Tilbage til resultatet'}
    onExit={() => {
      focusQuestion.current = rehearsing === 'one';
      setRehearsing(undefined);
    }} />;

  function select(index: number, asSingle = true) {
    const row = visible[index];
    if (!row) return;
    focusQuestion.current = true;
    setCurrentId(row.question.id);
    setSingle(asSingle);
    if (row === active && asSingle === single) {
      focusQuestion.current = false;
      activePrompt.current?.focus();
    }
  }

  function browse(event: KeyboardEvent<HTMLElement>) {
    if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey
      || !(event.target instanceof HTMLElement) || event.target.closest('input, textarea, select, [contenteditable]')
      || !window.getSelection()?.isCollapsed) return;
    if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') {
      event.preventDefault();
      select(position + (event.key === 'ArrowLeft' ? -1 : 1));
    }
  }

  const next = position + 1 < visible.length;
  const many = visible.length > 1;
  return <div className="lup-knowledge-result" onKeyDown={single && many ? browse : undefined}>
    <div className={inline ? undefined : 'lup-knowledge-result-heading'}>
      {!inline && results && <div className="lup-knowledge-score" aria-hidden="true">
        <svg viewBox="0 0 42 42">
          <circle cx="21" cy="21" r="18" />
          <circle cx="21" cy="21" r="18" pathLength="100" strokeDasharray={`${percent} 100`} />
        </svg>
        <strong>{percent}%</strong>
      </div>}
      <div>
        <h3 ref={heading} tabIndex={inline ? undefined : -1}>
          {attempt.score == null || !results ? 'Afleveret' : `${attempt.score} af ${attempt.questions.length} point`}
        </h3>
        {!inline && results && <dl className="lup-knowledge-result-totals">
          <div className="is-correct"><dt>Korrekte</dt><dd>{rows.length - wrongCount}</dd></div>
          <div className="is-incorrect"><dt>Forkerte</dt><dd>{wrongCount}</dd></div>
        </dl>}
      </div>
      {!inline && <div className="lup-knowledge-result-actions">
        {mistakes.length > 0 && <button type="button" className="action" onClick={() => setRehearsing('all')}>
          Øv fejl ({mistakes.length})
        </button>}
        {actions}
      </div>}
    </div>
    {attempt.status === 'submitted' && <p>Venter på underviserens vurdering.</p>}
    {attempt.status === 'graded' && !results && <p>Facit og forklaringer vises, når underviseren frigiver dem.</p>}
    {!inline && results && <>
      {wrongCount > 0 && <p className="lup-knowledge-meta">{mistakes.length > 0 && 'Øv fejl uden at bruge et nyt forsøg. '}
        {wrongCount > mistakes.length && 'Manuelt bedømte svar kan kun gennemgås.'}
      </p>}
      <div className="lup-knowledge-review-toolbar">
        <div className="lup-knowledge-review-filters" role="group" aria-label="Vis spørgsmål i gennemgangen">
          <button className="secondary" type="button" aria-pressed={filter === 'all'} onClick={() => setFilter('all')}>Alle spørgsmål</button>
          <button className="secondary" type="button" aria-pressed={filter === 'wrong'} onClick={() => setFilter('wrong')}>Kun forkerte ({wrongCount})</button>
          {marked.size > 0 && <button className="secondary" type="button" aria-pressed={filter === 'marked'}
            onClick={() => setFilter('marked')}>Markerede ({marked.size})</button>}
        </div>
        {rows.length > 6 && <input type="search" aria-label="Søg i spørgsmål" placeholder="Søg i spørgsmål"
          value={query} onChange={event => setQuery(event.target.value)} />}
        {rows.length > 1 && <div className="lup-knowledge-view-mode" role="group" aria-label="Visning">
          <button type="button" aria-pressed={single} onClick={() => setSingle(true)}>Ét ad gangen</button>
          <button type="button" aria-pressed={!single} onClick={() => setSingle(false)}>Liste</button>
        </div>}
      </div>
      {!active && <div className="lup-knowledge-empty-results">
        <p role="status">{filter === 'wrong' && !wrongCount ? 'Du havde ingen forkerte svar.' : 'Ingen spørgsmål matcher dit valg.'}</p>
        <button type="button" className="secondary" onClick={() => { setFilter('all'); setQuery(''); }}>Vis alle spørgsmål</button>
      </div>}
    </>}
    {active && <div className={single ? 'lup-knowledge-workspace lup-knowledge-review-focus' : undefined}>
      <ol className="lup-knowledge-review">
        {(single ? [active] : visible).map(({ question, result, answer, index }, rowIndex) => {
          const selected = question.id === active.question.id;
          const status = <span className={result.correct ? 'lup-knowledge-correct' : 'lup-knowledge-incorrect'}>
            {!inline && <span aria-hidden="true">{result.correct ? '✓ ' : '× '}</span>}
            {result.correct ? 'Korrekt' : 'Forkert'}
          </span>;
          return <li key={question.id} value={index + 1}>
            {inline ? <p>{status}</p> : <div className="lup-knowledge-review-label">
              <strong>Spørgsmål {index + 1}{single && visible.length === rows.length && ` af ${rows.length}`}</strong>{status}
              <MarkButton active={marked.has(question.id)} onClick={() => {
                if (filter === 'marked') {
                  focusQuestion.current = true;
                  if (marked.size === 1) setFilter('all');
                  else {
                    const removing = single ? position : rowIndex;
                    setCurrentId((visible[removing + 1] ?? visible[removing - 1])?.question.id);
                  }
                }
                toggleMark(question.id);
              }} />
              {!single && <button type="button" className="lup-knowledge-jump" onClick={() => select(rowIndex)}
                aria-label={`Vis spørgsmål ${index + 1} alene`}>Vis alene</button>}
              {single && many && <button type="button" className="lup-knowledge-show-nav" onClick={() => {
                overview.current?.querySelector<HTMLButtonElement>('[aria-current="step"]')?.focus();
              }}>Oversigt</button>}
            </div>}
            <div className="lup-knowledge-prompt" ref={selected ? activePrompt : undefined} tabIndex={inline ? undefined : -1}>
              <QuestionText text={question.prompt} copyCode={!inline} />
            </div>
            <ReviewDetails question={question} review={result} answer={answer} compare={!inline} />
            {single && (many || canRehearse({ question, result })) && <div className="lup-knowledge-actions">
              {many && <button type="button" className="secondary" disabled={!position}
                aria-keyshortcuts="ArrowLeft" onClick={() => select(position - 1)}>Forrige</button>}
              {canRehearse({ question, result }) && <button type="button" className="lup-knowledge-jump"
                onClick={() => setRehearsing('one')}>Øv dette spørgsmål</button>}
              {many && <button type="button" className="action" onClick={() => select(next ? position + 1 : position, next)}
                aria-keyshortcuts={next ? 'ArrowRight' : undefined}>{next ? 'Næste' : 'Vis liste'}</button>}
            </div>}
          </li>;
        })}
      </ol>
      {single && many && <nav ref={overview} className="lup-knowledge-question-nav" aria-label="Gennemgang">
        <h3>Gennemgang <span>{position + 1} af {visible.length}</span></h3>
        <progress className="lup-knowledge-progress" max={visible.length} value={position + 1} aria-label="Placering i gennemgangen" />
        <ol>
          {visible.map(({ question, result, index }, i) => <li key={question.id}>
            <button type="button" aria-current={position === i ? 'step' : undefined}
              aria-label={`Spørgsmål ${index + 1}, ${result.correct ? 'korrekt' : 'forkert'}${marked.has(question.id) ? ', markeret' : ''}`}
              className={`is-answered ${result.correct ? 'is-correct' : 'is-incorrect'}`} onClick={() => select(i)}>
              {index + 1}<span aria-hidden="true">{result.correct ? '✓' : '×'}</span>
              {marked.has(question.id) && <Bookmark />}
            </button>
          </li>)}
        </ol>
        <p className="lup-knowledge-key-hint"><kbd>←</kbd> <kbd>→</kbd> Skift spørgsmål</p>
      </nav>}
    </div>}
    {inline && <div className="lup-knowledge-actions">{actions}</div>}
  </div>;
}
