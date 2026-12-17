import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { createRoot } from 'react-dom/client';
import type { EvaluationLookup } from './survey';
import { SurveyForm } from './SurveyForm';
import { Celebration, Stationery } from './Artwork';
import { requestSurvey } from './requests';
import './style.css';
import './booklet.css';

const codePattern = /^[A-Z0-9]{4,12}$/;
const path = window.location.pathname.replace(/^\/eval(?:\/s)?(?:\/|$)/i, '').replace(/\/$/, '');
const initialCode = (path || new URLSearchParams(location.search).get('code') || '').trim().toUpperCase();

function Header() {
  const privacy = useRef<HTMLDialogElement>(null);
  return (
    <header className="top">
      <div className="brand">
        <img src="/images/branding/pixel-lup.svg" alt="LUP" width="36" height="36" />
        Evaluering
      </div>
      <button className="privacy" type="button" onClick={() => privacy.current?.showModal()} aria-haspopup="dialog">
        <svg aria-hidden="true" viewBox="0 0 24 24" width="20" height="20">
          <path d="M12 2 4 5v6c0 5 3 8 8 11 5-3 8-6 8-11V5zM8.5 12l2.5 2.5 4.5-5" />
        </svg>
        Du svarer anonymt
      </button>
      <dialog ref={privacy} aria-labelledby="privacy-title">
        <h2 id="privacy-title">Hvem kan se mine svar?</h2>
        <p>Din underviser kan se svarene samlet og læse hver besvarelse for sig. Dit navn og din LUP-konto følger ikke med.</p>
        <p>Undgå navne og detaljer, der kan vise, hvem du er, når du skriver fritekst.</p>
        <form method="dialog"><button className="primary">Luk</button></form>
      </dialog>
    </header>
  );
}

function Welcome({ reaction, children }: { reaction: string; children: ReactNode }) {
  return (
    <main className={'eval-welcome' + (reaction === 'thank-you' ? ' complete' : '')}>
      <section className="intro">{children}</section>
      <div className="portrait" aria-hidden="true">
        {reaction === 'thank-you' && <Celebration />}
        <img width="384" height="384" src={`/images/characters/lupp/reactions/${reaction}.webp`} alt="" />
      </div>
    </main>
  );
}

function Join({ previous, problem, onJoin }: { previous: string; problem: string; onJoin: (code: string) => void }) {
  const [code, setCode] = useState(codePattern.test(previous) ? previous : '');
  const [error, setError] = useState(problem);
  const input = useRef<HTMLInputElement>(null);

  function join(event: FormEvent) {
    event.preventDefault();
    if (!codePattern.test(code)) {
      setError('Skriv hele koden fra din underviser. Den har 4 til 12 tegn.');
      input.current?.focus();
      return;
    }
    onJoin(code);
  }

  return (
    <Welcome reaction="feedback">
      <h1>Hvad synes du?</h1>
      <p>Indtast koden fra din underviser, og giv feedback på undervisningen.</p>
      <form className="join" onSubmit={join} autoComplete="off">
        <label htmlFor="eval-code">Evalueringskode</label>
        <input id="eval-code" aria-invalid={Boolean(error)} aria-describedby={error ? 'code-error' : undefined}
          autoCapitalize="characters" autoComplete="off" spellCheck={false} placeholder="AB23CD" maxLength={12}
          ref={input} value={code} onChange={event => {
            setCode(event.target.value.toUpperCase().replace(/[^A-Z0-9]/g, ''));
            setError('');
          }} />
        {error && <p role="alert" className="error" id="code-error">{error}</p>}
        <button className="primary" type="submit">Åbn evaluering
          <svg width="22" height="22" viewBox="0 0 24 24" aria-hidden="true"><path d="M4 12h16m-7-7 7 7-7 7" /></svg>
        </button>
      </form>
      <details>
        <summary>Hvor finder jeg koden?</summary>
        <p>Din underviser deler koden med holdet. Har du fået et link eller en QR-kode, kan du åbne den direkte.</p>
      </details>
    </Welcome>
  );
}

function App() {
  const [attempt, setAttempt] = useState({ code: initialCode });
  const [result, setResult] = useState<EvaluationLookup>();
  const [error, setError] = useState(initialCode && !codePattern.test(initialCode) ? 'Tjek linket, eller skriv koden her.' : '');
  const [sent, setSent] = useState(false);

  useEffect(() => {
    if (!codePattern.test(attempt.code)) return;
    const controller = new AbortController();
    requestSurvey(attempt.code, controller.signal).then(setResult).catch(reason => {
      if (!controller.signal.aborted) setError(reason.message);
    });
    return () => controller.abort();
  }, [attempt]);

  if (sent) return (
    <Welcome reaction="thank-you">
      <h1>Tak for dit svar!</h1>
      <p role="status">Din besvarelse er sendt anonymt. Du kan lukke siden nu.</p>
      <a className="secondary" href="/eval">Indtast en ny kode</a>
    </Welcome>
  );

  if (!attempt.code || error) return <Join previous={attempt.code} problem={error} onJoin={next => {
    history.replaceState(null, '', '/eval/' + next);
    setError('');
    setAttempt({ code: next });
  }} />;
  if (!result) return <main className="waiting" role="status"><span className="loader" />Henter evaluering…</main>;
  if (!result.open) {
    const draft = result.status === 'DRAFT';
    return (
      <Welcome reaction={draft ? 'listening' : 'goodbye'}>
        <h1>{draft ? 'Vent et øjeblik' : 'Der er lukket for svar'}</h1>
        <p><strong>{result.title}</strong> {draft ? 'er ikke åben endnu. Prøv igen, når din underviser har åbnet for svar.' : 'tager ikke længere imod besvarelser.'}</p>
        {draft && <button className="primary" onClick={() => location.reload()}>Prøv igen</button>}
        <a className="secondary" href="/eval">Brug en anden kode</a>
      </Welcome>
    );
  }
  return <SurveyForm evaluation={result} onSent={() => {
    setSent(true);
    window.scrollTo(0, 0);
  }} />;
}

createRoot(document.getElementById('eval')!).render(<><Stationery /><Header /><App /></>);
