# UptimeDaddy som driftsvejleder

Daniel har skabt det originale design af [UptimeDaddy](https://uptimedaddy.mercantec.tech/). De fire transparente figurark til undervisningsserien er tegnet med den indbyggede ImageGen med [det første LUP-motiv](../concepts/01-monitorering.png) som reference. Hvert ark læses fra venstre mod højre, øverste række først.

De danske læringsdiagrammer, eksempler og spørgsmål sammensættes med de illustrerede figurer i `scripts/prepare-uptimedaddy-infographics.mjs`. De 16 motiver bruger fiktive data. Hændelserne i UptimeDaddy og de separate loglinjer fra en applikation skal holdes tydeligt adskilt. De sidste fire kort bygger på visningerne i UptimeDaddys frontend under `pages/publicBoard`, `pages/incidents`, `pages/dashboardBuilder` og `molecules/monitorModal`.

## Genopbygning

Redigér tekster, spørgsmål og kilder i [lessons.json](lessons.json). Diagrammerne har faste eksempelværdier i [renderingsscriptet](../../../../scripts/prepare-uptimedaddy-infographics.mjs). Ret også diagrammet, hvis en værdi ændres i teksten.

Kør fra repoets rod med Node.js 24. Scriptet bruger Chromium fra `release-news` og samme Sharp-installation som Kamæleonens billedpakke.

```powershell
npm ci --prefix release-news
npm exec --prefix release-news -- playwright install chromium
npm install --prefix .tools/character-previews sharp@0.35.5
node scripts/prepare-uptimedaddy-infographics.mjs
```

Kørslen opdaterer det delte C#-katalog, kontrollerer diagramteksterne og lægger 16 PNG-originaler og 16 WebP-visninger i `web/wwwroot/images/characters/uptimedaddy/infographics/`. Følg derefter LUPs normale procedure for arkivering af PNG-originaler. Brug `--catalog-only`, hvis kun forklaringer eller kildelinks er ændret.

## Fælles prompt

Use case: identity-preserve. Produce a square 2 by 2 sprite sheet of FOUR isolated full-body poses of our same UptimeDaddy mascot for a series of educational data diagrams about systems monitoring. Use attached image as exact identity, body proportions and rendering reference. The character is a compact vivid green rounded rectangular server, emerald on top, lime-green lower casing with side panel lights and pale round symbol, opaque white glasses in black frames, red oval nose, curled black handlebar moustache, yellow-gold three-tip crown with balls on tips, black tie, little green arms with charcoal mitts and tiny charcoal boots. Keep the opaque glasses white, NO visible pupils, no visible mouth. Match his expressive pose, his dimensional sculpted highlights and original illustration style.
STRICT 2 by 2 sprite grid. FOUR equally sized invisible SQUARE tiles, ONE full character centered per quadrant, one pose per tile. The center of every tile is at 25% or 75% of canvas width and height. Preserve generous 10% transparent safety margins in EVERY cell. Absolutely no crossing or contact at the middle horizontal and vertical dividing lines. The entire figure, crown, both feet, both hands and each prop are fully visible. All figures face three-quarters toward the viewer's LEFT to present a lesson on their left. True transparent background only. No panels, no backgrounds, no dividers or lines, no ground or shadows, no words, no numbers, no labels, no watermarks, no logos or other characters. Replace the reference pose and tablet with the following objects and actions.

## Figurark 1 · Monitorering

Top left: raises a small glass hourglass of golden sand to inspect how long the service has worked. Top right: running sprinter timing himself with a chunky silver stopwatch. Bottom left: carefully listens to a miniature single server unit with a stethoscope. Bottom right: politely holds up two little square traffic paddles, one green check mark and one red X.

## Figurark 2 · Logning

Top left: reads from a thick dark-green leather logbook with gold-trimmed cream pages and red ribbon bookmark. Top right: separates two colorful index cards to sort them into a blue filing box. Bottom left: compares two different miniature analog clocks with blue and yellow rims, same time on clocks. Bottom right: kneeling as a detective, using a magnifying glass to follow a line of three little charcoal footprints to his left.

## Figurark 3 · Drift

Top left: raising a brass handbell for an alarm. Top right: speaking calmly into a vintage wireless walkie-talkie. Bottom left: holding a long, drooping, detached blue network patch cable with both ends visible, inspecting one plug. Bottom right: standing with one foot on a small dark server, holding a steaming white coffee cup in his other hand, green LED glows in the server.

## Figurark 4 · UptimeDaddy

Top left: looking through a brass telescope with a blue glass front, looking toward viewer's left. Top right: holds up a landscape tablet containing just three status rows with two green dots and one red, other hand points to the red dot. Bottom left: leaning in to point with a pencil to a red warning triangle on a small yellow clipboard. Bottom right: a proud welcoming gesture with open palm and a little navy-blue flag depicting a bright white check mark billowing above his other hand.
