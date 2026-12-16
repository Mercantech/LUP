# Komponenter og filformat

## Struktur

Angiv undervisningssproget i dokumentets `lang`-attribut. Brug normalt `lang="da"` i LUP. Skabelonen her viser et engelsksproget eksempel.

Se `api/Slides/sql-joins/` og `api/Slides/order-by/` for to forskellige designs med samme tabelkomponent. Et sæt i `api/Slides/<slug>/` har `index.html`, `style.css`, evt. `demo.js` og `assets/`. Brug stabile id’er og slugs med små ASCII-bogstaver, tal og enkelte bindestreger. `shared` er reserveret. Hold filnavne enkle og uden mellemrum.

```html
<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <title>Sorting</title>
  <link rel="stylesheet" href="../shared/base.css">
  <link rel="stylesheet" href="style.css">
</head>
<body>
  <main id="stage">
    <section data-slide id="sorting" data-title="Which rows move?" data-steps="1">
      <h1>Which rows move?</h1>
      <div class="customers"></div>
    </section>
  </main>
  <script src="../shared/components/table.js"></script>
  <script src="demo.js"></script>
  <script src="../shared/navigation.js"></script>
</body>
</html>
```

Scenen er 1600 × 900. Hold de nederste 50 pixels fri til navigation. Angiv lokale medier som `<img src="assets/..." alt="...">` i HTML. Brug relative `href` og `src` i eget sæt eller `../shared/`. LUP henter de beskyttede filer og samler dem i afspilleren. Undgå eksterne kald, dynamiske filstier, imports, CSS-`url()` og afhængigheder til fagprojektet ved visning.

## Sprog i kode

Skriv alle programmeringseksempler på engelsk, uanset undervisningssproget. Brug fx `Cart`, `quantity`, `GetStockAsync`, `GET /products/42` og `"Out of stock"`. Det gælder også filnavne, SQL-tabeller og kolonner, JSON-felter, HTML- og Razor-tekst i eksemplerne, kommandolinjer, fejlbeskeder og forventet output. Brug engelske navne og kommentarer i sættets egen kildekode.

Behold dansk i selve præsentationens elevtekst, knapper og tilgængelighedstekst. Skriv fx “Hvordan ændrer feltet `quantity` sig?” Bevar eksisterende slide-id’er og links. Hvis et eksternt API eller en database bruger faste navne, så brug en engelsksproget øvemodel med en tydelig kobling til originalen. Kontrollér, at den viste kode passer til den model, eleverne kører.

## Syntaksfarver

Brug de fælles lokale filer i alle sæt med kode. Tilføj CSS i `head` efter `base.css` og scripts før `demo.js` og `navigation.js`.

```html
<link rel="stylesheet" href="../shared/components/syntax.css">
<script src="../shared/components/syntax.js"></script>
<!-- Also include this script for HTML or Razor examples. -->
<script src="../shared/components/razor.js"></script>
<!-- Include this script for Dockerfiles or Compose YAML. -->
<script src="../shared/components/containers.js"></script>
```

Angiv sproget på kodeblokken eller det korte udtryk. Brug `csharp`, `sql`, `http`, `json`, `shell`, `python`, `html`, `razor`, `dockerfile` eller `yaml`. Brug kun `text` til ufarvet indhold som filstier, rå logtekst og betjeningsfelter inde i kode. Opdel blandede eksempler i elementer med hvert sit sprog. HTTP med en JSON-krop kan stå samlet.

```html
<pre data-syntax="csharp" data-syntax-theme="dark"><code>var rows = await db.Orders.<mark>ToListAsync</mark>();</code></pre>
<p>Which rows match <code data-syntax="sql">WHERE city = 'Viborg'</code>?</p>
<pre data-syntax="dockerfile"><code>FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build</code></pre>
<pre data-syntax="yaml"><code>services:
  web:
    image: loandesk:${TAG:-v2}</code></pre>
```

Farverne passer som udgangspunkt til en lys baggrund. Brug `data-syntax-theme="dark"` på mørke flader og `data-syntax-theme="light"` på lyse markeringer i dem. Hvis en markering skifter baggrund ved klik, så skift også `color-scheme` i den aktive CSS-regel. Behold `mark` og kliktrin til at vise, hvad eleverne skal følge.

Afspilleren farver automatisk efter hvert `renderStep`. Ved ændringer mellem trin, fx i en øvelse, skal du sætte eksemplets `textContent` og kalde `SlideSyntax.highlight(element)` på det opdaterede område. Udvid det fælles bibliotek og dets test ved nye sprog. Kør `node --test tests/slides-syntax.test.mjs tests/slides-containers.test.mjs` ved ændringer i farvningen.

## Trin og tabeller

Et langt sæt kan bruge en knap som `<button type="button" data-slide-jump="sorting">Sorting</button>` til at gå direkte til et kapitels første trin. Brug et eksisterende slide-id som mål. Afprøv også knappen i offlineudgaven.

En knap med `data-slide-step="2"` vælger trin 2 på det aktuelle slide. Brug et nulbaseret trin inden for slidets `data-steps`. Afspilleren opdaterer tælleren og fortsætter fra valget med klikkeren.

`data-steps` er antal ekstra tryk efter startbilledet. Værdien `1` giver trin 0 og 1. `window.renderStep` modtager det aktive element `slide`, et nulbaseret slideindeks `index`, et nulbaseret trin `step` samt `animate`. Tegn hele trinnets sluttilstand deterministisk, også når man går tilbage. Brug CSS-animationer eller Web Animations API til overgangen, respekter reduceret bevægelse og undgå timere, der kan afsløre næste svar.

```js
window.renderStep = ({ slide, step, animate }) => {
  if (slide.id !== "sorting") return;
  const rows = [[1, "Anna"], [2, "Bo"], [3, "Clara"]];
  if (step === 1) rows.reverse();
  const anna = rows.findIndex(([id]) => id === 1);
  SlideTable.draw(slide.querySelector(".customers"), {
    title: "customers", suffix: step ? "DESC" : "ASC",
    columns: ["id", "name"], rows, marks: [anna],
    emphasis: [1], animateRows: [anna], animate
  });
};
```

`shared/components/table.js` erstatter indholdet i værten med en semantisk tabel og returnerer den. `marks` og `animateRows` er rækkeindekser. `emphasis` er kolonneindekser. Alle tre starter ved nul. Brug JavaScript-værdien `null` til SQL-værdien `NULL`. Definér sættets udseende i CSS med `.slide-table`, `.is-marked`, `.is-key` og `.is-null`.

Nye fælles komponenter lægges i `api/Slides/shared/components/`. Tilføj et kort brugseksempel her. Bevar eksisterende standardadfærd, og lad sættet vælge nye visuelle varianter.

## Gitmejsens tavler

De to Git-sæt bruger `shared/components/workshop.css` og `workshop.js`. Indlæs dem kun i sæt med samme tavleopbygning. Se `git-branches/index.html` for eksempler. `data-when="2"` viser indhold på trin 2, og `data-phase="2"` fremhæver en række på det trin. En `.challenge` har svar med `data-reply` og ét med `data-correct`. Første trin er frit, og næste trin viser facit.

Et lokalt øvelsesscript kan definere `window.renderWorkshop(context)` før `workshop.js`. Det kaldes kun på slides med `<div class="workbench" data-workshop></div>`. Hold frie forsøg adskilt pr. kliktrin, så den foregående tilstand kan genskabes.

## Katalog

Redigér JSON-listen i `api/Slides/catalog.json`. Brug én entydig `slug` pr. sæt, en præcis `title`, `subject`, `level`, `description` og en liste `keywords` med relevante fagbegreber og karakterer.

Angiv de medvirkende karakterer i `characterSlugs` med deres id'er fra `web/Characters/CharacterCatalog.cs`. Brug fx `"characterSlugs": ["bilbo", "raymond"]`, så et fælles sæt vises på begge profiler. Udelad feltet på sæt uden karakterer. Et søgeord som Docker gør ikke i sig selv hvalen til medvirkende.

Kør `node scripts/slides.mjs thumbnails <slug>`. Værktøjet udfylder `cover` og `slides` med `id`, `title` og `thumbnail` fra dokumentrækkefølgen. Medtag de genererede WebP-filer i `previews/`. Standardbilledet er trin 0. Brug fx `data-preview="1"` på en sektion, hvis første tryk gør emnet tydeligere uden at afsløre facit.
