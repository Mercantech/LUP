# Minicaféens interaktive JOIN-øvelse

LUP serverer `web/wwwroot/sql/joins.html` som én selvstændig fil. Visualize Studio 4.0 leverer Engine C, styringen af trinnene og kildevisningen. Den danske brugerflade og den rene model ligger her. Genbrug de uændrede kildedata fra [minicafe.sql](../minicafe.sql), opgave 3. Værdien 0 i kontrollen for ordre 13 betyder NULL i SQL.

## Test

Kør fra roden af LUP med Node 24 eller nyere.

```powershell
node --test docs/slides/sql-joins/visualize/model.test.mjs tests/slides-sql-joins.test.mjs
```

`cases.json` indeholder resultater kørt i PostgreSQL 16.16 og kontrolleret i SQLite 3.45.1. Brug de fire forespørgsler fra opgave 3, først med de oprindelige data og derefter med henholdsvis 1, 2 og 3 som `customer_id` på ordre 13. Bevar sorteringen i SQL. Facit skal komme fra databasen, så en fejl i modellen ikke også påvirker testen.

## Byg undervisningssiden igen

Brug en separat, lokal kopi af [Visualize](https://github.com/Aaryan1524/Visualize/tree/b4811cfd3c1b7ebb3907979a22be6879c86052d2) i `.tools/join-v`. Skillen forudsætter filerne under `examples/studio/sql-joins` i sin egen mappe. Herfra læser bygget LUPs originale pixel-logo. Du skal kun bruge værktøjerne, når du ændrer øvelsen.

```powershell
git clone --filter=blob:none --sparse https://github.com/Aaryan1524/Visualize.git .tools/join-v
git -C .tools/join-v checkout b4811cfd3c1b7ebb3907979a22be6879c86052d2
git -C .tools/join-v sparse-checkout set scripts src references domains trust
npm --prefix .tools/join-v install --ignore-scripts --no-audit --no-fund
$lesson = ".tools/join-v/examples/studio/sql-joins"
New-Item -ItemType Directory -Force $lesson | Out-Null
Copy-Item docs/slides/sql-joins/visualize/* -Destination $lesson
node "$lesson/build.mjs" --no-voice
node .tools/join-v/scripts/check-studio.mjs .tools/join-v/dist/sql-joins.html --evidence --shots "$lesson/shots"
```

Læs kilderne i `evidence.json` igen ved faglige ændringer. Kildefiler til kontrol ligger lokalt i `.sources` efter Visualizes vejledning. PostgreSQL-uddragene er baseret på dokumentationen med HTML-tags fjernet, HTML-entiteter afkodet og mellemrum samlet. Kilden `cafe.txt` er den oprindelige SQL-fil. Gem kildeudtræk og lokale kontrolrapporter uden for Git.

Kontrollér layout, opgave og de kopierede forespørgsler. Når kontrollen er færdig, kopier den gennemgåede `.tools/join-v/dist/sql-joins.html` til `web/wwwroot/sql/joins.html` uden at ændre linjeskift. HTML-filen indeholder licenser for Visualize, Manrope og IBM Plex Mono.

Samme byg leverer `.tools/join-v/dist/join-visual.js` med modellen og Engine C til slide 13. Kopiér den til `api/Slides/sql-joins/join-visual.js` ved ændringer i diagrammet eller modellen. Selve præsentationen styrer knapper, trin og resultattabel i `demo.js`. Afspillerens isolerede dokument og offlineudgaven kræver ingen eksterne kald. Kør de to testfiler ovenfor, og opdatér miniaturebilledet med `node scripts/slides.mjs thumbnails sql-joins`.
