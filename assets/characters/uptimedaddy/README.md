# UptimeDaddy, kongen af oppetid

**Daniel har skabt det originale design af [UptimeDaddy](https://uptimedaddy.mercantec.tech/).** [LUPs karakterprofil](https://lup.dk/characters/uptimedaddy) viser hans rolle som vejleder i monitorering, logning og drift.

Fra Driftsslottet følger han en fejl hele vejen fra den første alarm til det øjeblik, hvor en kunde igen kan bestille syltetøj hos Bilbo Backend. Eleven kan arbejde med måledata, finde en hændelse i UptimeDaddy og sammenligne den med den overvågede tjenestes egen log. Eksemplerne bruger fiktive data.

## Materialer

| Motiver | Antal | Kilder |
| --- | ---: | --- |
| Portrætter | 4 | [De tre første billeder](concepts/README.md) og [portrættet på profilen](../../../web/wwwroot/images/characters/uptimedaddy/portrait.png) |
| Emojis | 48 | [Reaktioner og billedprompts](reactions.json) |
| Undervisning | 16 | [12 generelle emner og 4 om platformen](infographics/lessons.json) med [billedkilder](infographics/prompts.md) |
| Scener | 6 | Nattevagt, arkiv, netværkskabel, kaffe, Fancy Friday og Hawaii-onsdag |
| Hjem | 2 | Broen og tronsalen i Driftsslottet |
| Fællesbilleder | 15 | [Ét møde med hver af de 14 andre karakterer og ét gruppebillede](../collaborations/uptimedaddy-driftsslottet.json) |
| Animationer | 3 | Svartid, fejlsøgning og genetablering af driften |

Den indbyggede ImageGen har tegnet figurerne ud fra den originale maskot og de første LUP-motiver. Se [prompterne til portræt, miljøer og animationer](artwork.json) og de tilhørende filer i [fællesgalleriet](../collaborations/). De 91 stillbilleder tælles kun én gang. WebP, animationernes plakater og mindre udgaver af det samme billede er ikke selvstændige motiver.

## Genopbygning

Kør fra repoets rod med Node.js, Sharp og FFmpeg. GIF-filerne tager udgangspunkt i seks tegnede situationer pr. animation på et ark i 1536 × 1024 px. Hver af de seks ruder er 512 × 512 px. Tidslinjen viser dem i 3,75 sekunder med korte ophold, så eleverne kan følge forløbet. Kataloget og de optimerede billeder ligger i repoet og kræver ingen generering ved udrulning.

```powershell
npm install --prefix .tools/character-previews sharp@0.35.5
node scripts/prepare-uptimedaddy.mjs
node scripts/register-uptimedaddy-emojis.mjs
node scripts/prepare-character-emoji-assets.mjs --add-new
```

[Infografikkerne har deres egen vejledning](infographics/prompts.md). Profilen, gallerierne og de seks quizspørgsmål kontrolleres med karakter-, emoji- og videnstjektestene i web- og API-projekterne.

## Videnstjek

API'ets administrationskommando tilføjer kun den valgte karakter til en eksisterende serie med én entydig underviserejer. Kontrollér først resultatet med `--dry-run`. Kommandoen genåbner ikke lukkede udgivelser. Ved første udgivelse forventes ét nyt videnstjek med seks spørgsmål.

```sh
dotnet Mercantec.Tech.Api.dll knowledge-checks publish-character uptimedaddy --dry-run
dotnet Mercantec.Tech.Api.dll knowledge-checks publish-character uptimedaddy
```
