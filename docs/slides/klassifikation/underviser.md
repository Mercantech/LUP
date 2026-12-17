# Underviserens guide til Klassifikation med Kamæleonen

[Start i LUP](https://lup.dk/slides/klassifikation/) · [Vælg kapitel](https://lup.dk/slides/klassifikation/#kapitler) · [Elevvejledning og facit](README.md) · [Python-notebook](klassifikation.ipynb)

**Målet er, at eleven kan forklare et gæt, finde modellens fejl og begrunde, hvilke fejl det er vigtigst at undgå.** Klassen kan begynde uden kendskab til Machine Learning. En brøk, et koordinatsystem og en sammenligning af to tal er nok til tavleøvelserne.

## Inden timen

- Del notebooken med eleverne, hvis de skal kode med. Den kan uploades i Google Colab eller åbnes i Jupyter. Alle 28 fiktive blomster er i filen. Eleverne skal hverken hente billeder eller installere TensorFlow til øvelserne.
- Vis præsentationen i fuldskærm. Gå frem med højrepil eller Page Down. Under en animation afslutter første tryk bevægelsen. Tryk igen for næste trin. Venstrepil går tilbage. De små tal øverst vælger et bestemt trin.
- Lad eleverne skrive deres bud ned **før** hvert nyt trin. Skift mellem en elev, der styrer musen, og en anden, der skal forklare ændringen. Brug Nulstil eller Tilbage til A, når næste par overtager.
- En offlineudgave af præsentationen kan åbnes som en HTML-fil i en browser. Den indeholder alle tavleforsøg. Python-koden køres i den separate notebook.

## Forslag til 90 minutter

| Tid | Slides | Aktivitet |
|---|---|---|
| 0–10 min. | [1–4](https://lup.dk/slides/klassifikation/) | Lad hele klassen stemme om bladets bakke. Bed dem foreslå en opgave med et tal som svar og en med en klasse som svar. Spørg, om et trøjenummer er en måling. |
| 10–20 min. | [5–8](https://lup.dk/slides/klassifikation/#maaling) | Tegn to kolonner til målene og en til facit. Dæk facit til. Hvorfor er et filnavn, der afslører arten, en dårlig egenskab? Sæt 12, 10 og 6 mærker på tavlen. Lad eleverne begrunde opdelingen. |
| 20–35 min. | [9–14](https://lup.dk/slides/klassifikation/#punkt) | Tegn blomst nr. 5. Find de nærmeste naboer til A. Lad eleverne ændre k på slide 12. Klik på **Vis grænse**, og find et sted, hvor modellen skifter mening. |
| 35–45 min. | [15–20](https://lup.dk/slides/klassifikation/#python) | Kør notebooken frem til de ti scorer. Stop før gættene. Hvem får en tulipanetiket ved 0,5? Lad et par forklare, hvor 0,6 kommer fra for A. |
| 45–60 min. | [21–27](https://lup.dk/slides/klassifikation/#matrix) | Fordel kortene i matricen. Bed eleverne pege på nævneren, før de regner en procent. Skift fra “blandt modellens ja-svar” til “blandt alle rigtige tulipaner”. |
| 60–73 min. | [28–33](https://lup.dk/slides/klassifikation/#taerskel) | Sammenlign 0,4, 0,5 og 0,8. Vælg først efter antal rigtige svar og derefter efter prisen. Tryk **Byt priserne** på sidste trin af slide 29. Vend tilbage til drivhusets pris, lås valget i Python, og se først nu testresultatet. |
| 73–83 min. | [34–37](https://lup.dk/slides/klassifikation/#overfoer) | Oversæt en falsk alarm til en ægte mail, der havner i spam. Gå videre til fem blomsterarter. Vælg et felt på kanten af pixelblomsten og ét i et ensartet område. Regn summen ud, før resultatet vises. |
| 83–90 min. | [38–40](https://lup.dk/slides/klassifikation/#byg) | Saml koden i fællesskab. Lad eleverne parvis ændre k, mens tærsklen er fast. Afslut med, at hver elev begrunder ét valg over for en kunde. |

**Har I 60 minutter?** Brug slide 2, 4–10, 12, 15–19, 21–29 og 33. Gå direkte til slide 40. Gem billedøvelsen og paropgaven til næste gang. Hvis Python er nyt, kan du styre notebooken på tavlen og lade eleverne koncentrere sig om de markerede linjer.

## Fire steder at stoppe op

### 1. Hvorfor skifter A klasse?

A er 25 × 9 mm. De fem nærmeste træningsblomster er nr. 6, 5, 8, 9 og 7. De første to er margueritter, de sidste tre er tulipaner. Ved k = 3 er svaret marguerit. Ved k = 5 er det tulipan. Ved ens afstand bruger tavlen laveste træningsnummer først. Biblioteker kan afgøre en ligestand forskelligt.

Spørg, hvad der sker, når længden falder én millimeter. Ved 24 × 9 mm får en marguerit plads blandt de fem i stedet for en tulipan. Vis, at beslutningsgrænsen på kortet bruger almindeligt flertal. Den senere tærskeløvelse tager udgangspunkt i de oprindelige ti målepar ved k = 5.

### 2. Hvor mange tulipaner fandt vi?

Ved tærskel 0,5 er A, B, E og H fundne tulipaner. D er overset. F og J er falske alarmer. C, G og I er rigtige nej-svar. **Precision** spørger til de seks tulipanetiketter. **Recall** spørger til de fem virkelige tulipaner. De to brøker har samme tæller, henholdsvis 4/6 og 4/5.

På slide 27 ved 0,8 skal eleverne skrive **40**. Kun to af fem tulipaner blev fundet. Begge gæt er korrekte, så precision er 100 %. Spørg, om kunden vil have så få forkerte leverancer som muligt eller helst vil finde alle tulipaner.

### 3. Hvad ville du vælge, hvis begge fejl kostede det samme?

Alle tre forslag giver 70 % accuracy på valideringsdata. Ved ens priser står de lige. Med en pris på 4 for en overset tulipan og 1 for en falsk alarm koster de henholdsvis 3, 6 og 12 point. Med omvendte priser bliver det 12, 9 og 3. Lad eleven pege på de blomster, der skifter svar, når reglen ændres fra 0,5 til 0,4. Det er D og I.

Lås k = 5 og tærskel 0,4 med drivhusets priser. Sluttesten giver fem rigtige af seks og én falsk alarm. Et enkelt eksempel ændrer accuracy med 16,7 procentpoint. Ingen kan udlede en pålidelig træfsikkerhed for rigtige blomster af dette lille øvesæt. Testens facit er tilgængeligt i notebookens kildekode. Aftal, at eleverne venter med at åbne cellen.

### 4. Hvad bliver der af de to mål, når vi bruger billeder?

Nu har vi mange tal pr. billede. På slide 36 vælger vi selv et filter. Hvert felt til højre tæller positivt, hvert felt til venstre negativt, og midten tæller nul. Modsatrettede kanter kan derfor give summer med modsat fortegn. En sum på nul kan også skyldes, at bidragene udligner hinanden.

I et neuralt netværk kan træningen lære filtrenes vægte. Keras-koden på slide 37 viser en mulig opbygning. Sidste lag giver fem rå scorer. De fem procenter på slide 35 er et selvstændigt regneeksempel. Der er ingen trænet billedmodel i materialet.

## Afslutning

Bed hver elev udfylde sætningen “Jeg vælger ___, fordi ___ er den dyreste fejl. I matricen kan jeg se det ved ___.” Et godt svar nævner den positive klasse, en konkret konsekvens af en fejl og et tal fra valideringsdata.

## Faglig baggrund

- [scikit-learn om nærmeste naboer](https://scikit-learn.org/stable/modules/neighbors.html) forklarer afstande, flertal og valg af k. [KNeighborsClassifier](https://scikit-learn.org/stable/modules/generated/sklearn.neighbors.KNeighborsClassifier.html) beskriver metoderne og klassernes rækkefølge.
- [Google Machine Learning Crash Course om målene i matricen](https://developers.google.com/machine-learning/crash-course/classification/accuracy-precision-recall) gennemgår nævnere, skæve klasser og nul i nævneren.
- [scikit-learn om beslutningstærskler](https://scikit-learn.org/stable/modules/classification_threshold.html) uddyber forskellen mellem en score og et valg af klasse.
- [TensorFlows blomsteropgave](https://www.tensorflow.org/tutorials/images/classification) fører videre til billeddata, fem klasser og træning af et billednetværk.
