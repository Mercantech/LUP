# Underviservejledning til Reinforcement Learning med Kamæleonen

[Start præsentationen](https://lup.dk/slides/reinforcement-learning/) · [Kapitelmenu](https://lup.dk/slides/reinforcement-learning/#kapitler) · [OpenAIs video](https://www.youtube.com/watch?v=kopoLzvh5jY) · [Øvelser i Colab](https://colab.research.google.com/github/Mercantech/LUP/blob/main/docs/slides/reinforcement-learning/reinforcement_learning.ipynb) · [Facit og lokal opsætning](README.md)

**Spørgsmålet til klassen er, hvorfor en agent vil gøre noget, der koster point lige nu.** Vi begynder med to hold i en gemmeleg. Eleverne afprøver derefter de samme idéer i et lille drivhus, hvor hvert valg kan regnes efter. Til sidst vender vi tilbage til to hold, der hele tiden ændrer strategi.

Eleven skal kunne forklare en overgang fra én tilstand til den næste, regne én Q-opdatering ud, skelne mellem træning og evaluering og finde et eksempel på en belønning, som giver uønsket adfærd.

## Inden timen

- Åbn videoen i en separat fane. Brug de to stop i planen nedenfor. Holdene i OpenAIs film og den enkle model i drivhuset bruger forskellige metoder.
- Del [notebooken](reinforcement_learning.ipynb) med eleverne. Den indeholder alle data, ni opgaver og fire figurer. Eleverne kan bruge en kopi i Colab eller åbne filen i Jupyter. Ingen GPU er nødvendig.
- Vis præsentationen i fuldskærm. Højrepil eller Page Down går frem. Tryk under en animation for at gøre den færdig. Venstrepil går tilbage. De små tal øverst vælger et bestemt trin.
- På slide 8 styrer W, A, S og D agenten. Piletasterne bruges stadig til præsentationen. Hvis en skyder har fokus, ændres dens værdi med piletasterne. Brug Page Down for at fortsætte.
- Præsentationen kan hentes som HTML fra LUP. Også uden internet virker drivhuset, træningen og de seks animerede strategier. Film og Colab kræver internet. QR-koder og markerbare adresser står på slide 2, 32 og 43.

## Tre lektioner på 45 minutter

| Tid | Slides og aktivitet | Hold pause ved |
|---|---|---|
| 0–8 | [1–4 · Filmens første problem](https://lup.dk/slides/reinforcement-learning/#video) | Stop ved det første skjul af kasser. Hvilke handlinger kan I se? Hvad tror I, holdene får point for? Skriv forslagene ned. |
| 8–17 | [5–7 · Hvem gør hvad?](https://lup.dk/slides/reinforcement-learning/#facit) | Fordel rollerne mellem to elever. Agenten må vælge en retning. Miljøet svarer med næste felt, point og om turen er slut. |
| 17–31 | [8–14 · Bær eller vand?](https://lup.dk/slides/reinforcement-learning/#drivhus) | Spil først en tur til bær. Slå derefter to point. Lad klassen forudsige, hvornår en lavere gamma vil ændre det bedste valg. |
| 31–45 | [15–18 · Hvad er en strategi?](https://lup.dk/slides/reinforcement-learning/#politik) | Drej pilene, og prøv både en løkke og en løsning. Ved 20 % udforskning skal alle skrive sandsynligheden for op ned før første trækserie. |
| 45–60 | [19–24 · Ét skridt i Q-learning](https://lup.dk/slides/reinforcement-learning/#q-tabel) | Regn på op fra 11. Spørg derefter, hvad vi skal gøre anderledes fra 10. Lad en elev skrive sit tal på slide 23. |
| 60–74 | [25–31 · En agent på egen hånd](https://lup.dk/slides/reinforcement-learning/#boelge) | Træk skyderen til 12 og derefter 13 ture. Gentag i træningsforsøget med 500 selvvalgte ture ved 20 % og 80 % udforskning. |
| 74–90 | [32–39 · Fra tavle til Python](https://lup.dk/slides/reinforcement-learning/#python) | Åbn notebooken, og lad par løse opgave 1–5. Stop før en opdatering. Hvad er gammelt, hvad er nyt, og hvad må vi først overskrive bagefter? |
| 90–102 | [40–42 · Kan vi stole på pointene?](https://lup.dk/slides/reinforcement-learning/#bonus) | Ændr bonus til 3. Hvorfor bliver den dårlige strategi attraktiv? Prøv tankeeksperimentet med en låst låge. |
| 102–120 | [43–49 · To hold lærer samtidig](https://lup.dk/slides/reinforcement-learning/#gensyn) | Se resten af filmen med stop ved rampen. Lad klassen flytte skærmen, afprøve et modtræk og skelne mellem holdets mål og midler. |
| 120–135 | [50–53 · Gæt før I træner](https://lup.dk/slides/reinforcement-learning/#forsog) | Lad par afgøre fem træningsforsøg. Lad den ene forsvare sit valg med tal, mens den anden foreslår en kontrol. Afslut med spørgsmålet om kassen. |

**Ved 90 minutter** kan I gå direkte fra slide 10 til 12, fra 18 til 20, fra 27 til 32 og fra 36 til 43. Brug slide 45, 46, 51 og 53 til sidst. Gem de ni kodeøvelser til selvstændigt arbejde.

**Ved to dobbeltlektioner** bruges de ekstra 45 minutter på notebookens opgave 6–9, afprøvning af flere tilfældige starttal og en kort demonstration fra hvert par.

## Facit til tavleforsøgene

### Drivhuset

| 0 · Bær +2 | 1 | 2 | 3 |
|---|---|---|---|
| 4 · Start | 5 · Sten | 6 · Hul −6 | 7 · Vand +10 |
| 8 | 9 | 10 | 11 |

Alle forsøg koster ét point, medmindre de lander på et slutfelt. Et slutfelt giver kun sin egen værdi. Et blokeret forsøg tæller som ét skridt. Den korteste vej til vandet er 4 → 8 → 9 → 10 → 11 → 7. Eleven vælger ned, højre, højre, højre og op. Med handlingerne i Python bliver det `[2, 1, 1, 1, 0]`.

- Bær giver 2 med det samme. Vandruten giver −1 − 1 − 1 − 1 + 10 = 6.
- Ved gamma 0,9 er afkastet −1 − 0,9 − 0,81 − 0,729 + 10 × 0,6561 = 3,122. Det sidste trin har fire forudgående trin. Derfor bruges fjerde potens.
- Ved gamma 0,84 giver vandruten cirka 1,840 og ved 0,85 cirka 2,033. Begge tal kan sammenlignes med de to point for bær.
- På slide 15 kan du lave en løkke ved at dreje pil 4 ned og beholde pil 8 opad. Vand kræver ned fra 4, højre fra 8, 9 og 10 og op fra 11.
- Felterne 1, 2 og 3 kan kun nås fra start gennem et slutfelt. Derfor har vi ingen træningserfaring derfra.

### Tre forsøg, som skal holdes adskilt

1. **Guidet erfaring på slide 25.** Agenten følger den samme gode rute i gangretningen hver gang. I en tom tabel retter den først ned fra 4 til −0,5. Den ved endnu ikke, hvad der ligger længere fremme. Efter 13 ture er skønnet højere end 2. De uprøvede handlinger beholder nul.
2. **Selvstændig træning på slide 27.** Agenten vælger selv. Skift af epsilon nulstiller tabellen. Flere tryk på +500 fortsætter træningen, så nulstil før en ny sammenligning. Vis bedste rute evaluerer den aktuelle tabel med faste valg.
3. **Notebooken på slide 39.** Vi bruger NumPy, starttal 42 og 30.000 ture. Med epsilon 0,2 findes vandet til sidst. Den bedste teststrategi går direkte til vandet. Browseren og NumPy bruger forskellige generatorer af tilfældige tal, så deres enkelte ture skal ikke være ens.

### Svar til parforsøget på slide 51

Hver række er en ny browsertræning med starttal 7, alfa 0,5, gamma 0,9 og 500 ture. Vælg først jeres bud. Den tredje kolonne på tavlen viser antal træningsture, der nåede vandet. Sidste kolonne er en test uden udforskning.

| Udforskning | Ture til vand | Testmål | Testpoint |
|---|---:|---|---:|
| 0 % | 0 | Bær | 2 |
| 20 % | 0 | Bær | 2 |
| 60 % | 91 | Vand | 6 |
| 80 % | 144 | Vand | 6 |
| 100 % | 44 | Vand | 6 |

Ved 100 % vælges alle træningshandlinger tilfældigt. Q-learning kan stadig lære af disse overgange, fordi den bruger det bedste næste skøn i opdateringen. Testen bruger det lærte valg. På slide 29 er antallet af testsejre med vand henholdsvis 0, 5, 8 og 8 ud af 8 ved 20, 60, 80 og 100 %. Det er resultater fra dette lille kort og disse starttal.

### Tre ting elever ofte blander sammen

- **Gamma og alfa.** Gamma afgør, hvor meget fremtidige belønninger tæller. Alfa afgør, hvor stor en del af en rettelse vi foretager nu.
- **Mål og nyt skøn.** Ved 10 → 11 med bedste næste værdi 5 bliver målet 3,5. Med gammelt skøn 0 og alfa 0,5 bliver den opdaterede værdi 1,75. Ved 11 → 7 er turen slut, så målet er 10.
- **Tid og terminal.** På trin 30 stopper vi forsøget udefra. Er sidste felt stadig åbent, bruger vi dets bedste værdi i målet. Lander vi på et slutfelt, bruger vi kun slutbelønningen.

## Filmens andet stop

Sæt [Multi-Agent Hide and Seek](https://www.youtube.com/watch?v=kopoLzvh5jY) på pause ved den første rampe, og lad halvdelen af klassen tænke som de blå. Spørg resten, hvad en rød agent kunne gøre, hvis rampen blev låst et andet sted. Se derefter filmen færdig.

Gå til [seks animerede faser](https://lup.dk/slides/reinforcement-learning/#gemmeleg). Først kommer jagten, så fortet, rampen, den låste rampe, kassesurfing og endelig sikring af kasserne. Bed eleverne beskrive forskellen mellem en ny handling i én runde og en ny strategi, der opstår over mange træningsrunder.

Under forberedelsen er holdbelønningen nul. Under jagten får blå +1, når alle blå er skjult, og −1, når mindst én blå ses. Rød får modsat fortegn. Den forenklede tegning viser synlighed. I originalforsøget var der også en straf for at bevæge sig for langt uden for banen. Modellen brugte self-play og PPO. Vores Q-tabel forklarer principperne i et mindre miljø.

**Sidste spørgsmål** kan besvares med fx “Kassen giver ingen point i sig selv. Ved at flytte den nu kan blå undgå at blive set i de næste mange trin. Hvis rød lærer at bruge en rampe, må blå måske finde en anden strategi.”

## Læs videre

- [OpenAIs beskrivelse af gemmelegen](https://openai.com/index/emergent-tool-use/) viser opsætningen, belønningerne og eksempler på nye strategier. [Forskningsartiklen](https://arxiv.org/abs/1909.07528) uddyber især faserne og brugen af redskaber.
- [OpenAI Spinning Up](https://spinningup.openai.com/en/latest/spinningup/rl_intro.html) gennemgår tilstande, observationer, politikker og diskonteret afkast.
- [Watkins og Dayan om Q-learning](https://www.gatsby.ucl.ac.uk/~dayan/papers/wd92.html) giver den faglige baggrund. En fast læringsrate og et begrænset antal forsøg giver ingen generel garanti for at finde den bedste strategi.
- [Gymnasium om tidsgrænser](https://gymnasium.farama.org/tutorials/gymnasium_basics/handling_time_limits/) viser, hvordan en afbrydelse udefra adskiller sig fra en sluttilstand.
