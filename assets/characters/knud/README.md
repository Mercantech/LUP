# Knud Kernal · Linux i igloen

[Knud Thompson Ritchie Tanenbaum Torvalds Kernal](https://lup.dk/characters/knud) skubber tastaturet over til eleven. Hans opfindelser laver lidt for meget larm, men han giver altid eleven tid til selv at finde fejlen. Igloen hedder `/home/knud`. Når nattevagten begynder, vender han kitlen på vrangen og bliver til **Natroden**. Vælg det fjerde portræt for at få hans første råd om brugerrettigheder.

Den hvide kittel, guldbrillerne, den gule halsklud og den sorte fjertop med hvid stribe går igen i billederne. Knud er en selvstændig pingvinfigur. Inspirationen til opfindelserne kommer fra Georg Gearløs, til den hemmelige identitet fra Darkwing Duck og til den tekniske nysgerrighed fra Linus Torvalds. Stregen bygger på brugerens eksempler fra ældre Anders And-blade. De to møder mellem Knud og Linus er fri fantasi. Den indbyggede Imagegen tegnede billederne ud fra det valgte design og referencerne. Profilen indeholder ingen kopier af de indsendte bladudklip eller fotoet.

## Fra Unix til Linux

Knuds mellemnavne følger en historie, som eleverne kan undersøge.

- **1969** · [Ken Thompson og Dennis Ritchie](https://computerhistory.org/profile/ken-thompson/) arbejder på Unix på Bell Labs. Ritchie udvikler også C.
- **1983** · [Richard Stallman annoncerer GNU](https://www.gnu.org/gnu/initial-announcement.html). Kør `ls --version` på Debian eller Ubuntu for at finde navnet på den værktøjspakke, som leverer programmet.
- **1987** · [Andrew S. Tanenbaum skriver om MINIX](https://research.vu.nl/ws/files/74102263/11021#page=9). Elever kan følge kildekoden, mens de lærer om operativsystemer.
- **1991** · [Linus Torvalds](https://computerhistory.org/profile/linus-torvalds/) begynder på Linux-kernen. Kør `uname -r` for at finde din kerneversion. Pingvinen hedder Kernal, og det engelske ord for kernen er kernel.

## De 95 motiver

| Materiale | Antal | Find det her |
| --- | ---: | --- |
| Portrætter | 4 | [Knud](../../../web/wwwroot/images/characters/knud/portrait.png), [Opfinderen](../../../web/wwwroot/images/characters/knud/opfinder.png), [NOOT NOOT!](../../../web/wwwroot/images/characters/knud/noot.png) og [Natroden](../../../web/wwwroot/images/characters/knud/natroden.png) |
| Emojis | 48 | [Reaktioner, ark og billedprompts](reactions.json) |
| Infografikker | 16 | [14 Linux-øvelser og 2 OS-lektioner](infographics/lessons.json) med [billedprompts og testmiljøer](infographics/prompts.md) |
| Scener | 6 | [To møder med Linus, en gående computer, nattevagt og to fester](../../../web/wwwroot/images/characters/knud/scenes) |
| Hjem | 2 | [Iglo og serverrum under isen](../../../web/wwwroot/images/characters/knud/home) |
| Fællesbilleder | 16 | [15 makkerpar og hele holdet ved igloen](../collaborations/knud-igloen.json) med [øvelser og løsningsforslag](../../../web/Characters/CharacterCollaborations.cs) |
| Animationer | 3 | [Ekko, temperatur og netværksforbindelse](../../../web/wwwroot/images/characters/knud/animations) |

[Prompterne til portrætter, scener, hjem og animationer](artwork.json) bruger samme grundfigur. [Kilderne til fællesbillederne](../collaborations/) har filnavne, der starter med `knud-`. Forhåndsvisninger, plakater og de seks tegnede ruder i hver animation tæller ikke som ekstra motiver.

## Brug i undervisningen

Begynd med kort 1 på en øvekonto på Ubuntu Server eller Debian. Følg `~/iglo/temperatur.csv` fra den første mappe til en systemd-brugertjeneste. De fiktive målinger er 21, 99 og 22 °C. Kontroller, hvad loggen siger om tidspunktet for målingen, og overvej, hvad man må måle igen for at bekræfte temperaturen. Kort 13–16 kræver en aktiv systemd-brugersession.

Hvert fællesbillede har sin egen øvelse. Fold klargøringen ud, og kør den én gang i samme Bash-terminal. Øvelserne bruger en selvstændig midlertidig mappe og et simuleret loguddrag. Der kræves hverken administratoradgang eller en aktiv temperaturtjeneste.

## Genopbygning

Brug Node.js, Sharp, FFmpeg og Chromium som beskrevet i [vejledningen til undervisningskortene](infographics/prompts.md). Kør fra repoets rod. Alle filer til drift ligger i repoet.

```powershell
npm install --prefix .tools/character-previews sharp@0.35.5
node scripts/prepare-knud.mjs
node scripts/register-knud-emojis.mjs
node scripts/prepare-character-emoji-assets.mjs --add-new
node scripts/prepare-knud-infographics.mjs
```

## Videnstjek

API-kommandoen vælger kun Knuds skabelon i den eksisterende serie. Kontrollér først, at den finder én entydig underviserejer og ét videnstjek med seks spørgsmål. Ved gentagelse genbruges udgivelsen.

```sh
dotnet Mercantec.Tech.Api.dll knowledge-checks publish-character knud --dry-run
dotnet Mercantec.Tech.Api.dll knowledge-checks publish-character knud
```
