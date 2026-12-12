# Gitmejsens workshop · Udstyrslån til åbent hus

[Start præsentationen](https://lup.dk/slides/moscow) · [Prøv selv på tavlen](https://lup.dk/slides/moscow#proev-selv) · [Åbn LUP-notesbogen](https://lup.dk/notes/580ad7ac-2fdf-4d95-ba99-56d30bb5aaea)

**Fredag kl. 12** åbner skolen dørene. En besøgende skal kunne finde et ledigt sæt i en browser, reservere det og få en reference. Erik fra udlånet godkender demoen, når I også kan vise, at to besøgende aldrig får det samme sæt. I har **40 persontimer** til udvikling og test.

Arbejd i grupper på 3–4. Én spiller Erik, én holder styr på timerne, og én styrer tavlen. En fjerde kan udfordre gruppens beslutninger. I har **55 minutter til at planlægge** leverancen.

## Før uret starter

Brug et fælles øverepo og et GitHub Project, hvor I kan oprette felter og gemme visninger. Opret ét issue pr. ønske fra [arbejdsarket](krav.csv) i repoet, og [tilføj hvert issue til projektet](https://docs.github.com/en/issues/planning-and-tracking-with-projects/managing-items-in-your-project/adding-items-to-your-project) via **Projects** i issuets sidepanel. Fordel arbejdet i gruppen. CSV-filen er til regneark. Brug semikolon som skilletegn. Skriv de faktiske GitHub-links i arket, da jeres issue-numre kan afvige fra casens.

### Tre visninger af de samme ni issues

1. Kald jeres første **Table**-visning **Plan**. Tryk **+** til højre for kolonnerne og vælg **New field**. Kald feltet `MoSCoW`, vælg **Single select**, og tilføj `Must`, `Should`, `Could` og `Won’t`. Tryk **Save**. Lad feltet stå tomt, indtil I har vurderet kortet.
2. Opret `Estimat (t)` som **Number**. Skriv timerne fra arket. Vis også **Status** og **Assignees** i tabellen.
3. Vælg **New view → Board**, og kald visningen **Prioritering**. Åbn **View** ved søgefeltet og vælg **Column field → MoSCoW**. Vælg **Field sum → Estimat (t)** for at se timer pr. kolonne. Vælg **Save changes**, når I har ændret visningen.
4. Lav endnu et **Board** med navnet **Fremdrift**. Vælg **Column field → Status**. Vis **MoSCoW** på kortene via **Fields**, og gem ændringerne. **Group by** opdeler tavlen i vandrette grupper.

**Prøv med ét kort.** Find *Blokér dobbeltbooking* på begge tavler. Flyt det fra *To do* til *In progress* på Fremdrift. Hvad ændrede sig på Prioritering? Flyt det tilbage efter forsøget. Brug jeres egne statusnavne, hvis de hedder noget andet.

## Runde 1 · Aftal, hvad der skal leveres · 20 min.

Alle vælger først en kategori for hvert ønske. Sammenlign jeres valg, og træk så kortene til deres kolonner på Prioritering. Udfyld eventuelt tomme felter i tabellen først.

| Aftale for demoen | Spørgsmål, når I er uenige |
| --- | --- |
| **Must** · nødvendigt | Hvilken del af Eriks godkendelse falder, hvis vi udelader kravet? |
| **Should** · vigtigt | Hvilken besværlig nødløsning kan brugeren klare sig med i en periode? |
| **Could** · ønskeligt | Hvilken forbedring kan vi undvære med en lille konsekvens? |
| **Won’t** · bevidst fravalg | Hvad har vi aftalt at holde uden for netop denne demo? Hvornår ser vi på det igen? |

Skriv én begrundelse på hvert issue. Udfyld [issue-skabelonen](issue-skabelon.md) for ét Must. Find en afhængighed og et krav, der kan opdeles.

- Prøv `no:moscow` i projektets filter. Har I glemt et kort? Ryd filteret bagefter.
- Prøv `moscow:Must,Should`. Hvad er det samlede tidsforbrug for de to kategorier?
- Ryd filteret. Gitmejsen viser det samlede timetal på øvelsestavlen. I GitHub lægger I selv kolonnerne Must, Should og Could sammen. Hold Won’t uden for demoens regnskab. Gem et skærmbillede af første plan.

## Runde 2 · I mister otte timer · 15 min.

En udvikler bliver kaldt væk. Nu har I **32 persontimer**. Åbningstiden og Eriks krav ligger fast.

Vælg fravalg, og flyt kortene. Skriv på hvert berørt issue, hvad brugeren mister, hvad vedkommende kan gøre i stedet, og hvem der godkender ændringen. Hvor meget kan I nu nå? Gem et nyt skærmbillede.

## Runde 3 · Must fylder mere end hele planen · 10 min.

Integrationen med skolens lager gør *Reservér og vis reference* ni timer dyrere. Kravet går fra 9 til 18 timer. **I denne runde regner alle med et fælles minimum på 33 timer og en kapacitet på 32 timer.**

Find to realistiske valg. Hvad kan forenkles? Hvad skal Erik godkende? Skriv, hvordan I tester, at løsningen stadig virker for to samtidige besøgende.

## Aflever og forklar jeres valg · 10 min.

Aflever links eller billeder af begge tavler. Medtag før- og efterbilleder, timefordelingen, to uenigheder, det testbare Must, et begrundet fravalg og jeres beslutning i runde 3.

**Til sidst svarer hver elev på tre spørgsmål.** Hvilket Must ville vælte demoen? Hvad ville du skære væk først ved yderligere tidspres? Hvilket felt ændrer sig, når du flytter et kort på Fremdrift?

## Hvis I går i stå

- LUP · [Opsæt GitHub Projects](https://lup.dk/notes/8bbbee20-7bde-47a9-b9b7-b50cab8866f3) og [Prioritér under pres](https://lup.dk/notes/44dc3cf7-d0d3-4c5d-9c37-cd62bafce9e8)
- GitHub Docs · [Felter med ét valg](https://docs.github.com/en/issues/planning-and-tracking-with-projects/understanding-fields/about-single-select-fields), [boardets kolonner](https://docs.github.com/en/issues/planning-and-tracking-with-projects/customizing-views-in-your-project/customizing-the-board-layout), [gem visninger](https://docs.github.com/en/issues/planning-and-tracking-with-projects/customizing-views-in-your-project/managing-your-views) og [filtre](https://docs.github.com/en/issues/planning-and-tracking-with-projects/customizing-views-in-your-project/filtering-projects)
