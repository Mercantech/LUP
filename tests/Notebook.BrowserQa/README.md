# Notesbog: browser-QA

Isoleret loopback-fixture med den rigtige Blazor-app, de rigtige API-controllere,
SQLite i hukommelsen, privat hukommelseslager til filer og den rigtige Yjs-server.
Personer, hold, tokens og servicenøgle er eksplicit fiktive. Ingen produktionsdata,
Auth-adminadgang eller eksisterende database anvendes.

Fra repoets rod, med .NET 10, Node 22+ og de normale editor-/collaboration-afhængigheder:

```powershell
npm --prefix editor run build
dotnet publish web -c Release -o .tools/notebook-qa-web
node editor/tests/qa-notebook-harness.mjs
```

Åbn **http://localhost:9098/_qa**. Log ind som fiktiv elev, anden elev eller underviser
i separate faner. Fanerne har hver deres sessionStorage. Fixture starter API på
127.0.0.1:8088 og samarbejde på 127.0.0.1:9099 og afviser opstart, hvis en port er optaget.
Stop med Ctrl+C; alle testdata og uploadede filer forsvinder.

Kontrollér oprettelse/redigering og genindlæsning, skabelonkopier, kommentarernes
synlighed, sidedeling kontra hel-notesbogdeling, tilbagekaldelse, backlinks/graf,
læseopdatering efter 15 sekunder, mobilbredde og bevaret skrive-/scrollkontekst.

Dette testprojekt er ikke del af produktionsappen, løsningen eller Docker-builds.
Den særlige auth-handler accepterer kun fixture-processens fire præcise fiktive tokens.
Ingen auth-omgåelse eller QA-rute tilføjes til den rigtige API.

`node editor/tests/qa-wordle-browser.mjs` bruger samme fixture til Dagens Wordle.
Start en frisk fixture før testen, så de fiktive konti har en tom daglig runde.
Testen dækker gæstevisning, loginretur, fysiske taster og skærmtaster, resultat,
genåbning på samme konto og en anden kontos separate runde.

`node editor/tests/qa-daily-games-browser.mjs` afprøver Dagens ord og Taljagt
med en frisk fixture på desktop og mobil. Testen gennemfører begge spil og
kontrollerer, at hints, facit og resultat følger den fiktive konto efter genåbning.

`node editor/tests/qa-daily-progress-browser.mjs` bruger en frisk fixture til
at afprøve privat spilhistorik, holdadgang og frivillig deltagelse på ranglister.

`node editor/tests/qa-daily-route-browser.mjs` spiller Dagens rute på desktop og
320 px mobil fra en frisk fixture. Testen søger i den globale landeliste, prøver
et forkert land i regionen og en fjern østat og kontrollerer, hvornår landene
afsløres på kortet. Den følger en officiel returrejse, en privat øverunde og en
anden elevs korteste rute gennem genindlæsninger, historik og ranglister. Den
beregner testens vej fra serverens regionale datagrundlag. Sæt
`DAILY_ROUTE_QA_SCREENSHOTS` til en lokal mappe for at gemme skærmbilleder.

`node editor/tests/qa-references-browser.mjs` bruger samme fixture og fjerde fiktive bruger
uden hold til at teste oprettelse af teori via oversigten, rigtige globale mentions,
udgivelse, private linkmåls synlighed, personnotifikationer og graf på tværs af
undervisningssider og personlige notesbøger. Rapport og screenshots gemmes i
`.tools/references-browser-qa/`. Scriptet kontakter kun loopback og starter ikke hosten.

`node editor/tests/qa-notebook-tree-browser.mjs` afprøver sidemenuen, flytning med træk og tastatur,
sletning og gendannelse med samme ID i personlige notesbøger og teorinotesbøger.
Med `--icons-only` kører scriptet alene prøven for sideikoner i begge sidetræer. Prøven
vælger og nulstiller et ikon, genåbner siden og kontrollerer mappe-, fil- og titelikon.

`node editor/tests/qa-knowledge-check-notebook-browser.mjs` afprøver indsættelse og udgivelse
af Videnstjek fra desktop. En elev på mobil starter i notesbogen, genindlæser, fortsætter
samme forsøg på den selvstændige side og ser derefter resultatet i notesbogen.

## Kalender: automatiseret browseraccept

Installér Playwright fra `release-news` med `npm --prefix release-news ci`. Start en
frisk launcher med `NOTEBOOK_BROWSER_QA_CALENDAR=1` i miljøet og kør
`node editor/tests/qa-calendar-browser.mjs`. Testen bruger den rigtige LUP-plan
og notifikationer gennem de lokale API-controllere. Outlook-aftalen er en fiktiv
respons i underviserens browserkontekst. Kopier til Kasper og Mathias går gennem
de lokale API-controllere og en simuleret Microsoft Graph-transport. Prøven
kontrollerer, at en delvist mislykket kopiering kan gentages for én kalender.

## Tegninger: automatiseret browseraccept

Fixture registrerer de rigtige `DrawingAccess`/`DrawingService`-tjenester, alle40 indlejrede
standardemoji-grafikker og ét custom klistermærke i hukommelseslageret. Ingen AI-provider
registreres. Testen skriver kun til denne fixtures SQLite/S3-erstatning i hukommelsen.

Når ovenstående launcher melder klar, køres acceptscriptet i en anden terminal:

```powershell
node editor/tests/qa-drawing-browser.mjs
```

Scriptet bruger Playwright-installationen i `%TEMP%/mercantec-graph-qa/node_modules/playwright`.
Sæt `PLAYWRIGHT_MODULE` til en anden lokal `playwright/index.mjs` ved behov, eller
`DRAWING_QA_HEADED=1` for et synligt browserforløb. Browseren må kun kontakte loopback-hosts;
opstart kræver fixtures specifikke healthmarkør, så produktions-URL'er afvises.

Reelle UI-forløb dækker:

- Oprettelse via `/tegning`, Excalidraw-figurer, luk/genåbn og bevaret editorfokus.
- Standard/custom emojis som billeder, native PNG-upload og PNG/SVG/redigerbar Excalidraw-eksport.
- Udgivet live-tavle med elevskriver, anden elev som læser, samtidige sceneændringer og tilbagekaldelse.
- Forældredokumentet forbliver skrivebeskyttet for elevskriveren; udgivet snapshot ændres ikke af kladden.
- Systemtema med både lys/mørk præference plus alle fem eksplicitte temaer; mobil390/320px med touchmål.
- Tegninger i en aktiveret logbogsskabelon kopieres til to selvstændige indlæg uden delte drawing-ID'er.

Rapport, screenshots og de tre faktiske eksporter gemmes i `.tools/drawing-browser-qa/`.
`DRAWING_QA_OUTPUT` kan vælge en anden lokal rapportmappe. Scriptet bygger eller starter
ingen host og stopper kun sin egen Chromium-instans; launcheren ejer fixture-processerne.

`node editor/tests/qa-drawing-clipboard.mjs` tester rigtige Ctrl+C/X/V-hændelser og Chromiums
native Clipboard API: figurer, tekstfelter og emoji-billeder må indsættes i tegningen,
mens en markeret baggrundsnote forbliver uændret. Scriptet bruger ingen SDK-clipboardstub.
En Windows STA-proces bevarer de oprindelige OS-clipboardformater kun i RAM. Den gendanner
kun, hvis clipboard stadig indeholder denne kørsels unikke QA-markør eller SDK-element-ID;
uændret clipboard og brugerens eventuelle nye kopiering lades urørt. Ukendte formater
afbryder testen før clipboardskrivninger. Rapporten indeholder kun fiktiv notedata,
scene-ID'er og MIME-metadata, aldrig brugerens oprindelige clipboardindhold.

`node editor/tests/qa-drawing-concurrency.mjs` bruger samme fixture og egne nye
testnoter til to rigtige SDK-klienter. Testen sammenligner native sceneindhold med
den gemte scene efter samtidige ændringer, lagrækkefølge, lokal fortrydelse,
flytning mod sletning og genforbindelse. Den kontrollerer også synlige deltagere
og markører. Clipboard-aflæsning er afgrænset til browserkonteksten og ændrer ikke
brugerens udklipsholder. Rapport gemmes i `.tools/drawing-concurrency-qa/`.
