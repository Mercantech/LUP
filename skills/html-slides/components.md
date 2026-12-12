# Komponenter og filformat

## Struktur

Se `api/Slides/sql-joins/` og `api/Slides/order-by/` for to forskellige designs med samme tabelkomponent. Et sæt i `api/Slides/<slug>/` har `index.html`, `style.css`, evt. `demo.js` og `assets/`. Brug stabile id’er og slugs med små ASCII-bogstaver, tal og enkelte bindestreger. `shared` er reserveret. Hold filnavne enkle og uden mellemrum.

```html
<!doctype html>
<html lang="da">
<head>
  <meta charset="utf-8">
  <title>Sortering</title>
  <link rel="stylesheet" href="../shared/base.css">
  <link rel="stylesheet" href="style.css">
</head>
<body>
  <main id="stage">
    <section data-slide id="sortering" data-title="Hvem flytter sig?" data-steps="1">
      <h1>Hvem flytter sig?</h1>
      <div class="kunder"></div>
    </section>
  </main>
  <script src="../shared/components/table.js"></script>
  <script src="demo.js"></script>
  <script src="../shared/navigation.js"></script>
</body>
</html>
```

Scenen er 1600 × 900. Hold de nederste 50 pixels fri til navigation. Angiv lokale medier som `<img src="assets/..." alt="...">` i HTML. Brug relative `href` og `src` i eget sæt eller `../shared/`. LUP henter de beskyttede filer og samler dem i afspilleren. Undgå eksterne kald, dynamiske filstier, imports, CSS-`url()` og afhængigheder til fagprojektet ved visning.

## Trin og tabeller

`data-steps` er antal ekstra tryk efter startbilledet. Værdien `1` giver trin 0 og 1. `window.renderStep` modtager det aktive element `slide`, et nulbaseret slideindeks `index`, et nulbaseret trin `step` samt `animate`. Tegn hele trinnets sluttilstand deterministisk, også når man går tilbage. Brug CSS-animationer eller Web Animations API til overgangen, respekter reduceret bevægelse og undgå timere, der kan afsløre næste svar.

```js
window.renderStep = ({ slide, step, animate }) => {
  if (slide.id !== "sortering") return;
  const rows = [[1, "Anna"], [2, "Bo"], [3, "Clara"]];
  if (step === 1) rows.reverse();
  const anna = rows.findIndex(([id]) => id === 1);
  SlideTable.draw(slide.querySelector(".kunder"), {
    title: "customers", suffix: step ? "DESC" : "ASC",
    columns: ["id", "name"], rows, marks: [anna],
    emphasis: [1], animateRows: [anna], animate
  });
};
```

`shared/components/table.js` erstatter indholdet i værten med en semantisk tabel og returnerer den. `marks` og `animateRows` er rækkeindekser. `emphasis` er kolonneindekser. Alle tre starter ved nul. Brug JavaScript-værdien `null` til SQL-værdien `NULL`. Definér sættets udseende i CSS med `.slide-table`, `.is-marked`, `.is-key` og `.is-null`.

Nye fælles komponenter lægges i `api/Slides/shared/components/`. Tilføj et kort brugseksempel her. Bevar eksisterende standardadfærd, og lad sættet vælge nye visuelle varianter.

## Katalog

Redigér JSON-listen i `api/Slides/catalog.json`. Brug én entydig `slug` pr. sæt, en præcis `title`, `subject`, `level`, `description` og en liste `keywords` med relevante fagbegreber og karakterer.

Angiv de medvirkende karakterer i `characterSlugs` med deres id'er fra `web/Characters/CharacterCatalog.cs`. Brug fx `"characterSlugs": ["bilbo", "raymond"]`, så et fælles sæt vises på begge profiler. Udelad feltet på sæt uden karakterer. Et søgeord som Docker gør ikke i sig selv hvalen til medvirkende.

Kør `node scripts/slides.mjs thumbnails <slug>`. Værktøjet udfylder `cover` og `slides` med `id`, `title` og `thumbnail` fra dokumentrækkefølgen. Medtag de genererede WebP-filer i `previews/`. Standardbilledet er trin 0. Brug fx `data-preview="1"` på en sektion, hvis første tryk gør emnet tydeligere uden at afsløre facit.
