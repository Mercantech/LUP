import { Fragment, useEffect, useId, useMemo, useRef, useState } from 'react';
import type { KeyboardEvent, MouseEvent, ReactNode, Ref } from 'react';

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

export type CharacterHostPresentation = { slug: string; name: string; profilePath: string; portrait?: string | null };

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
  const presenter = characterHost && props.characterHosts?.find(host => host.slug === characterHost.slug);
  const practiceStage = !attempt ? 'is-intro' : attempt.status === 'started' ? 'is-answering' : 'is-reviewing';
  const anotherAttemptIsActive = practice && publication?.activeAttemptId && publication.activeAttemptId !== attempt?.id;
  const retryLabel = anotherAttemptIsActive ? 'Fortsæt igangværende forsøg' : 'Nyt forsøg';

  return <section className={`lup-knowledge-player${inline ? ' is-inline' : ' is-standalone'}${practice ? ' is-practice ' + practiceStage : ''}`}
    aria-labelledby={headingId}>
    <header className="lup-knowledge-header">
      <div>
        <h2 id={headingId}>{publication?.title ?? 'Videnstjek'}</h2>
        {publication && <PublicationMeta publication={publication} />}
      </div>
      {presenter && characterHost && <aside className="lup-knowledge-host" aria-label="Quizvært">
        {presenter.portrait && <img src={presenter.portrait} alt="" width="52" height="52" />}
        <div>
          <a href={presenter.profilePath}>Vært: {presenter.name}</a>
          <p>{characterHost.intro}</p>
        </div>
      </aside>}
      {inline && publication && attempt?.status !== 'started' &&
        <a className="secondary" href={openUrl}>Åbn på egen side</a>}
    </header>
    {loading && <p role="status">Henter videnstjek…</p>}
    {error && <div className="lup-knowledge-error" role="alert">
      <p>{error}</p>
      {!publication && <button type="button" className="secondary" onClick={() => setReload(current => current + 1)}>Prøv igen</button>}
    </div>}
    {publication && !attempt && <div className="lup-knowledge-intro">
      {publication.description && <p className="lup-knowledge-description">{publication.description}</p>}
      {practice && <p className="lup-knowledge-intro-note">Når du tjekker et svar, bliver det låst, og du får facit med det samme.</p>}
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
        openUrl={inline ? openUrl : undefined} practice={practice} />}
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

function AttemptForm({ initialAttempt, api, onAttempt, openUrl, practice }: {
  initialAttempt: Attempt; api: CheckApi; onAttempt: (attempt: Attempt) => void; openUrl?: string; practice: boolean;
}) {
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
  const [marked, setMarked] = useState(() => readMarks(initialAttempt));
  const overview = useRef<HTMLElement>(null);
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
    prompt.current?.focus();
  }, [draft.questionIndex, confirming]);

  useEffect(() => {
    if (!questionResult || !focusFeedback.current) return;
    focusFeedback.current = false;
    feedback.current?.focus();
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
  const hasNext = draft.questionIndex + 1 < count;
  const QuestionSection = standalone ? 'section' : 'div';
  const markedIndex = initialAttempt.questions.findIndex((q, index) => index > draft.questionIndex && marked.has(q.id));
  const nextMarked = markedIndex >= 0 ? markedIndex : initialAttempt.questions.findIndex(q => marked.has(q.id));

  function toggleMark() {
    const next = new Set(marked);
    if (!next.delete(question.id)) next.add(question.id);
    setMarked(next);
    const key = 'lup-knowledge-marks:' + initialAttempt.id;
    try {
      if (next.size) sessionStorage.setItem(key, JSON.stringify([...next]));
      else sessionStorage.removeItem(key);
    } catch { /* Keep the marks in memory even in private browsers. */ }
  }

  function confirmSubmission() {
    focusNext.current = true;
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

  return <>
    <div className="lup-knowledge-attempt-progress">
      <div className="lup-knowledge-topline">
        <span>{confirming ? 'Aflevering' : `Spørgsmål ${draft.questionIndex + 1} af ${count}`}</span>
        <label className="lup-knowledge-progress-count" htmlFor={progressId}>
          {finishedCount} af {count} {practice ? 'tjekket' : 'besvaret'}
        </label>
        {openUrl && <a className="secondary" href={openUrl} onClick={open}>Åbn på egen side</a>}
      </div>
      <progress className="lup-knowledge-progress" id={progressId} max={count} value={finishedCount} />
    </div>
    <div className={standalone ? 'lup-knowledge-workspace' : undefined}>
      <QuestionSection className={standalone ? 'lup-knowledge-question' : undefined} aria-label={standalone ? 'Aktuelt spørgsmål' : undefined}
        aria-busy={checking || undefined} onKeyDown={standalone && !disabled && !confirming
          ? event => answerShortcut(event, question, selected, locked, choose, primaryAction) : undefined}>
        {standalone && !confirming && <div className="lup-knowledge-tools">
          <button type="button" className="lup-knowledge-flag" aria-pressed={marked.has(question.id)}
            onClick={toggleMark} disabled={disabled}>
            <Bookmark />{marked.has(question.id) ? 'Markeret' : 'Markér til senere'}
          </button>
          <button type="button" className="lup-knowledge-show-nav" onClick={() => {
            const current = overview.current?.querySelector<HTMLButtonElement>('[aria-current="step"]');
            current?.focus();
          }} disabled={disabled}>Oversigt</button>
        </div>}
        <div className="lup-knowledge-prompt" tabIndex={-1} ref={prompt}>
          {confirming ? <h3>Aflever videnstjek</h3> : <QuestionText key={question.id} text={question.prompt} copyCode={standalone} />}
        </div>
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
        </> : <>
          <AnswerFields question={question} selected={selected} disabled={disabled} locked={locked} shortcuts={standalone}
            result={practice ? questionResult : undefined} choose={choose}
            onBlur={() => { if (currentDraft.current !== savedDraft.current && !saveError) void flush(); }} />
          {practice && questionResult && <AnswerFeedback question={question} review={questionResult} answer={selected} heading={feedback} />}
          {!practice && locked && <p className="lup-knowledge-meta">Svaret er tjekket og låst.</p>}
          <div className="lup-knowledge-actions">
            <button type="button" className="secondary" disabled={disabled || draft.questionIndex === 0}
              onClick={() => move(draft.questionIndex - 1)}>Forrige</button>
            {practice && !locked && count > 1 && <button type="button" className="lup-knowledge-jump" disabled={disabled}
              onClick={next}>Spring over</button>}
            <button type="button" className="action" disabled={disabled || (practice && !locked && !canCheck)} onClick={primaryAction}
              aria-keyshortcuts={standalone ? 'Enter' : undefined}>
              {checking ? 'Tjekker…' : practice && !locked ? 'Tjek svar' : hasNext ? 'Næste' : 'Gå til aflevering'}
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
        <h3>Spørgsmålsoversigt</h3>
        <ol>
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
        {nextMarked !== -1 && (nextMarked !== draft.questionIndex || confirming) && <button type="button" className="lup-knowledge-jump" disabled={disabled}
          onClick={() => move(nextMarked)}>Næste markerede ({marked.size})</button>}
        {!confirming && missing !== -1 && missing !== draft.questionIndex && <button type="button" className="lup-knowledge-jump"
          disabled={disabled} onClick={() => move(missing)}>{practice ? 'Første utjekkede' : 'Første ubesvarede'}</button>}
        {!confirming && missing === -1 && hasNext && <button type="button" className="lup-knowledge-jump"
          disabled={disabled} onClick={confirmSubmission}>Se aflevering</button>}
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
  locked: boolean, choose: (answer: Answer) => void, primaryAction: () => void) {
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
  if (index >= optionsOf(question).length) return;
  event.preventDefault();
  choose(optionAnswer(question, selected, index, !selected?.selectedOptions.includes(index)));
}

function AnswerFields({ question, selected, result, choose, locked, disabled = false, shortcuts, onBlur }: {
  question: Question; selected?: Answer; result?: Review; choose: (answer: Answer, wait?: number) => void;
  locked: boolean; disabled?: boolean; shortcuts: boolean; onBlur?: () => void;
}) {
  const fieldId = useId();
  if (question.kind === 'short') return <label className="lup-knowledge-short">Dit svar
    <textarea rows={3} maxLength={1000} value={selected?.text ?? ''} disabled={disabled || locked}
      onChange={event => choose({ questionId: question.id, selectedOptions: [], text: event.target.value }, 350)}
      onBlur={onBlur} />
  </label>;

  return <fieldset className="lup-knowledge-options" disabled={disabled || locked}>
    <legend>{locked ? 'Svarmuligheder' : question.kind === 'multiple' ? 'Vælg alle korrekte svar' : 'Vælg ét svar'}</legend>
    {optionsOf(question).map((option, index) => {
      const checked = selected?.selectedOptions.includes(index) ?? false;
      const letter = String.fromCharCode(65 + index);
      const isCorrect = result?.correctOptions.includes(index);
      const status = isCorrect ? 'is-correct' : result && checked ? 'is-incorrect' : '';
      return <label className={[checked ? 'is-selected' : '', status].filter(Boolean).join(' ')} key={index}>
        <input name={fieldId + '-' + question.id} type={question.kind === 'multiple' ? 'checkbox' : 'radio'} checked={checked}
          aria-keyshortcuts={shortcuts && !locked ? letter : undefined}
          onChange={event => choose(optionAnswer(question, selected, index, event.target.checked))} />
        {shortcuts && <kbd className="lup-knowledge-option-letter" aria-hidden="true">{letter}</kbd>}
        <QuestionText text={option} />
        {status && <span className="lup-knowledge-option-feedback" aria-hidden="true">{isCorrect ? '✓' : '×'}</span>}
      </label>;
    })}
  </fieldset>;
}

function AnswerFeedback({ question, review, answer, heading }: {
  question: Question; review: Review; answer?: Answer; heading: Ref<HTMLHeadingElement>;
}) {
  const id = useId();
  return <section className={`lup-knowledge-answer-feedback ${review.correct ? 'is-correct' : 'is-incorrect'}`} aria-labelledby={id}>
    <div className="lup-knowledge-feedback-header">
      <span className="lup-knowledge-feedback-mark" aria-hidden="true">{review.correct ? '✓' : '×'}</span>
      <h3 id={id} tabIndex={-1} ref={heading}>{review.correct ? 'Korrekt' : 'Forkert'}</h3>
    </div>
    <div className="lup-knowledge-feedback-body">
      <ReviewDetails question={question} review={review} answer={answer} immediate />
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

function OptionExplanations({ items }: { items: { option: string; explanation: string; index: number }[] }) {
  if (!items.length) return null;
  return <ul className="lup-knowledge-option-explanations" aria-label="Forklaringer til svarmuligheder">
    {items.map(({ option, explanation, index }) => <li key={index}>
      <strong><QuestionText text={option} /></strong>
      <p><QuestionText text={explanation} /></p>
    </li>)}
  </ul>;
}

function ReviewDetails({ question, review, answer, immediate = false }: {
  question: Question; review: Review; answer?: Answer; immediate?: boolean;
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

  return <>
    {selection && <p className="lup-knowledge-answer-row"><strong>Dit svar</strong> <QuestionText text={selection} /></p>}
    {expected && (!review.correct || expected !== selection) && <p className="lup-knowledge-answer-row"><strong>Facit</strong> <QuestionText text={expected} /></p>}
    {review.explanation && <p><QuestionText text={review.explanation} /></p>}
    <OptionExplanations items={shownExplanations} />
    {otherExplanations.length > 0 && <details className="lup-knowledge-extra-explanations">
      <summary>Se forklaringer til de øvrige svar</summary>
      <OptionExplanations items={otherExplanations} />
    </details>}
    {review.comment && <p className="lup-knowledge-feedback"><strong>Underviserens kommentar</strong> {review.comment}</p>}
    {link && <div className="lup-knowledge-source">
      <a href={link.href} rel={link.origin === window.location.origin ? undefined : 'noreferrer'}>{review.learnMoreTitle || 'Læs mere'}</a>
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

function AttemptReview({ attempt, actions, inline }: { attempt: Attempt; actions: ReactNode; inline: boolean }) {
  const [filter, setFilter] = useState<'all' | 'wrong' | 'marked'>('all');
  const [marked] = useState(() => readMarks(attempt));
  const [rehearsing, setRehearsing] = useState(false);
  const heading = useRef<HTMLHeadingElement>(null);
  const results = attempt.status === 'graded' ? attempt.results : null;
  const wrongCount = results?.filter(result => !result.correct).length ?? 0;
  const reviews = new Map(results?.map(item => [item.questionId, item]));
  const mistakes = attempt.questions.flatMap(question => {
    const result = reviews.get(question.id);
    return result && canRehearse({ question, result }) ? [{ question, result }] : [];
  });
  const percent = results?.length ? Math.round((results.length - wrongCount) / results.length * 100) : 0;

  useEffect(() => {
    if (!inline && !rehearsing) heading.current?.focus();
  }, [inline, rehearsing]);

  if (rehearsing && mistakes.length) return <Rehearsal items={mistakes} onExit={() => setRehearsing(false)} />;

  return <div className="lup-knowledge-result">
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
          <div className="is-correct"><dt>Korrekte</dt><dd>{results.length - wrongCount}</dd></div>
          <div className="is-incorrect"><dt>Forkerte</dt><dd>{wrongCount}</dd></div>
        </dl>}
      </div>
      {!inline && <div className="lup-knowledge-result-actions">
        {mistakes.length > 0 && <button type="button" className="action" onClick={() => setRehearsing(true)}>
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
      <div className="lup-knowledge-review-filters" role="group" aria-label="Vis spørgsmål i gennemgangen">
        <button className="secondary" type="button" aria-pressed={filter === 'all'} onClick={() => setFilter('all')}>Alle spørgsmål</button>
        <button className="secondary" type="button" aria-pressed={filter === 'wrong'} onClick={() => setFilter('wrong')}>Kun forkerte ({wrongCount})</button>
        {marked.size > 0 && <button className="secondary" type="button" aria-pressed={filter === 'marked'}
          onClick={() => setFilter('marked')}>Markerede ({marked.size})</button>}
      </div>
    </>}
    {filter === 'wrong' && wrongCount === 0 && <p role="status">Du havde ingen forkerte svar.</p>}
    {results && (filter !== 'wrong' || wrongCount > 0) && <ol className="lup-knowledge-review">
      {attempt.questions.map((question, index) => {
        const review = reviews.get(question.id);
        if (!review || filter === 'wrong' && review.correct || filter === 'marked' && !marked.has(question.id)) return null;
        const answer = attempt.answers.find(item => item.questionId === question.id);
        return <li key={question.id} value={index + 1}>
          <p className={review.correct ? 'lup-knowledge-correct' : 'lup-knowledge-incorrect'}>
            {review.correct ? 'Korrekt' : 'Forkert'}
            {!inline && marked.has(question.id) && <span className="lup-knowledge-marked"><Bookmark />Markeret</span>}
          </p>
          <div className="lup-knowledge-prompt"><QuestionText text={question.prompt} /></div>
          <ReviewDetails question={question} review={review} answer={answer} />
        </li>;
      })}
    </ol>}
    {inline && <div className="lup-knowledge-actions">{actions}</div>}
  </div>;
}
