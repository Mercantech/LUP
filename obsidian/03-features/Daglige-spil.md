---
type: feature
status: active
tags:
  - lup
  - spil
---

# Daglige spil

Find **Dagens Wordle**, **Dagens ord** og **Taljagt** under [Spil](https://lup.dk/games). Du kan se dagens udfordring uden login. Log ind for at spille en officiel runde og gemme dine resultater.

## Dagens ord

Gæt fagbegrebet ud fra dagens karakters ledetråd. Bogstavfelterne viser, hvor langt ordet er. Du har tre gæt på hele ordet og kan åbne to ekstra ledetråde, der også afslører bogstaver. Når runden er færdig, kan du læse ordets betydning og et eksempel på, hvordan det bruges.

## Taljagt

Bilbo Backend og Kamæleonen skiftes til at være vært. Kombinér mindst to af de seks talbrikker med plus, minus, gange, division og parenteser. Hver brik kan bruges én gang, også når to brikker viser samme tal. Alle mellemresultater skal være hele tal på mindst nul. Du kan prøve regnestykker, inden du afslutter med ét officielt svar. Rammer du målet, får du 100 point. Ellers falder pointene med afstanden til målet. Efter runden vises en mulig løsning.

## Dage i træk og emblemer

På spiloversigten kan du følge dagens runder. Hvert spil tæller sine egne dage. Når du gennemfører en officiel runde, tæller dagen med, uanset om du vinder eller taber. Du kan fortsætte gårsdagens stime frem til dansk midnat. Springer du en hel dag over, begynder næste gennemførte runde en ny stime.

For hvert spil kan du optjene fem emblemer ved **100, 250, 365, 500 og 1.000 dage i træk**. Din rekord afgør, hvilke emblemer du har optjent. Tidligere gennemførte runder tæller med, og du beholder hvert emblem, når du starter en ny stime. Du kan se, hvor mange dage du mangler til næste emblem. [Se alle badgekrav](https://lup.dk/badges).

## Historik og ranglister

Åbn **Historik og ranglister** fra Spil eller et dagligt spil. Din private historik viser afsluttede runder, point, sejre og streaks. Den viser også antal forsøg, brugte ledetråde eller afstand til målet, afhængigt af spillet.

Ranglisterne samler point for hver dag, uge eller måned efter dansk tid. Ugen starter mandag. Vælg alle frivillige deltagere i LUP eller et hold, du har adgang til. Spillere med lige mange point deler placeringen.

Du vælger selv, om dit LUP-visningsnavn og dine point må vises på ranglisterne. Samtykket gælder alle daglige spil, både på dit hold og fælles i LUP, og kan til enhver tid slås fra. Din private historik er tilgængelig uanset dit valg.

Wordle giver 60 point ved første rigtige gæt og 10 færre pr. ekstra forsøg. Dagens ord giver 60 ved første rigtige gæt, 20 færre pr. ekstra gæt og 5 færre pr. åbnet ledetråd. En runde uden løsning giver 0 point i begge ordspil. Taljagt trækker afstanden til måltallet fra 100 point med 0 som minimum.

## Tilføj et dagligt spil

Registrér spillets nøgle, titel, ikon og pointregler i `DailyGameProgressCatalog`. Kataloget opretter automatisk spillets fem emblemer. Tilslut spillets officielle runder til `DailyGameProgressService`, så oversigten kan vise dagens status og rekorden. Lad spillets egen logik håndtere handlinger og facit, og lad den fælles oversigt stå for historik, perioder, streaks, holdadgang og rangering.

Se også [Dagens Wordle](./Dagens-Wordle.md) og [issue #96](https://github.com/Mercantech/LUP/issues/96).
