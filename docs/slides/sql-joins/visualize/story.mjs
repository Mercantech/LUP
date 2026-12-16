export const steps = [
  ["Nøgler", "Hvilke rækker hører sammen?", "inner",
    "Kunden står til venstre i customers, ordren til højre i orders. ON sammenligner kundens id med ordrens customer_id. Hver streg viser et par, hvor de to værdier er ens."],
  ["INNER", "Hvorfor gentages Anna?", "inner",
    "INNER JOIN giver én række for hvert match. I startdata har Anna ordre 10 og 12, og Bo har ordre 11. Det giver tre rækker, selv om kun to kunder har bestilt."],
  ["LEFT", "Kunder uden ordrer", "left",
    "LEFT JOIN beholder alle kunder. I startdata får Clara derfor en række med NULL i ordre. LEFT OUTER JOIN er den lange skrivemåde for samme valg."],
  ["RIGHT", "Ordrer uden en kunde", "right",
    "RIGHT JOIN beholder alle ordrer. I startdata er customer_id på ordre 13 NULL. Sammenligningen er ukendt, så ordren får NULL i feltet kunde."],
  ["FULL", "Hvad sker der med begge sider?", "full",
    "FULL OUTER JOIN beholder også rækker uden match fra begge tabeller. Med startdata får du tre par, Clara uden ordre og ordre 13 uden kunde. Det giver fem rækker."],
  ["Prøv selv", "Kan du samle de to løse ender?", "full",
    "Brug FULL til at finde både kunden uden ordrer og ordren uden kunde. Hvordan kan du forbinde dem?"]
].map(([tab,title,variant,narration], step) => ({
  step, tab, title, narration, variant,
  focus: null, reveal: null, accents: {}, callouts: [], camera: {preset:"overview", zoom:1},
  sim: {owner:0}
}));

steps[5].tryOut = {
  prompt: "Få fire par og ingen NULL-felter med FULL JOIN. Vælg en kunde til ordre 13.",
  checkSrc: "(s) => s.kind === 'full' && s.owner === 3 && s.pairs === 4 && s.missing === 0",
  successText: "Korrekt! Clara og ordre 13 danner ét par. Fem rækker bliver til fire, og ingen felter mangler."
};
