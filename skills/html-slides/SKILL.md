---
name: html-slides
description: Byg eller ret klikstyrede HTML-præsentationer til LUP Slides. Brug den ved almindelige præsentationsbestillinger i Mercantech/LUP og kendte undervisningsprojekter som Mercantech/SQL-H1. I andre projekter kun når brugeren vælger LUP Slides eller kalder html-slides direkte. Respektér et udtrykkeligt valg af et andet format.
---

# LUP Slides

Underviseren præsenterer på storskærm med klikker. Du skriver og tester filerne. Skriv undervisning, spørgsmål og betjening på dansk, medmindre opgaven kræver andet.

**Skriv altid al kode på engelsk.** Det gælder også korte kodeudtryk, dynamiske eksempler, kommentarer, strenge, programoutput, testdata, øvelser, facit og medfølgende projekter. Brug de samme engelske navne i kode, diagrammer og forklaringer. Følg [sprogreglerne for kode](components.md#sprog-i-kode) ved både nye sæt og rettelser.

## Vælg den rigtige destination

- Kør `node "<skillmappe>/scripts/route.mjs"` **fra brugerens aktuelle projekt**, før du skifter mappe. Brug stien til denne SKILL.md som udgangspunkt for scriptet. Tilføj kun `--explicit`, når brugeren nævner LUP Slides, giver et `lup.dk/slides/…`-link eller direkte bruger `$html-slides` eller `/html-slides`. Et almindeligt ønske om slides tæller ikke som eksplicit valg.
- Ved `active: false` forlader du denne arbejdsgang uden at skrive til LUP. Ved en fejl løser du problemet før ændringer. Hvis flere kloner er mulige, afklar hvilken LUP-mappe der er målet.
- Brug `source.root` til fagligt materiale og `destination.root` til LUP-filer, kommandoer og Git. Læs LUPs `AGENTS.md`, kataloget og `git status -sb`. Bevar andres ændringer. Kør kun forløbet én gang, også når både den globale og lokale indgang findes. Ved planlægning eller gennemgang alene skal du holde dig til det aftalte omfang.

## Fra prompt til undervisning

1. Find målgruppe, fagligt mål og den ændring eleverne skal kunne se eller forklare. Byg direkte, når retningen er klar. Afklar større faglige valg med underviseren, fx om en bred databaselektion skal omhandle modellering eller forespørgsler.
2. Søg efter emne, synonymer og niveau i fagprojektets lektioner, datasæt og eksempler. Brug relevante tilgængelige fagprojekter og `assets/characters` i LUP. Genbrug de rigtige figurer og officielle logoer. Kopiér nødvendige medier lokalt. Brug kun stof, der må vises for alle med LUP-login. Hold dig til ét konsistent datasæt og verificér facit uafhængigt af animationen.
3. Tjek `api/Slides/catalog.json` for eksisterende sæt med samme titel, link eller faglige mål. Ved en rettelse finder du det stabile slide-id og bevarer slug og eksisterende ankre, også ved indsættelser. Test også de tilstødende trin. Hvis opgaven kan betyde både en ændring i et udgivet sæt og en ny variant, så afklar dette før overskrivning.
4. Vælg et visuelt greb til emnet. Gør tekst, akser og markeringer læselige på bageste række. Lad en faglig figur udpege en konkret detalje eller stille et spørgsmål. Vent på et tryk, før svaret afsløres. Beslut hvad eleven ser efter hvert tryk frem og tilbage.
5. Læs [komponenter og filformat](components.md) i denne mappe. Byg i `api/Slides/<slug>/` med fast HTML, CSS, JavaScript og lokale medier. Brug den fælles afspiller. Tilpas eller udvid komponentbiblioteket, når det gavner forklaringen. Giv sættet sin egen visuelle identitet.
6. Brug som standard [fælles syntaksfarver](components.md#syntaksfarver) til al kode, også korte udtryk, kommandoer og interaktive eksempler. Angiv sprog med `data-syntax`. Tjek læsbarheden på både baggrunden og de linjer, der fremhæves undervejs.

## Kontrol og udgivelse

- Opdatér én registrering pr. sæt. Kør `node scripts/slides.mjs thumbnails <slug>` og `node scripts/slides.mjs check` fra LUP. Hvis Playwright eller browseren mangler, brug `npm ci --prefix release-news` og `node release-news/node_modules/playwright/cli.js install chromium`. Gentag kontrollen efter rettelser.
- Kør `node scripts/slides.mjs code <slug>` for en oversigt over kodeblokke og korte udtryk på tværs af trinene. Læs oversigten igennem for dansk kode, og afprøv også output, der kræver input fra eleverne. Sammenhold navne, ruter og output med øvelser og facit. Kør eksemplerne, og kontrollér også de tilsigtede fejl efter en omdøbning.
- Afprøv det faktiske sæt i browseren, også i fuldskærm. Gennemgå trin, billeder og afsløringer i begge retninger. Tryk frem midt i en animation. Den skal straks nå slutbilledet og blive der. Tjek tilbage midt i en animation, genafspilning, første og sidste slide samt fravær af konsolfejl og afskåret indhold.
- Når fælles kode ændres, sammenlign berørte sæt før og efter. Udbred tekniske fejlrettelser automatisk efter test. Hold nyt design, tempo og klikrækkefølge adskilt, så de kun ændres i eksplicit valgte sæt.
- Kontrollér direkte link, login, galleri, slideoversigt og søgning. Tilføj eller opdatér det relevante opslag efter `api/Updates/README.md`. Ret fejl, og gentag kontrollerne. Udgiv ikke, hvis en nødvendig kontrol fejler eller de relevante filer ikke kan adskilles fra andres ændringer.
- Ved en bestilt oprettelse eller rettelse følger du LUPs automatiske udgivelse efter bestået kontrol, medmindre brugeren har bedt om fx en lokal prøve. Kontrollér igen kilde og mål. Commit kun relevante filer på LUPs `main` med egen Git-identitet, og push til `origin/main` uden force. Brug eksisterende autoriseret deployflow. Undgå dobbeltudgivelse ved tvivl om status.
- Kontrollér web og API mod den forventede version. Åbn `https://lup.dk/slides/<slug>/` med login og afprøv et centralt kliktrin. Kontrollér beskyttelsen uden login. Giv det direkte link og præcis status. Skeln mellem lokale tests, push og bekræftet udgivelse. Ved manglende adgang bevarer du arbejdet og oplyser, hvad der mangler.

## Installation på en ny maskine

Kør `node skills/html-slides/scripts/install.mjs` fra LUPs main-checkout med Node.js og Git. Det opretter personlige links til samme kilde for Codex og Claude Code. En ny session kan være nødvendig. Projektindgangene i LUP virker også uden global installation.

Mercantech/LUP og Mercantech/SQL-H1 genkendes på deres GitHub-remote. Tilføj eventuelt flere kendte fagprojekter som en JSON-liste med `ejer/repo` i `~/.lup-slides/projects.json`. Del aldrig lokale stier eller credentials i repoet.
