# Filer til download fra Slides

API'ets Docker-build åbner hvert udgivet sæt i Chromium uden internetadgang. Afspilleren styrer kliktrinene. Filerne i `/app/slide-downloads` ligger uden for webroden og hentes med samme login som præsentationen. Ved genbygning genbruges komplette eksporter af uændrede sæt fra BuildKit-cachen.

- `final.pdf` og `final.pptx` indeholder sidste trin på hvert slide.
- `steps.pdf` og `steps.pptx` indeholder også trin 0 og alle mellemtrin.
- PDF har søgbar tekst. PowerPoint viser hvert trin som et 16:9-billede med den synlige tekst i talernoterne.
- HTML dannes i browseren med afspillerens ressourceindlæsning. Den gemte fil kan åbnes direkte uden LUP-session.

## Lokal test uden Docker

Lokalt eksporteres ét sæt ad gangen som standard. Sæt `$env:SLIDE_EXPORT_WORKERS = "2"` for at køre to sæt parallelt som i Docker. Hvert sæt får sin egen side i samme Chromium-browser. Sæt `$env:SLIDE_EXPORT_CACHE = ".tools/slide-cache"` for at genbruge færdige sæt ved næste kørsel. Sidste loglinje viser tiden, antallet af genbrugte sæt og antallet af nye eksporter.

Kør fra repoets rod i PowerShell. Udelad det sidste argument til `build.mjs` for at generere alle sæt. Generer filerne igen efter ændringer i de lokale slides.

```powershell
npm ci --prefix api/SlideExports --ignore-scripts
node api/SlideExports/node_modules/playwright/cli.js install chromium
node api/SlideExports/build.mjs api/Slides .tools/slide-downloads orm-ef-core
$env:Slides__ExportDirectory = (Resolve-Path .tools/slide-downloads).Path
dotnet run --project api
```

Brug `node tests/slides-browser.mjs` med den lokale webadresse for at prøve valgene i brugerfladen med testdata. Kontroller også et nyt sæts udskrift, herunder facit og synlighed af elementer i sidste trin.
