import { useId, useRef, useState } from 'react';
import type { ReactNode } from 'react';

type Mood = 'thinking' | 'ready' | 'hint' | 'correct' | 'retry' | 'complete';
export type CharacterHostPresentation = {
  slug: string; name: string; profilePath: string; portrait?: string | null;
} & Partial<Record<Mood, string | null>>;

export type Mission = {
  id: string;
  title: string;
  meta: ReactNode;
  host?: CharacterHostPresentation;
  intro?: string;
};

const icons = {
  hint: 'M9 17c0-4-4-4-4-9a7 7 0 0 1 14 0c0 5-4 5-4 9z M10 21h4 M12 13V9m-2-1 2 2 2-2',
  remove: 'M5 5a10 10 0 1 0 14 14A10 10 0 0 0 5 5 M8 12h8',
  restore: 'M4 10a8 8 0 1 1 2 8 M4 4v6h6',
  arrow: 'M4 12h16m-6-6 6 6-6 6',
  check: 'm4 12 5 5 11-11',
  star: 'm12 2 3 6.4 7 1-5 5 1.2 7-6.2-3.3-6.2 3.3 1.2-7-5-5 7-1z',
  expand: 'M4 10V4h6 M14 4h6v6 M4 14v6h6 M14 20h6v-6',
  close: 'M5 5l14 14 M5 19 19 5',
  map: 'M3 5l6-3 6 3 6-3v17l-6 3-6-3-6 3z M9 2v17 M15 5v17',
};

export function MissionIcon({ name }: { name: keyof typeof icons }) {
  return <svg className="kc-icon" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor"
    strokeLinecap="round" strokeLinejoin="round" strokeWidth="2" aria-hidden="true">
    <path d={icons[name]} />
  </svg>;
}

function Summit() {
  return <svg className="kc-summit" viewBox="0 0 960 150" preserveAspectRatio="none" aria-hidden="true">
    <path className="kc-ridge-far" d="M0 130 127 92 182 111 314 66 367 89 472 35 538 72 605 42 752 96 872 38 960 83V150H0Z" />
    <path className="kc-ridge" d="M0 137 160 114 218 124 330 88 365 103 450 56 518 97 559 82 661 122 774 75 811 89 885 54 960 100V150H0Z" />
    <path className="kc-snow" d="m402 83 48-27 47 28-24-8-4 6-18-16-19 18-3-8z M735 91l39-16 37 14-29-3-10-5-14 9 2-6z M838 76l47-22 44 27-32-10 2 7-16-16-21 17 2-7z" />
    <path className="kc-hill" d="M0 150v-15q165-21 250-4 133-50 237-5 91-25 164-12 153 26 309-8v44Z" />
  </svg>;
}

const iglooLines = [
  '99 °C under isen? NOOT NOOT! Hjælp mig hjem til målingerne.',
  'Målebogen er blevet lang. Kan vi nøjes med et enkelt tal?',
  'Er det mon sket før? Lad os undersøge mønstret i filen.',
  'Lea står udenfor. Hvorfor kan hun ikke læse min målebog?',
  'Ups, nu er måleren gået i stå. Hvad fortæller loggen os?',
  'Sidste skridt! Hvordan ved vi, at måleren virker igen?',
];

function hostLine(mood: Mood, intro: string, index: number, done: number, count: number, knud: boolean) {
  switch (mood) {
    case 'complete': return (knud ? 'NOOT NOOT! ' : '') + 'Du er i mål! Nu kan du gennemgå dine svar i dit eget tempo.';
    case 'correct': return knud ? 'NOOT NOOT! Den sad lige i skabet!' : 'Præcis! Se hvorfor svaret er rigtigt.';
    case 'retry': return 'Det kan du øve igen, når du har afleveret.';
    case 'ready': return 'Klar til at tjekke? Du kan stadig ændre dit svar.';
    case 'hint': return 'Jeg har lagt et spor under spørgsmålet.';
    default:
      if (!count) return intro;
      if (knud && count === iglooLines.length) return iglooLines[index];
      if (!index) return intro;
      if (done === count - 1) return 'Ét spørgsmål tilbage! Tag dig tid til det sidste svar.';
      if (done && done * 2 === count) return 'Halvvejs! Hvilket ord i spørgsmålet er vigtigst for dit svar?';
      return done ? 'Prøv at forklare dit valg med dine egne ord.' : 'Du kan altid hoppe tilbage på ruten.'
  }
}

export function MissionHeader({ mission, mood, index = 0, done = 0, count = 0, children }: {
  mission: Mission; mood: Mood; index?: number; done?: number; count?: number; children?: ReactNode;
}) {
  const { host, title, id, meta, intro } = mission;
  const portrait = host?.[mood] || host?.portrait;
  return <header className="kc-sky" data-host={host?.slug}>
    <Summit />
    <div className="kc-title">
      <h2 id={id}>{title}</h2>
      {meta}
      {children}
    </div>
    {host && <aside className="kc-companion" aria-label="Quizvært">
      <div className="kc-speech">
        <a href={host.profilePath}>Vært: {host.name}</a>
        <p>{hostLine(mood, intro ?? '', index, done, count, host.slug === 'knud')}</p>
      </div>
      {portrait && <div className="kc-sticker">
        <img key={portrait} src={portrait} alt="" data-mood={mood} width="160" height="160" />
      </div>}
    </aside>}
  </header>;
}

// Only visited, checked questions contribute. Switching between questions never awards extra stars.
export function MissionScore({ correct }: { correct: number }) {
  return <span className="kc-score" title="Du får én stjerne for hvert rigtigt svar" aria-live="polite">
    <MissionIcon name="star" /><span key={correct}>{correct} {correct === 1 ? 'rigtigt' : 'rigtige'}</span>
  </span>;
}

export function MissionScene({ host, complete }: { host: CharacterHostPresentation; complete: boolean }) {
  const [outside, setOutside] = useState(false);
  const dialog = useRef<HTMLDialogElement>(null);
  const heading = useId();
  const view = (inside: boolean) => '/images/characters/' + host.slug + '/home/' + (inside ? 'inside' : 'outside') + '.webp';
  const place = host.slug === 'knud' ? 'Knuds iglo' : 'Hos ' + host.name;
  return <>
    <button className="kc-scene" type="button" aria-haspopup="dialog"
      onClick={() => { setOutside(!complete); dialog.current?.showModal(); }}>
      <img src={view(complete)} width="768" height="512" alt="" />
      <span><MissionIcon name="expand" />{complete ? 'Kig indenfor' : place}</span>
    </button>
    <dialog className="kc-picture" aria-labelledby={heading} ref={dialog} onClick={event => {
      if (event.target === event.currentTarget) dialog.current?.close();
    }}>
      <div>
        <header><h3 id={heading}>{place}</h3>
          <button type="button" aria-label="Luk billedet" onClick={() => dialog.current?.close()}><MissionIcon name="close" /></button>
        </header>
        <img width="768" height="512" src={view(complete && !outside)}
          alt={complete && !outside ? 'Indenfor hos ' + host.name : host.name + ' foran sit hjem'} />
        {complete ? <button className="secondary" type="button" onClick={() => setOutside(value => !value)}>
          {outside ? 'Kig indenfor' : 'Se huset udefra'}
        </button> : <p>Tjek alle dine svar, så kan du også kigge indenfor.</p>}
      </div>
    </dialog>
  </>;
}
