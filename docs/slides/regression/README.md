# Regression med Kamæleonen

[Start præsentationen](https://lup.dk/slides/regression/) · [Gå til oversigten](https://lup.dk/slides/regression/oversigt) · [Åbn elevøvelsen i Colab](https://colab.research.google.com/github/Mercantech/LUP/blob/main/docs/slides/regression/boligpriser.ipynb) · [Hent notebooken](boligpriser.ipynb)

**Målet** er, at eleven kan regne en pris ud fra en linje, tolke fejlens fortegn og begrunde et modelvalg med resultater fra udeladte salg. Alle seks boliger er konstruerede undervisningseksempler. Lad hver elev skrive et bud på prisen for 90 m², før I ser den første linje.

## Forslag til undervisning

| Tid | Slides | Aktivitet |
| --- | --- | --- |
| 15 min. | [1–8 · Fra data til fejl](https://lup.dk/slides/regression/) | Lad eleverne forklare, hvordan fem forkerte bud alligevel kan give en samlet fejl på nul. |
| 10 min. | [9–11 · Flyt linjen](https://lup.dk/slides/regression/#proev-selv) | Arbejd i par. Én elev styrer skæringen, den anden hældningen. Kom under en MSE på 0,030, og sammenlign med Manim. |
| 20 min. | [12–18 · Matematik og træning](https://lup.dk/slides/regression/#centrum) | Udled hældningen, regn første gradientskridt i hånden, og gæt på det næste før [animationen](https://lup.dk/slides/regression/#gradient). |
| 15 min. | [19–26 · Modelvalg og sluttest](https://lup.dk/slides/regression/#maal) | Lad eleverne vælge ud fra træningsfejlen alene. Vis så valideringskolonnen. Hvem skifter mening? Åbn til sidst den sjette handel. |
| 10 min. | [27–32 · Anvendelse](https://lup.dk/slides/regression/#laekage) | Find datalækagen, og drøft ekstrapolation. Sammenlign koefficienterne med vægt og bias i et enkelt Keras-lag. |
| 20 min. | [33–35 · Parøvelse](https://lup.dk/slides/regression/#lab) | Del elevfilen. Efter opgaven med 120 m² skal parrene bruge den samme model med fire salg til at forudsige prisen for 90 m². [Slut med en mundtlig forklaring](https://lup.dk/slides/regression/#slut). |

**En kort introduktion** kan nøjes med slide 1–11, [19](https://lup.dk/slides/regression/#maal), [23–26](https://lup.dk/slides/regression/#kurver) og [35](https://lup.dk/slides/regression/#slut). Brug Oversigt til at springe mellem afsnittene.

Brug højre og venstre piletast eller PageDown og PageUp. På slide 9 justerer piletasterne den valgte skyder. Brug PageDown for at fortsætte. På slide 10 og 16 starter første tryk et lydløst Manim-klip. Tryk frem under klippet for at gå til slutbilledet. Gå tilbage og frem for at se det igen. Ved reduceret bevægelse vises slutbilledet med det samme.

## Regnetjek til underviseren

* For de fem salg er gennemsnitsarealet 80 m² og gennemsnitsprisen 1,90 mio. kr. Den bedste rette linje har hældning 84 / 4.000 = 0,021 og skæring 1,90 − 0,021 · 80 = 0,22. Med 90 m² giver den 2,11 mio. kr.
* Skriv Δx = x − 80 og Δy = y − 1,90. Ved at udvide gennemsnittet af (Δy − b · Δx)² fås L(b) = 0,38 − 33,6b + 800b² = 0,0272 + 800(b − 0,021)². Den afledte er 1.600(b − 0,021). Med startværdi 0,010 og læringsrate 0,00025 bliver næste b lig 0,0144. Efter seks opdateringer er b cirka 0,02049.
* Træningsresidualerne er +0,14, −0,18, +0,10, −0,22 og +0,16 mio. kr. Det giver MAE på 160.000 kr., RMSE på ca. 164.924 kr. og R² på 0,9284.
* Vi beregner validerings-RMSE som kvadratroden af gennemsnittet af **alle fem udeladte buds kvadrerede fejl**. Gennemsnittet af fem RMSE-værdier med ét salg i hver runde ville være MAE. De tre RMSE-værdier bliver 770.552 kr. for gennemsnittet, 304.310 kr. for linjen og 312.911 kr. for andengradskurven. Grad 4 illustrerer kun interpolation på de fem træningssalg.
* Hold de 90 m² ude af modelvalget. Slutprisen er 2,30 mio. kr. Residualet på +190.000 kr. betyder, at modellen vurderede boligen for lavt. Ét testsalg kan hverken fastslå den typiske fremtidige fejl eller give en meningsfuld R².
* Uden den største bolig får vi ŷ = 0,46 + 0,017x. Den giver 2,50 mio. kr. ved 120 m² og 1,99 mio. kr. ved 90 m². Brug det sidste tal til at drøfte følsomhed. Et nyt modelvalg efter denne analyse kræver nye, urørte testdata.

## Sammenhæng med pensum

I LUP kan klassen gå videre til [Regression](https://lup.dk/notion/d519a9cc-93b7-411e-9165-522c8fdb334b) og [Opgaver til Regression](https://lup.dk/notion/3de144f7-7e7d-4d58-ba1c-d5ddb893e640). [Fagets GitHub-mappe](https://github.com/Mercantech/MachineLearning/tree/main/1.Regression) har flere opgaver, blandt andet med Auto MPG.

* scikit-learn gennemgår [mindste kvadrater, Ridge og Lasso](https://scikit-learn.org/stable/modules/linear_model.html), [regressionsmål](https://scikit-learn.org/stable/modules/model_evaluation.html#regression-metrics), [krydsvalidering](https://scikit-learn.org/stable/modules/cross_validation.html#leave-one-out-loo) og [datalækage](https://scikit-learn.org/stable/common_pitfalls.html#data-leakage).
* Google viser [gradient descent](https://developers.google.com/machine-learning/crash-course/linear-regression/gradient-descent). [Keras Dense](https://keras.io/api/layers/core_layers/dense/) beskriver laget fra slide 32, og [TensorFlow](https://www.tensorflow.org/tutorials/keras/regression) viser hele træningen på Auto MPG.

## Animationer

[De to Manim-scener](../../../tools/manim/scenes/regression_slides.py) henter træningsdata og formler i [den oprindelige boligcase](../../../tools/manim/scenes/lineaer_regression.py). Følg [projektets vejledning](../../../tools/manim/README.md) for opsætning. Kør fra projektroden med Docker og den eksisterende Compose-fil.

```sh
docker compose -f docker-compose.manim.yml run --rm manim manim --config_file manim.cfg -r 1600,900 scenes/regression_slides.py RegressionFit RegressionDescent
```

Brug navnene `fit` og `descent` i [sættets lokale medier](../../../api/Slides/regression/assets). Gem et WebP af det første billede som `<navn>-start.webp`, et af det sidste som `<navn>.webp` og den lydløse H.264-film som `<navn>.mp4`. Gendan eksemplerne i galleriet med `node scripts/slides.mjs thumbnails regression`, og kør `node scripts/slides.mjs check`.
