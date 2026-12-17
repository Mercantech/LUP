import type { buildPayload, EvaluationLookup } from './survey';

// Never use the authenticated LUP client or persist a code, draft or receipt.
const anonymous: RequestInit = {
  credentials: 'omit',
  cache: 'no-store',
  referrerPolicy: 'no-referrer',
  redirect: 'error',
};
const busy = 'Der er mange, der svarer lige nu. Prøv igen om lidt.';

export async function requestSurvey(code: string, signal: AbortSignal): Promise<EvaluationLookup> {
  const response = await fetch('/api/eval/' + code, { ...anonymous, signal })
    .catch(() => null);
  if (response?.status === 404) throw new Error('Vi kunne ikke finde koden. Tjek den, og prøv igen.');
  if (response?.status === 429) throw new Error(busy);
  const data = response?.ok ? await response.json().catch(() => null) : null;
  if (data?.code !== code || typeof data.open !== 'boolean') {
    throw new Error('Vi kunne ikke hente evalueringen. Tjek forbindelsen, og prøv igen.');
  }
  return data;
}

export async function submitSurvey(code: string, payload: ReturnType<typeof buildPayload>) {
  const response = await fetch(`/api/eval/${code}/responses`, {
    ...anonymous,
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  }).catch(() => null);
  if (response?.status === 413) throw new Error('Besvarelsen er for lang. Forkort din tekst, og prøv igen.');
  if (response?.status === 429) throw new Error(busy);
  if (response?.status === 404) throw new Error('Evalueringen findes ikke længere. Spørg din underviser.');
  const data = await response?.json().catch(() => null);
  if (response?.status === 400) {
    throw new Error(typeof data?.message === 'string' ? data.message : 'Kontrollér dine svar, og prøv igen.');
  }
  if (!response?.ok || !data?.id || !data.submittedAt) {
    throw new Error('Vi kunne ikke bekræfte, at svaret kom frem. Dine svar er stadig på siden.');
  }
}
