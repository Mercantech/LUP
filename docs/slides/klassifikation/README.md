# Klassifikation med Kamæleonen

[Åbn præsentationen](https://lup.dk/slides/klassifikation/) · [Åbn øvelsen i Google Colab](https://colab.research.google.com/github/Mercantech/LUP/blob/main/docs/slides/klassifikation/klassifikation.ipynb) · [Hent notebooken](klassifikation.ipynb) · [Se Python-filen](klassifikation.py)

**Er det en marguerit eller en tulipan?** Kamæleonen har målt et kronblad på 25 × 9 mm. Du skal bygge en model, der vælger en klasse ud fra længde og bredde. Derefter bestemmer du, hvad der tæller som en dyr fejl.

Alle 28 blomster er fiktive. Hver række indeholder længde i mm, bredde i mm og et facit. `Daisy` er en marguerit (0). `Tulip` er en tulipan (1).

## Kom i gang i Colab eller Jupyter

Åbn notebooken i Colab, og gem en kopi til dine forsøg. Hvis det direkte link kræver adgang til GitHub, kan du åbne [Google Colab](https://colab.research.google.com/) og uploade `klassifikation.ipynb`. Alle data er med i filen.

Kør cellerne ovenfra med **Shift + Enter**. Kig efter `TRY`. Erstat `None` med dit bud, og kør samme celle igen for at få feedback. Brug punktum til decimaltal i Python.

| Forsøg | Det må du ændre | Hold øje med |
|---|---|---|
| [Naboerne](https://lup.dk/slides/klassifikation/#naboer) | `my_votes` | Hvor mange af de fem nærmeste naboer er tulipaner? |
| [Blomst A](https://lup.dk/slides/klassifikation/#din-model) | `new_sample` | Hvad sker der, hvis længden ændres fra 24 til 25 mm? |
| [Fejlene](https://lup.dk/slides/klassifikation/#matrix) | `my_fp` og `my_fn` | Hvilke blomster udløser en falsk alarm, og hvilke tulipaner overser modellen? |
| [Tærsklen](https://lup.dk/slides/klassifikation/#taerskel) | `threshold` | Sammenlign 0,40, 0,50 og 0,80. Kør cellerne fra tærsklen til målingerne igen efter hvert skift. |
| [Prisen](https://lup.dk/slides/klassifikation/#pris) | `my_threshold` | Hvad vælger du, når hver falsk alarm koster 1 point og hver overset tulipan koster 4? |
| [Paropgaven](https://lup.dk/slides/klassifikation/#proev) | `pair_k` | Sammenlign 1, 3 og 5 naboer ved en fast tærskel på 0,50. Brug kun valideringsdata. |

**Vent med sluttesten.** Modellen lærer af 12 træningsblomster. Sammenlign reglerne på de 10 valideringsblomster A–J. Først når valget har givet `Locked threshold`, kan du køre den afsluttende måling på seks andre blomster. En ny model, som du tilpasser efter at have set testresultaterne, skal vurderes på nye testdata.

## Kør på din egen computer

I PowerShell med Python 3.11 kan du åbne mappen med `klassifikation.py` og køre følgende kommandoer.

```powershell
py -3.11 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
.\.venv\Scripts\python.exe klassifikation.py
```

Vil du bruge notebooken lokalt, kan du også installere JupyterLab i samme miljø.

```powershell
.\.venv\Scripts\python.exe -m pip install jupyterlab
.\.venv\Scripts\python.exe -m jupyter lab klassifikation.ipynb
```

Med Docker Compose og Linux-containere kan du køre Python-filen uden lokal Python.

```sh
docker compose run --build --rm lab
```

I Python-filen finder du de samme forsøg ved kommentarerne med `TRY`. Gem filen, og gentag kørslen efter hver ændring. De to diagrammer gemmes i `figures/neighbors.png` og `figures/costs.png`. Notebooken viser dem direkte i cellerne.

## Facit til øvelserne

<details>
<summary>Vis naboer og modelvalg for A</summary>

Naboerne har i rækkefølge målene 26 × 11, 23 × 7, 27 × 6, 29 × 12 og 23 × 14 mm. De første to er margueritter. De sidste tre er tulipaner. Ved fem naboer er `my_votes = 3`. Tulipanens score er 3/5 = 0,60. Den er andelen af tulipanstemmer blandt de fem naboer.

| Naboer | Tulipanstemmer | Valg på A |
|---:|---:|---|
| 1 | 0 af 1 | Daisy |
| 3 | 1 af 3 | Daisy |
| 5 | 3 af 5 | Tulip |

Ved 24 × 9 mm er der to tulipaner blandt de fem nærmeste. Ved 25 × 9 mm glider margueritten på 20 × 12 mm ud, og tulipanen på 29 × 12 mm kommer ind. Nu har tulipanerne flertal.

</details>

<details>
<summary>Vis validering, tærskler og pointpris</summary>

Ved 0,50 er F og J falske alarmer. D er en overset tulipan. Det giver `my_fp = 2` og `my_fn = 1`. I matricen står facit i rækkerne og modellens bud i kolonnerne. Første række og første kolonne gælder margueritter.

| Tærskel | TN | FP | FN | TP | Accuracy | Precision | Recall | F1 | Pris |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 0,40 | 2 | 3 | 0 | 5 | 70 % | 62,5 % | 100 % | 76,9 % | 3 |
| 0,50 | 3 | 2 | 1 | 4 | 70 % | 66,7 % | 80 % | 72,7 % | 6 |
| 0,80 | 5 | 0 | 3 | 2 | 70 % | 100 % | 40 % | 57,1 % | 12 |

Alle tre får syv rigtige. Fra 0,50 til 0,40 skifter D og I klasse. Vi finder D og sparer 4 point, men får en ekstra falsk alarm på I til 1 point. Vi vælger `my_threshold = 0.4`, fordi det giver den laveste pris blandt de tre forslag.

**Omvendte priser.** Med 4 point pr. falsk alarm og 1 pr. overset tulipan bliver priserne 12, 9 og 3. Så er 0,80 billigst.

</details>

<details>
<summary>Vis sluttesten efter låst valg</summary>

Ved fem naboer og tærsklen 0,40 giver de seks testblomster `[0, 1, 1, 1, 0, 1]` mod facit `[0, 0, 1, 1, 0, 1]`. Den anden blomst er en falsk alarm. Prisen er 1 point.

Fem rigtige ud af seks giver 83,3 % accuracy. Precision er 75 %, recall 100 % og F1 85,7 %. På seks eksempler flytter en enkelt ændret afgørelse accuracy med cirka 16,7 procentpoint. Forsøget viser, hvordan metoden virker på vores øvedata.

</details>

<details>
<summary>Vis paropgavens resultater på valideringsdata</summary>

Ved fast tærskel 0,50 er fem naboer billigst af de tre forslag. Der er to falske alarmer i alle forsøg. Forskellen skyldes de oversete tulipaner.

| Naboer | FP | FN | Pris |
|---:|---:|---:|---:|
| 1 | 2 | 2 | 10 |
| 3 | 2 | 3 | 14 |
| 5 | 2 | 1 | 6 |

</details>
