# Reinforcement Learning med Kamæleonen

[Åbn gennemgangen i LUP](https://lup.dk/slides/reinforcement-learning/) · [Åbn i Google Colab](https://colab.research.google.com/github/Mercantech/LUP/blob/main/docs/slides/reinforcement-learning/reinforcement_learning.ipynb) · [Hent notebooken](reinforcement_learning.ipynb) · [Se Python-filen](reinforcement_learning.py)

**Ville du tage to point med det samme eller gå fem skridt for at få vand?** Styr først Kamæleonen gennem drivhuset. Vis den en god rute. Lad derefter en ny agent finde vej på egen hånd, og sammenlign dens valg med dit.

## Begynd her

Gem en kopi af notebooken i Colab. Hvis linket kræver adgang til GitHub, kan du også uploade `reinforcement_learning.ipynb` til [Google Colab](https://colab.research.google.com/). Drivhuset, reglerne og alle figurerne er med i filen.

Kør cellerne ovenfra med **Shift + Enter**. Find `TRY`, erstat `None` med dit bud, og kør samme celle igen. I opgave 2 skal du udvide listen med flere handlinger. Python bruger punktum i decimaltal.

### [Drivhuset](https://lup.dk/slides/reinforcement-learning/#drivhus)

| Række | Kolonne 0 | Kolonne 1 | Kolonne 2 | Kolonne 3 |
|---|---|---|---|---|
| 0 | **0 · bær +2** | 1 | 2 | 3 |
| 1 | **4 · start** | 5 · sten | **6 · hul −6** | **7 · vand +10** |
| 2 | 8 | 9 | 10 | 11 |

Handlingerne er 0 for op, 1 for højre, 2 for ned og 3 for venstre. Bær, hul og vand slutter turen og giver præcis feltets point. Alle øvrige skridt koster ét point. Hvis du rammer en kant eller stenen, bliver du stående og betaler stadig.

### Ni opgaver med feedback

| Opgave | Det må du ændre | Spørgsmål |
|---|---|---|
| 1 | `my_state` | Hvor står du efter et forsøg på at gå ind i stenen? |
| 2 | `my_route` | Hvad er den korteste vej til vandet? |
| 3 | `trial_gamma`, `my_goal` | Hvornår er [det diskonterede afkast](https://lup.dk/slides/reinforcement-learning/#retur) størst ved bærrene? |
| 4 | `my_new_q` | Hvad bliver [den nye Q-værdi](https://lup.dk/slides/reinforcement-learning/#q-trin) efter ét skridt ind i vandet? |
| 5 | `my_target` | Hvad tæller med i målet, hvis tiden løber ud på felt 11? |
| 6 | `my_trip` | Hvor mange guidede ture går der, før første skridt mod vandet vurderes højere end to point? |
| 7 | `my_percent` | Hvor ofte vælger [agenten under træning](https://lup.dk/slides/reinforcement-learning/#traening) den bedste handling, hvis den er alene på førstepladsen? |
| 8 | `trial_epsilon`, `my_end` | Hvilken [rute har agenten lært](https://lup.dk/slides/reinforcement-learning/#politik) med og uden udforskning? |
| 9 | `my_rule` | Hvad belønnes holdet for i [gemmeleg](https://lup.dk/slides/reinforcement-learning/#gemmeleg)? |

## Tre forskellige forsøg

- **Din rute.** `play` afprøver de handlinger, du selv har valgt.
- **Den guidede rute.** `guided_Q` begynder med nuller. Vi bestemmer handlingerne og følger, hvordan værdien af vandet påvirker de tidligere skridt.
- **Selvstændig træning.** `train` opretter en helt ny Q-tabel. `choose_action` vælger en handling, `step` giver et svar, og `update` ændrer tabellen. Til sidst følger `evaluate` de største Q-værdier uden at ændre dem.

Ved lighed mellem flere bedste handlinger trækker agenten lod under træningen. Under evalueringen bruger den den første af de bedste i rækkefølgen `up`, `right`, `down`, `left`. Samtlige ture stopper efter højst 30 skridt. Landede agenten på et åbent felt ved tidsgrænsen, tæller feltets fremtidige værdi med i den sidste opdatering.

## Kør lokalt med Python eller Docker

Åbn PowerShell i mappen med `reinforcement_learning.py`. Med Python 3.11 kan du bruge et lokalt miljø.

```powershell
py -3.11 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
.\.venv\Scripts\python.exe reinforcement_learning.py
```

Du kan også åbne den interaktive notebook i samme miljø.

```powershell
.\.venv\Scripts\python.exe -m pip install jupyterlab
.\.venv\Scripts\python.exe -m jupyter lab reinforcement_learning.ipynb
```

Med Docker Compose og Linux-containere kan du køre Python-filen uden lokal Python.

```sh
docker compose run --build --rm lab
```

I Python-filen står de samme opgaver ved `TRY`. Gem filen, og gentag kørslen efter en ændring. De fire diagrammer gemmes i `figures/`. Notebooken viser dem direkte.

## Facit

<details>
<summary>Opgave 1–3 · Drivhus og afkast</summary>

1. `my_state = 4`. Stenen blokerer vejen. Du mister ét point og kan stadig vælge dit næste skridt.
2. `my_route = [2, 1, 1, 1, 0]` giver ruten 4 → 8 → 9 → 10 → 11 → 7. Belønningerne er `[-1, -1, -1, -1, 10]`. Summen er 6.
3. Ved `trial_gamma = 0.8` er `my_goal = 0` bedst. Bærrene giver 2 mod vandets 1,144. Ved `trial_gamma = 0.9` vinder `my_goal = 7`. Vandet giver −1 − 0,9 − 0,81 − 0,729 + 10 × 0,6561 = 3,122. Sidste belønning kommer på femte skridt og diskonteres fire gange.

</details>

<details>
<summary>Opgave 4–6 · Q-tabellen</summary>

4. `my_new_q = 5`. Målet ved vandet er 10. Fra nul flytter vi os halvvejs mod 10.
5. `my_target = 3.5`. Vi lander på felt 11, hvor det bedste skøn fra opgave 4 er 5. Målet er derfor −1 + 0,9 × 5 = 3,5. En egentlig terminal havde fjernet det sidste led.
6. `my_trip = 13`. I den separate guidede tabel ligger `Q[4, 2]` omkring 1,949 efter 12 ture og 2,306 efter 13. Efter 30 ture er værdien cirka 3,122. Uafprøvede handlinger står stadig til nul i denne tabel.

</details>

<details>
<summary>Opgave 7–8 · Udforskning og evaluering</summary>

7. `my_percent = 85`. Den bedste handling får de 80 % direkte og en fjerdedel af de 20 % tilfældige valg.
8. Med de angivne pakker, `seed = 42` og 30.000 episoder giver `trial_epsilon = 0.0` slutfeltet `my_end = 0`. Med `trial_epsilon = 0.2` bliver det `my_end = 7`. Efter kun 10.000 episoder med samme seed og 0,2 vælger agenten stadig bærrene.

På den lange træning med 0,2 er rækken for startfeltet cirka `[2.0, 1.8098, 3.122, 1.8098]`. Agenten vælger ned ved evaluering og ender med 6 point. Under træning får den i gennemsnit 3,964 point på de sidste 1.000 ture, fordi den stadig kan udforske. Andre tilfældige valg kan ændre, om og hvornår den finder vandet.

Felterne 1, 2 og 3 kan ikke nås fra start. Tilgangen er spærret af stenen og de tre slutfelter. Derfor har agenten ingen erfaring med handlinger deroppe.

</details>

<details>
<summary>Opgave 9 · Hvad gemmeleg kan lære os</summary>

`my_rule = 2`. Under søgningen belønnes holdet for, at alle, der gemmer sig, er ude af syne. En kasse kan hjælpe med at blokere udsynet. I [OpenAIs video](https://www.youtube.com/watch?v=kopoLzvh5jY) lærer holdene også at reagere på hinandens strategier. [OpenAIs beskrivelse af forsøget](https://openai.com/index/emergent-tool-use/) forklarer, hvordan holdbelønning, begrænset udsyn og selvspil hænger sammen.

</details>
