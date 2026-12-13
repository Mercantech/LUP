---
name: html-slides
description: Byg eller ret klikstyrede præsentationer til LUP Slides. Brug den ved almindelige præsentationsbestillinger i Mercantech/LUP og kendte undervisningsprojekter som Mercantech/SQL-H1. I andre projekter kun ved eksplicit valg af LUP Slides eller html-slides. Respektér et udtrykkeligt valg af et andet format.
---

# LUP Slides

Skriv altid alle kodeeksempler på engelsk, også kommentarer, strenge, output og øvelseskode. Undervisningen er som udgangspunkt på dansk.

Læs den fælles [arbejdsgang](../../../skills/html-slides/SKILL.md) relativt til denne indgangs fysiske mappe. Ved et personligt link kan du finde vejledningen med følgende kommando, hvor argumentet er mappen med denne fil.

```sh
node -e "console.log(require('node:path').resolve(require('node:fs').realpathSync(process.argv[1]), '../../../skills/html-slides/SKILL.md'))" "<entry-directory>"
```

Brug den fælles vejlednings mappe til scripts og referencer. Kør først dens `scripts/route.mjs` fra brugerens oprindelige arbejdsprojekt. Følg arbejdsgangen én gang, også når både den globale og lokale indgang findes.
