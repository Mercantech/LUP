# Regression med Kamæleonen

[Start præsentationen](https://lup.dk/slides/regression/) · [Gå til oversigten](https://lup.dk/slides/regression/oversigt) · [Åbn elevøvelsen i Colab](https://colab.research.google.com/github/Mercantech/LUP/blob/main/docs/slides/regression/boligpriser.ipynb) · [Hent notebooken](boligpriser.ipynb)

**Målet** er, at eleven kan forklare, hvad regression bruges til, læse en formel højt, beregne et bud og afgøre, om det var for højt eller for lavt. I fordybelsen skal eleven også kunne begrunde et modelvalg med resultater fra udeladte salg. Alle seks boliger er konstruerede undervisningseksempler.

## Første lektion på 45 minutter

| Tid | Slides | Aktivitet |
| --- | --- | --- |
| 5 min. | [1–4 · Hvad er regression?](https://lup.dk/slides/regression/) | Spørg, hvordan Kamæleonen kan anslå tiden til en violinreparation. Hvilke tidligere reparationer ville eleverne sammenligne med? Få dem til at skelne mellem “Hvor mange timer?” og “Er den klar i dag?”. |
| 7 min. | [5–8 · Fra salg til punkter](https://lup.dk/slides/regression/#salg) | Find boligen på 60 m² i tabellen og på grafen. Skriv et første bud på prisen for 90 m². Lad hver elev prøve den korte opgave med gennemsnittet af to salg. |
| 10 min. | [9–13 · Fra ord til regnestykke](https://lup.dk/slides/regression/#laes-formlen) | Læs formlen højt. Regn med 60 m² sammen, og lad parrene selv byde på 80 m². Hvad betyder et minus foran en fejl? Kan to forkerte bud give nul tilsammen? |
| 8 min. | [14–16 · Matematikken bag MSE](https://lup.dk/slides/regression/#mse) | Start med de to lige store fejl med modsat fortegn. Gang hver fejl med sig selv. Find først summen og derefter gennemsnittet. Lad eleverne gøre det samme med fem salg. |
| 10 min. | [17–20 · Flyt linjen](https://lup.dk/slides/regression/#proev-selv) | Én elev styrer startbeløbet, en anden tillægget pr. m². Kan I få MSE under 0,030? Se Manim-klippet, beregn buddet på 90 m², og tjek fortegnet på fejlen for 100 m². |
| 5 min. | [42 · Test](https://lup.dk/slides/regression/#test) og [51 · Afrunding](https://lup.dk/slides/regression/#slut) | Brug Oversigt til at springe frem. Sammenlign det første bud med linjens, før I viser salgsprisen. Lad eleverne forklare, hvem der bød for højt eller for lavt. |

## Regn selv undervejs

Lad eleverne åbne præsentationen på deres egen skærm. Man kan også svare i fællesskab på tavlen. Skriv et tal i **Dit svar**, og vælg **Tjek svar** eller tryk Enter. Brug **Få et tip** før **Vis løsning**. Et nyt forsøg fjerner den gamle feedback. **Nulstil** rydder kun den aktuelle opgave.

Svarene bliver stående, når eleven bruger frem og tilbage i samme åbne præsentation. De bliver ikke sendt til underviseren eller gemt ved genindlæsning. Øvelserne er frivillige og virker også i HTML-downloaden. PDF og PowerPoint viser statiske billeder.

| Opgave | Facit til læreren | Spørg videre |
| --- | --- | --- |
| [8 · Gennemsnit](https://lup.dk/slides/regression/#regn-gennemsnit) | 1,25 mio. kr. | Hvorfor kan svaret ikke være højere end den dyreste af de to boliger? |
| [11 · Prisbud](https://lup.dk/slides/regression/#regn-bud) | 1.900.000 kr. | Hvad sker der med tillægget, hvis boligen er én m² større? |
| [16 · MSE](https://lup.dk/slides/regression/#regn-mse) | 0,056 (mio. kr.)² | Prøv også 0,28. Hvilket trin mangler der? |
| [20 · Fortegn](https://lup.dk/slides/regression/#regn-fejl) | −0,22 mio. kr. | Hvorfor er fortegnet negativt? Brug ±, hvis tastaturet mangler et minus. |
| [31 · MAE](https://lup.dk/slides/regression/#regn-mae) | 140.000 kr. | Hvorfor må de to fejl ikke ophæve hinanden? |
| [41 · Validering](https://lup.dk/slides/regression/#regn-validering) | 8.601 kr. med viste tal | Er det en sikker gevinst på et nyt salg? |

## Hvilket mål skal vi vælge?

På [slide 33](https://lup.dk/slides/regression/#store-fejl) kan eleverne fordele 280.000 kr. i samlet afstand mellem to bud. Vælg **Del lige**, og flyt så skyderen helt til højre. MAE bliver på 140.000 kr., mens MSE fordobles fra 0,0196 til 0,0392 (mio. kr.)². RMSE stiger fra 140.000 til cirka 197.990 kr. Hvilken fordeling ville en kunde foretrække?

Brug [slide 35](https://lup.dk/slides/regression/#fejlmaal) til at sammenligne de to linjer på alle fem træningssalg.

| Mål | Forsøgslinje | Tilpasset linje | Hvornår er det nyttigt? |
| --- | ---: | ---: | --- |
| MAE | 200.000 kr. | 160.000 kr. | Forklar den gennemsnitlige afstand mellem bud og salgspris. |
| MSE | 0,0560 (mio. kr.)² | 0,0272 (mio. kr.)² | Sammenlign kvadrerede fejl under træning. En dobbelt så stor fejl bidrager fire gange så meget før gennemsnittet. |
| RMSE | 236.643 kr. | 164.924 kr. | Læg ekstra vægt på store fejl, og fortæl resultatet i kroner. Tag kvadratroden af MSE, før du omregner fra millioner til kroner. |
| R² | 0,853 | 0,928 | Sammenlign med altid at gætte på gennemsnittet. R² har ingen enhed. 0 svarer til det faste gennemsnitsbud, og en negativ værdi er dårligere. |

Sammenlign to modeller på samme række og samme salg. En MSE på 0,0272 er fx ikke en pris på 27.200 kr. Kvadreringen har ændret enheden.

## Læs formlen højt

**ŷ = a + b · x** læses “Vores bud er et startbeløb plus et tillæg pr. kvadratmeter gange antallet af kvadratmeter”. Peg på ét tegn ad gangen. Hatten skelner vores bud ŷ fra den faktiske pris y.

1. Find **x**. Boligen er på 60 m². Giver det mening at sætte 1.300.000 ind her? Hvilket tal er prisen?
2. Gang **b** med **x**. 60 tillæg på hver 15.000 kr. giver 900.000 kr.
3. Læg **a** til. 700.000 kr. plus 900.000 kr. giver 1.600.000 kr. Skriv også 1,60 mio. kr. på tavlen. Beløbet er det samme.
4. Skift kun arealet til 61 m². Hvilket af de to beløb ændrer sig? Det nye bud er 1.615.000 kr. Startbeløbet er stadig 700.000 kr.

**Ved minus og potenser** kan eleverne først fortælle, om de bød for højt eller for lavt. Skriv derpå e = y − ŷ. Vis, at (−0,30)² er det korte navn for (−0,30) · (−0,30). Når vi måler afstand, betyder |−0,30| blot 0,30. Kvadratet er 0,09. Lad parrene forklare forskellen.

## Fordybelse efter første lektion

| Slides | Aktivitet |
| --- | --- |
| [21–23 · Hældningen](https://lup.dk/slides/regression/#centrum) | Δ betyder her forskellen fra gennemsnittet. Σ beder os lægge sammen. Genskab den markerede række for 60 m², før I summerer kolonnerne. |
| [24–29 · Træning](https://lup.dk/slides/regression/#tabsfunktion) | Start med spørgsmålet om, hvilken vej bakken hælder. Regn det første skridt i hånden, og gæt på det næste før [animationen](https://lup.dk/slides/regression/#gradient). |
| [30–41 · Fejl og modelvalg](https://lup.dk/slides/regression/#maal) | Sammenlign afstande og kvadrater. Vælg derefter en model ud fra træningsfejlen alene. Vis valideringskolonnen. Hvem skifter mening? Hold salget på 90 m² ude af valget, også hvis klassen allerede har set prisen. |
| [43–48 · Anvendelse](https://lup.dk/slides/regression/#laekage) | Find datalækagen, og drøft ekstrapolation. Sammenlign startbeløb og tillæg med bias og vægt i et enkelt Keras-lag. |
| [49–51 · Parøvelse](https://lup.dk/slides/regression/#lab) | Del elevfilen. Efter opgaven med 120 m² skal parrene bruge den samme model med fire salg til at forudsige prisen for 90 m². Lad dem begrunde ændringen mundtligt. |

Hvis I tager forløbet i rækkefølge, så vent med at vise salget på 90 m² til efter modelvalget på slide 41.

Brug højre og venstre piletast eller PageDown og PageUp. På slide 17 og 33 justerer piletasterne den valgte skyder. Brug PageDown og PageUp for at fortsætte fra et svarfelt eller en skyder. På slide 18 og 27 starter første tryk et lydløst Manim-klip. Tryk frem under klippet for at gå til slutbilledet. Gå tilbage og frem for at se det igen. Ved reduceret bevægelse vises slutbilledet med det samme.

## Regnetjek til underviseren

* For de fem salg er gennemsnitsarealet 80 m² og gennemsnitsprisen 1,90 mio. kr. Den bedste rette linje har hældning 84 / 4.000 = 0,021 og skæring 1,90 − 0,021 · 80 = 0,22. Med 90 m² giver den 2,11 mio. kr.
* Skriv Δx = x − 80 og Δy = y − 1,90. Ved at udvide gennemsnittet af (Δy − b · Δx)² fås L(b) = 0,38 − 33,6b + 800b² = 0,0272 + 800(b − 0,021)². De 800 er kolonnens 4.000 divideret med de fem salg. Når vi differentierer kvadratet, ganger vi med 2 og sænker eksponenten fra 2 til 1. Derfor er den afledte 2 · 800 · (b − 0,021) = 1.600 · (b − 0,021). Med startværdi 0,010 og læringsrate 0,00025 bliver næste b lig 0,0144. Efter seks opdateringer er b cirka 0,02049.
* Træningsresidualerne er +0,14, −0,18, +0,10, −0,22 og +0,16 mio. kr. Det giver MAE på 160.000 kr., RMSE på ca. 164.924 kr. og R² på 0,9284.
* Vi beregner validerings-RMSE som kvadratroden af gennemsnittet af **alle fem udeladte buds kvadrerede fejl**. Gennemsnittet af fem RMSE-værdier med ét salg i hver runde ville være MAE. De tre RMSE-værdier bliver 770.552 kr. for gennemsnittet, 304.310 kr. for linjen og 312.911 kr. for andengradskurven. Grad 4 illustrerer kun interpolation på de fem træningssalg.
* Hold de 90 m² ude af modelvalget. Slutprisen er 2,30 mio. kr. Residualet på +190.000 kr. betyder, at modellen vurderede boligen for lavt. Ét testsalg kan hverken fastslå den typiske fremtidige fejl eller give en meningsfuld R².
* Uden den største bolig får vi ŷ = 0,46 + 0,017x. Den giver 2,50 mio. kr. ved 120 m² og 1,99 mio. kr. ved 90 m². Brug det sidste tal til at drøfte følsomhed. Et nyt modelvalg efter denne analyse kræver nye, urørte testdata.

## Sammenhæng med pensum

I LUP kan klassen gå videre til [Regression](https://lup.dk/notion/d519a9cc-93b7-411e-9165-522c8fdb334b) og [Opgaver til Regression](https://lup.dk/notion/3de144f7-7e7d-4d58-ba1c-d5ddb893e640). [Fagets GitHub-mappe](https://github.com/Mercantech/MachineLearning/tree/main/1.Regression) har flere opgaver, blandt andet med Auto MPG.

* scikit-learn gennemgår [mindste kvadrater, Ridge og Lasso](https://scikit-learn.org/stable/modules/linear_model.html), [regressionsmål](https://scikit-learn.org/stable/modules/model_evaluation.html#regression-metrics), [krydsvalidering](https://scikit-learn.org/stable/modules/cross_validation.html#leave-one-out-loo) og [datalækage](https://scikit-learn.org/stable/common_pitfalls.html#data-leakage).
* Google forklarer [hvordan man vælger et fejlmål](https://developers.google.com/machine-learning/crash-course/linear-regression/loss) og viser [gradient descent](https://developers.google.com/machine-learning/crash-course/linear-regression/gradient-descent). [Keras Dense](https://keras.io/api/layers/core_layers/dense/) beskriver laget fra slide 48, og [TensorFlow](https://www.tensorflow.org/tutorials/keras/regression) viser hele træningen på Auto MPG.

## Animationer

[De to Manim-scener](../../../tools/manim/scenes/regression_slides.py) henter træningsdata og formler i [den oprindelige boligcase](../../../tools/manim/scenes/lineaer_regression.py). Følg [projektets vejledning](../../../tools/manim/README.md) for opsætning. Kør fra projektroden med Docker og den eksisterende Compose-fil.

```sh
docker compose -f docker-compose.manim.yml run --rm manim manim --config_file manim.cfg -r 1600,900 scenes/regression_slides.py RegressionFit RegressionDescent
```

Brug navnene `fit` og `descent` i [sættets lokale medier](../../../api/Slides/regression/assets). Gem et WebP af det første billede som `<navn>-start.webp`, et af det sidste som `<navn>.webp` og den lydløse H.264-film som `<navn>.mp4`. Gendan eksemplerne i galleriet med `node scripts/slides.mjs thumbnails regression`, og kør `node scripts/slides.mjs check`.
