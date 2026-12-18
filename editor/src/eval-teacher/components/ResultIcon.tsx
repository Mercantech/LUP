const symbols = {
  branch: 'M6 3a2 2 0 1 1 0 4 2 2 0 1 1 0-4zm0 14a2 2 0 1 1 0 4 2 2 0 1 1 0-4zm12-14a2 2 0 1 1 0 4 2 2 0 1 1 0-4zM6 7v10m12-10c0 8-12 3-12 10',
  trash: 'M3 6h18M9 6V3h6v3m4 0-1 15H6L5 6m5 4v7m4-7v7',
  up: 'M12 20V4m-7 7 7-7 7 7',
  lower: 'M12 4v16m-7-7 7 7 7-7',
  arrow: 'M4 12h16m-7-7 7 7-7 7',
  back: 'M20 12H4m7-7-7 7 7 7',
  scale: 'm12 2.8 2.85 5.8 6.4.93-4.64 4.52 1.1 6.38L12 17.4l-5.71 3.03 1.1-6.38L2.75 9.53l6.4-.93z',
  single: 'M4 12a8 8 0 1 1 16 0 8 8 0 1 1-16 0Zm6 0a2 2 0 1 1 4 0 2 2 0 1 1-4 0Z',
  multi: 'M4 4h16v16H4zm4 8 3 3 5-6',
  binary: 'M2 7l3 3 6-7m1 10 8 8m0-8-8 8',
  save: 'M4 3h12l5 5v13H3V3zm3 18v-8h10v8M8 3v5h7V3',
  plus: 'M12 5v14M5 12h14',
  close: 'M5 5l14 14M5 19 19 5',
  search: 'M18 10.5A7.5 7.5 0 1 1 3 10.5a7.5 7.5 0 0 1 15 0Zm-2 5.5 5 5',
  sort: 'M7 3v18l-4-4m4 4 4-4M14 4h7m-7 5h5m-5 5h3',
  sheets: 'M8 3h12v14H8zM4 7v14h12',
  link: 'M10 14a5 5 0 0 0 7 0l3-3a5 5 0 0 0-7-7l-2 2m3 4a5 5 0 0 0-7 0l-3 3a5 5 0 0 0 7 7l2-2',
  check: 'm4 12 5 5L20 6',
  chart: 'M4 20V10h3v10zm6.5 0V4h3v16zm6.5 0v-7h3v7z',
  edit: 'M4 20l5-1L21 7l-4-4L5 15zM14 6l4 4',
  eye: 'M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12Zm13 0a3 3 0 1 1-6 0 3 3 0 1 1 6 0Z',
  overview: 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z',
  list: 'M9 5h12M9 12h12M9 19h12M3 5h1M3 12h1M3 19h1',
  text: 'M5 4h14a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2h-8l-6 4v-4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2ZM7 9h10M7 13h6',
  responses: 'M6 4h12a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2Zm3 0V2h6v2M8 13l3 3 5-6',
  spark: 'M10 4c1 6 2 7 8 8-6 1-7 2-8 9-1-7-2-8-8-9 6-1 7-2 8-8Zm9-3v6m-3-3h6',
  refresh: 'M20 6v5h-5M4 18v-5h5m11-2a8 8 0 0 0-14-4M4 13a8 8 0 0 0 14 4',
  present: 'M3 3h18v13H3zM12 16v5m-4 0h8M9 7l5 2.5L9 12Z',
  qr: 'M3 3h6v6H3zM15 3h6v6h-6zM3 15h6v6H3zM15 15h2v3h4m-6 3h2m4-6v-1',
  down: 'm6 9 6 6 6-6',
  next: 'm9 6 6 6-6 6',
};

export function ResultIcon({ name }: { name: keyof typeof symbols }) {
  return <svg className="r-icon" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor"
    strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={symbols[name]} /></svg>;
}
