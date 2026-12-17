// The faces only apply to known agreement scales. A number or a custom
// scale does not tell us whether the high end is positive.
const scaleMoods = new Map([
  ['meget uenig|uenig|enig|meget enig', [0, 1, 3, 4]],
  ['meget uenig|uenig|hverken enig eller uenig|enig|meget enig', [0, 1, 2, 3, 4]],
  ['meget uenig|uenig|hverken eller|enig|meget enig', [0, 1, 2, 3, 4]],
  ['uenig|hverken enig eller uenig|enig', [1, 2, 3]],
  ['uenig|hverken eller|enig', [1, 2, 3]],
]);

export function agreementScale(labels: string[]) {
  return scaleMoods.get(labels.map(label => label.toLocaleLowerCase('da-DK').trim().replace(/\s+/g, ' ')).join('|'));
}

export function Face({ mood }: { mood: number }) {
  // The same size, outline and feedback for each choice, including disagreement.
  return <svg className="rating-face" aria-hidden="true" viewBox="0 0 80 80" width="72" height="72">
    <circle cx="40" cy="41.5" r="34" className="face-shade" />
    <circle cx="40" cy="38" r="34" className="face-fill" />
    <path d="M17 25Q21 17 30 14" className="face-light" />
    <g className="expression">
      <g className="cheeks"><ellipse cx="19" cy="46" rx="6" ry="3.6"/><ellipse cx="61" cy="46" rx="6" ry="3.6"/></g>
      {mood === 4 ? <path d="M20 36q6-10 12 0m16 0q6-10 12 0" /> :
        <g className="eyes"><ellipse cx="27" cy="36" rx="3.4" ry="5"/><ellipse cx="53" cy="36" rx="3.4" ry="5"/></g>}
      {mood === 0 && <path d="M20 27q6 0 10-5m30 5q-6 0-10-5M28 56q12-14 24 0"/>}
      {mood === 1 && <path d="M30 54q10-8 20 0"/>}
      {mood === 2 && <path d="M31 51h18"/>}
      {mood === 3 && <path d="M28 47q12 15 24 0"/>}
      {mood === 4 && <>
        <path className="smile" d="M25 45q15 4 30 0c-2 19-28 19-30 0Z" />
        <path className="tongue" d="M32 55q8-5 16 0q-8 6-16 0Z"/>
      </>}
    </g>
  </svg>;
}

const paths = {
  arrow: 'M4 12h16m-7-7 7 7-7 7',
  back: 'M20 12H4m7-7-7 7 7 7',
  tick: 'm4 12 5 5L20 6',
  edit: 'M4 16 16 4q2-2 4 0t0 4L8 20l-5 1zM14 6l4 4',
  send: 'M3 4 22 12 3 20l3-8-3-8ZM6 12h9',
  list: 'M9 6h12M9 12h12M9 18h12M3 6h.5M3 12h.5M3 18h.5',
  undo: 'M3 5v6h6M3 11a9 9 0 1 1 3 8',
  book: 'M12 6C9 4 5 4 2 5v14c3-1 7-1 10 1 3-2 7-2 10-1V5c-3-1-7-1-10 1v14',
  change: 'M3 8h17l-4-4M21 16H4l4 4',
};

export function Icon({ name }: { name: keyof typeof paths }) {
  return <svg className="icon" width="20" height="20" viewBox="0 0 24 24" aria-hidden="true"><path d={paths[name]} /></svg>;
}

export function Stationery() {
  return <div className="stationery" aria-hidden="true">
    <svg className="flight" viewBox="0 0 240 230">
      <path d="M-3 222C78 191 123 119 78 115S73 202 142 83" strokeDasharray="7 9"/>
      <g className="plane">
        <path d="m103 44 105-27-49 90-16-37Z" className="plane-paper" />
        <path d="m208 17-65 53-10 20-5-29Z" className="plane-fold" />
        <path d="m133 90 14-10-4-10Z" />
      </g>
    </svg>
    <svg className="coil" viewBox="0 0 140 118">
      <path d="M12 15c87 17 47 64 29 40-20-26 71-27 56 24-8 28-43-15-1-12 17 1 26 18 31 37"/>
    </svg>
    <svg className="stars" viewBox="0 0 100 100">
      <path d="M40 11Q44 44 72 49 45 53 40 86 37 55 9 51 35 46 40 11Z" />
      <path d="M80 9q0 17 13 18-13 0-15 17-1-15-13-16Q79 25 80 9Z" />
    </svg>
  </div>;
}

export function Celebration() {
  return <div className="celebration" aria-hidden="true">
    {Array.from({ length: 20 }, (_, i) => <i key={i} style={{transform: 'rotate(' + i * 18 + 'deg)'}} />)}
  </div>;
}
