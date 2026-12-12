# Knud Kernal i terminalen

Der er 14 Linux-kort og to kort om operativsystemer. Kort 6 viser samspillet mellem kommandofortolker, program og kerne. Kort 8 viser, hvordan operativsystemet afgør adgangen til en fil gennem mapperne i stien. De sidste fire kort følger Natroden på nattevagt.

Tekster, spørgsmål, kommandoer og faglige kilder findes i [lessons.json](lessons.json). Diagrammerne med de viste eksempelværdier findes i [renderingsscriptet](../../../../scripts/prepare-knud-infographics.mjs). Hvert figurark læses fra venstre mod højre, øverste række først. ImageGen tegnede figurerne ud fra det godkendte portræt af Knud på de første tre ark og portrættet af Natroden på det sidste ark.

## Afprøvning

Kør i rækkefølge fra første kort på en almindelig brugerkonto i Bash. Vælg en tom øvekonto, hvis der i forvejen er en mappe med navnet `iglo` eller en tjeneste med navnet `knud-temperatur.service`. Fra kort 13 skal brugeren have sin egen aktive systemd-session. Ingen af øvelserne kræver sudo.

| Miljø | Afprøvet | Resultat |
| --- | --- | --- |
| Ubuntu 26.04 LTS under WSL med systemd | Kort 1–16 på en almindelig konto med midlertidigt HOME | Første start fejlede som planlagt med en manglende maal.sh. Efter genstart viste filen fire linjer og en ny UTC-tid. Status var active (exited). Tjenesten blev stoppet. |
| Ubuntu 24.04.5 LTS i Docker | Kort 1–12 og målescriptet fra kort 15 | Tre startlinjer, én afvigelse, rettighed 600 og ens kontrolsummer. Scriptet skrev en ny linje. |
| Debian GNU/Linux 13 i Docker med procps | Kort 1–12 og målescriptet fra kort 15 | Brugeren knud arbejdede i /home/knud/iglo. Samme resultater som i Ubuntu. Debian-basisbilledet trixie-slim manglede procps, før testsessionen blev klargjort. |

De to Docker-miljøer kørte uden systemd-brugersession. Tjenestestyring og journal blev kun afprøvet på Ubuntu under WSL. De fiktive tidsstempler og temperaturer på kortene er undervisningsdata.

## Genopbygning

Kør fra repoets rod med Node.js 24. Scriptet bruger Chromium fra `release-news` og samme Sharp-installation som UptimeDaddys billedpakke.

```powershell
npm ci --prefix release-news
npm exec --prefix release-news -- playwright install chromium
npm install --prefix .tools/character-previews sharp@0.35.5
node scripts/prepare-knud-infographics.mjs
```

Scriptet opdaterer det delte C#-katalog, kontrollerer diagramteksterne og lægger 16 PNG-originaler og 16 WebP-visninger i `web/wwwroot/images/characters/knud/infographics/`. Følg derefter LUPs normale procedure for arkivering af PNG-originaler. Brug `--catalog-only`, hvis kun forklaringer eller kildelinks er ændret.

## Fælles prompt til ark 1–3

Use case: identity-preserve. Produce ONE square 2 by 2 sprite sheet of FOUR isolated FULL-BODY character illustrations for teaching Linux. The attached image is the authoritative appearance of our own Knud Kernal. Keep his recognizable facial anatomy, proportions, silhouette, colours and exact warm vintage midcentury printed comic look. An eccentric, slender and tall older penguin inventor: a great wild swept-up black mane with one white streak, two enormous bushy pointed white eyebrows, tiny round wire gold spectacles balancing low on his long orange beak, black flipper hands, yellow knotted neckerchief with flying ends, royal blue buttoned waistcoat, white lab coat with orange lining, red screwdriver in its breast pocket and big orange webbed feet. Expressive pupil glances, feathers and flaring coat. Clean bold black variable-width brush contours and fine, subtle warm halftone ink dots inside forms. Keep all white ink sections of body and lab coat opaque. NOT 3D. Exactly two flippers, two feet per penguin. No other character.
STRICT layout: FOUR invisible SQUARE tiles, one complete little full-body drawing centered in each quadrant. The center of every tile is at 25% or 75% of canvas width and height. Leave a generous 12% of transparent air around every drawing. Nothing may cross the centre vertical or horizontal axis. Do not cut the hair, eyebrows, flippers, coat, feet, or props. Transparent RGBA background, no ground, no drop shadows, no scenes, no borders, no gridlines, no logo, no text, no speech bubbles. Most of the poses should turn towards viewer's left where the lesson diagram will go. Replace the green machine and pose in the reference with each tile's new action below. Distinct acting per pose, same exact character throughout.

## Figurark 1 · Terminal

Top left: welcoming his pupils to his home, holding a tiny toy igloo in his palm and presenting its entrance. Top right: skipping along with a large manila file folder under a flipper, other flipper points ahead. Bottom left: carefully copies a temperature reading from a bright red thermometer on a clipboard with a yellow pencil. Bottom right: reading the very end of a long narrow curling cream paper printout through his little glasses, eyebrows raised, little black dashes on paper, no letters.

## Figurark 2 · Data og adgang

Top left: A reading of 99 degrees on his red thermometer surprises him! He recoils with the upper part of his beak extending into a funny orange trumpet with a wide round dark opening, spectacles flying a little off his beak in comic shock. Top right: he opens a small teal retro tabletop computer and peeks into it, pointing out a golden processor chip. Bottom left: he carefully turns a large brass key in a chunky blue padlock. Bottom right: standing with open hands, compares two brass keys of different sizes, his head tilted in concentration.

## Figurark 3 · Administration

Top left: holds up two identical miniature logbooks with equally matching mint bindings, one in each flipper, comparing the covers. Top right: staggers comically under a tall stack of old silver hard drives in his arms. Bottom left: he squints at the tool inside an open small brown postal parcel, a silver wrench peeking out. Bottom right: lifts a stopwatch to time one running red clockwork alarm clock with little mechanical wind-up feet.

## Figurark 4 · Serverdrift med Natroden

Create a square 2 by 2 sprite sheet with four isolated full-body drawings of our original Natroden the masked penguin, directly using the attached picture as the exact reference of him. HARD identity lock: same small round golden spectacles, BLACK DOMINO MASK that surrounds his eyes, wild swept black hair with one white streak, enormous white bushy eyebrows, orange beak, black flipper hands, orange webbed feet, gold buttons, full midnight petrol blue suit, high collar, long petrol cape with glowing bright orange lining, leather toolbelt with a red screwdriver, yellow scarf, same confident smile. Keep exact midcentury printed comic quality, warm light paper tones, bold black tapered brush strokes, fine subtle tiny halftone dots.
ONLY FOUR isolated full figures in perfect 2x2 square grid one per quadrant. Center each figure in its quadrant. Nothing touches grid lines or center axis. Generous transparent margins in all cells. Show ALL of each head, cape, feet, hands and props. NO grid lines, no borders, no scenery, no ground, no moon, no stars, no ethernet cable, no shadow. Actual transparent background. No text or branding at all.
Top left: in a powerful pose pushing a small red switch lever controlling a tiny desktop switch box, leaning into it. Top right: detective pose reading a roll of paper through a large brass magnifying glass in a crouch. Bottom left: diligently fixes a small mint terminal with a red screwdriver while bending forward. Bottom right: proud hero pose holding an upright red thermometer next to a fresh paper ticket with one green check mark, cape swept behind.
