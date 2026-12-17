import { useCallback, useEffect, useState } from 'react';
import { Link, useWorkspace } from '../workspace';
import { Evaluation } from '../lib/api';
import { evaluationShareUrl } from '../lib/shareUrl';
import { ShareQr } from '../components/ShareQr';

export default function PresentPage({ id }: { id: string }) {
  const { api } = useWorkspace();

  const [evaluation, setEvaluation] = useState<Evaluation | null>(null);
  const [copied, setCopied] = useState(false);
  const [error, setError] = useState('');

  const shareUrl = evaluationShareUrl(evaluation?.code);

  const refresh = useCallback(async () => {
    try {
      const data = await api.getEvaluation(id);
      setEvaluation(data);
      setError('');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Kunne ikke hente');
    }
  }, [id, api]);

  useEffect(() => {
    void refresh();
    const timer = window.setInterval(() => {
      void refresh();
    }, 2500);
    return () => window.clearInterval(timer);
  }, [refresh]);

  async function copyLink() {
    if (!shareUrl) return;
    try { await navigator.clipboard.writeText(shareUrl); }
    catch { setError('Markér linket, og kopiér det manuelt.'); return; }
    setCopied(true);
    window.setTimeout(() => setCopied(false), 1500);
  }

  if (!evaluation && !error) {
    return (
      <div className="present-shell">
        <p className="muted">Henter…</p>
      </div>
    );
  }

  if (!evaluation) {
    return (
      <div className="present-shell">
        <div className="error">{error}</div>
        <Link href={`/evaluations/${id}`}>Tilbage</Link>
      </div>
    );
  }

  const count = evaluation._count?.responses ?? 0;

  return (
    <div className="present-shell">
      <div className="present-top">
        <div>
          <div className="present-kicker">LUP · Evalueringer</div>
          <h1>{evaluation.title}</h1>
          <p>{evaluation.classLabel}</p>
        </div>
        <Link href={`/evaluations/${id}`} className="btn ghost">
          Luk skærm
        </Link>
      </div>

      <div className="present-stage">
        {shareUrl ? (
          <ShareQr url={shareUrl} code={evaluation.code} size={420} />
        ) : null}

        {error && <p className="error" role="alert">{error}</p>}
        {evaluation.status !== 'OPEN' && <p className="info">Der er lukket for svar.</p>}
        <p>Indtast koden på <strong>lup.dk/eval</strong></p>
        <div className="present-code">{evaluation.code}</div>

        <button
          type="button"
          className={`present-link ${copied ? 'copied' : ''}`}
          onClick={copyLink}
          title="Klik for at kopiere"
        >
          {copied ? 'Kopieret' : shareUrl}
        </button>

        <div className="present-counter" aria-live="polite">
          <span className="present-counter-number">{count}</span>
          <span className="present-counter-label">
            svar
          </span>
        </div>
      </div>
    </div>
  );
}
