# Regression med Kamæleonen

[Start præsentationen](https://lup.dk/slides/regression/) · [Gå til oversigten](https://lup.dk/slides/regression/oversigt) · [Åbn elevøvelsen i Colab](https://colab.research.google.com/github/Mercantech/LUP/blob/main/docs/slides/regression/boligpriser.ipynb) · [Hent notebooken](boligpriser.ipynb)

**Målet** er, at eleven kan forklare, hvad regression bruges til, læse en formel højt, beregne et bud og afgøre, om det var for højt eller for lavt. I fordybelsen skal eleven også kunne begrunde et modelvalg med resultater fra udeladte salg. Alle seks boliger er konstruerede undervisningseksempler.

## Første lektion på 45 minutter

| Tid | Slides | Aktivitet |
| --- | --- | --- |
| 5 min. | [1–4 · Hvad er regression?](https://lup.dk/slides/regression/) | Spørg, hvordan Kamæleonen kan anslå tiden til en violinreparation. Hvilke tidligere reparationer ville eleverne sammenligne med? Få dem til at skelne mellem “Hvor mange timer?” og “Er den klar i dag?”. |
| 8 min. | [5–7 · Fra salg til punkter](https://lup.dk/slides/regression/#salg) | Find boligen på 60 m² i tabellen og på grafen. Skriv et bud på prisen for 90 m². Lad klassen regne gennemsnittet af de fem kendte priser med en lommeregner. |
| 12 min. | [8–12 · Fra ord til regnestykke](https://lup.dk/slides/regression/#laes-formlen) | Læs formlen højt sammen. Lad makkerpar regne hver sin del i kroner inden næste klik. Vis, at et bud på 1.600.000 kr. ved et salg på 1.300.000 kr. giver en fejl på −300.000 kr. Spørg, hvad der sker, når to lige store fejl har modsat fortegn. |
| 12 min. | [13–15 · Prøv selv](https://lup.dk/slides/regression/#proev-selv) | Én elev styrer startbeløbet, en anden tillægget pr. m². Hold øje med buddet på 80 m². Kan I få MSE under 0,030? Se Manim-klippet, og beregn derefter et nyt bud på 90 m². |
| 8 min. | [33 · Test](https://lup.dk/slides/regression/#test) og [42 · Afrunding](https://lup.dk/slides/regression/#slut) | Brug Oversigt til at springe frem. Vi bruger nu linjen fra slide 14. Lad parrene sammenligne deres første bud med linjens, før I viser salgsprisen. Bed hver elev forklare, hvem der bød for højt eller for lavt, og hvordan de kan se det. |

### Læs formlen højt

**ŷ = a + b · x** læses “Vores bud er et startbeløb plus et tillæg pr. kvadratmeter gange antallet af kvadratmeter”. Peg på ét tegn ad gangen. Hatten skelner vores bud ŷ fra den faktiske pris y.

1. Find **x**. Boligen er på 60 m². Giver det mening at sætte 1.300.000 ind her? Hvilket tal er prisen?
2. Gang **b** med **x**. 60 tillæg på hver 15.000 kr. giver 900.000 kr.
3. Læg **a** til. 700.000 kr. plus 900.000 kr. giver 1.600.000 kr. Skriv også 1,60 mio. kr. på tavlen. Beløbet er det samme.
4. Skift kun arealet til 61 m². Hvilket af de to beløb ændrer sig? Det nye bud er 1.615.000 kr. Startbeløbet er stadig 700.000 kr.

**Ved minus og potenser** kan eleverne først fortælle, om de bød for højt eller for lavt. Skriv derpå e = y − ŷ. Vis, at (−0,30)² er det korte navn for (−0,30) · (−0,30). Når vi måler afstand, betyder |−0,30| blot 0,30. Kvadratet er 0,09. Lad parrene forklare forskellen.

## Fordybelse efter første lektion

| Slides | Aktivitet |
| --- | --- |
| [16–18 · Hældningen](https://lup.dk/slides/regression/#centrum) | Δ betyder her forskellen fra gennemsnittet. Σ beder os lægge sammen. Genskab den markerede række for 60 m², før I summerer kolonnerne. |
| [19–24 · Træning](https://lup.dk/slides/regression/#tabsfunktion) | Start med spørgsmålet om, hvilken vej bakken hælder. Regn det første skridt i hånden, og gæt på det næste før [animationen](https://lup.dk/slides/regression/#gradient). |
| [25–32 · Fejl og modelvalg](https://lup.dk/slides/regression/#maal) | Sammenlign afstande og kvadrater. Vælg derefter en model ud fra træningsfejlen alene. Vis valideringskolonnen. Hvem skifter mening? Hold salget på 90 m² ude af valget, også hvis klassen allerede har set prisen. |
| [34–39 · Anvendelse](https://lup.dk/slides/regression/#laekage) | Find datalækagen, og drøft ekstrapolation. Sammenlign startbeløb og tillæg med bias og vægt i et enkelt Keras-lag. |
| [40–42 · Parøvelse](https://lup.dk/slides/regression/#lab) | Del elevfilen. Efter opgaven med 120 m² skal parrene bruge den samme model med fire salg til at forudsige prisen for 90 m². Lad dem begrunde ændringen mundtligt. |

Hvis I tager forløbet i rækkefølge, så vent med at vise salget på 90 m² til efter modelvalget på slide 32.

Brug højre og venstre piletast eller PageDown og PageUp. På slide 13 justerer piletasterne den valgte skyder. Brug PageDown for at fortsætte. På slide 14 og 22 starter første tryk et lydløst Manim-klip. Tryk frem under klippet for at gå til slutbilledet. Gå tilbage og frem for at se det igen. Ved reduceret bevægelse vises slutbilledet med det samme.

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
* Google viser [gradient descent](https://developers.google.com/machine-learning/crash-course/linear-regression/gradient-descent). [Keras Dense](https://keras.io/api/layers/core_layers/dense/) beskriver laget fra slide 39, og [TensorFlow](https://www.tensorflow.org/tutorials/keras/regression) viser hele træningen på Auto MPG.

## Animationer

[De to Manim-scener](../../../tools/manim/scenes/regression_slides.py) henter træningsdata og formler i [den oprindelige boligcase](../../../tools/manim/scenes/lineaer_regression.py). Følg [projektets vejledning](../../../tools/manim/README.md) for opsætning. Kør fra projektroden med Docker og den eksisterende Compose-fil.

```sh
docker compose -f docker-compose.manim.yml run --rm manim manim --config_file manim.cfg -r 1600,900 scenes/regression_slides.py RegressionFit RegressionDescent
```

Brug navnene `fit` og `descent` i [sættets lokale medier](../../../api/Slides/regression/assets). Gem et WebP af det første billede som `<navn>-start.webp`, et af det sidste som `<navn>.webp` og den lydløse H.264-film som `<navn>.mp4`. Gendan eksemplerne i galleriet med `node scripts/slides.mjs thumbnails regression`, og kør `node scripts/slides.mjs check`.
