export function evaluationShareUrl(code?: string): string {
  const local = ['localhost', '127.0.0.1', '[::1]'].includes(window.location.hostname);
  const base = local ? window.location.origin : 'https://lup.dk';
  return code ? new URL('/eval/' + encodeURIComponent(code), base).href : '';
}
