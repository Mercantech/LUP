# SQL JOINs med Raymond

[Udforsk JOINs i minicaféen](https://lup.dk/sql/joins.html) med samme kunder og ordrer som på slides. Start med LEFT og RIGHT. Begge viser fire rækker, så bed eleverne pege på den række, der bliver skiftet ud. Gå derefter til [opgaven med ordre 13](https://lup.dk/sql/joins.html#mode=studio&step=5). Siden kan åbnes uden login og fungerer også som en [lokal HTML-fil](../../../web/wwwroot/sql/joins.html).

Vælg **Vis data** og **Kopiér SQL** for at køre eksemplet i PostgreSQL. [Kildefiler og kontrol af modellen](visualize/README.md) ligger sammen med undervisningsmaterialet.

Åbn [sættet med 33 slides](https://lup.dk/slides/sql-joins/) eller [oversigten](https://lup.dk/slides/sql-joins/oversigt). Lad klassen tegne et svar, før du trykker frem. Et ekstra tryk under bevægelse afslutter animationen. Brug venstre pil til at genskabe forrige trin.

## Forslag til en lektion

| Slides | Spørg klassen | Lyt efter |
| --- | --- | --- |
| [2–7](https://lup.dk/slides/sql-joins/#minicafeen) | Hvad forbinder ordre 10 og 12? | Anna står én gang i kundetabellen. To ordrer peger på hendes id. Af 12 mulige par matcher tre. |
| [8–14](https://lup.dk/slides/sql-joins/#inner-join) | Hvor bliver Clara og den anonyme ordre af? | INNER giver tre par. LEFT og RIGHT har de samme tre par, men hver sin fjerde række. FULL giver fem. |
| [15–20](https://lup.dk/slides/sql-joins/#uden-ordrer) | Hvor skal et krav om mindst to styk stå, hvis alle kunder skal med? | I ON. Sættes det i WHERE, bliver kun ordre 10 tilbage. |
| [21–22](https://lup.dk/slides/sql-joins/#tael-ordrer) | Har Clara nul eller én? | Én resultatrække, nul ordrer. Anna har to ordrer og tre varer. |
| [23–26](https://lup.dk/slides/sql-joins/#ordrekaeden) | Skal vi bevare alle kunder eller alle ordrer? | Vælg starttabel ud fra spørgsmålet. Et efterfølgende INNER JOIN kan fjerne en række fra et tidligere LEFT JOIN. |
| [27–30](https://lup.dk/slides/sql-joins/#to-roller) | Hvordan kan Annas to ordrer give fire par? | Hver ordre møder begge. Kravet `a.id < b.id` udelukker både samme ordre og spejlvendte par. |
| [31–33](https://lup.dk/slides/sql-joins/#vaelg-join) | Hvad ændrer sig, når Clara køber kaffe? | INNER får et ekstra match. I LEFT skifter Claras ordrefelt fra NULL til 14. |

På [slide 13](https://lup.dk/slides/sql-joins/#join-kort) kan du bruge klikkeren eller vælge **INNER**, **LEFT**, **RIGHT** og **FULL**. Vælg **Vis grupper** for at opdele rækkerne i kunder uden ordre, match og ordrer uden kunde. Vælg **Vis forbindelser** for at se linjerne igen.

Lad klassen forudsige, hvad der sker i **FULL**, når du ændrer **Kunde på ordre 13** fra **Ingen** til **Clara**. De to rækker med NULL bliver til ét match. Resultatet falder fra fem til fire rækker. Valget gælder kun på slide 13. Det bevares, når du går frem og tilbage. Vælg **Ingen** for at genskabe startdata.

Diagrammet virker også i den downloadede HTML-fil. I LUP åbner **Udforsk JOINs ↗** i afspillerens bundlinje hele øvelsen i en ny fane med de oprindelige data.

## Kør eksemplerne

Åbn [minicafe.sql](minicafe.sql) i en ny forbindelse til PostgreSQL. Kør fra `BEGIN` til og med de tre første `INSERT`-sætninger. Kør derefter én opgave ad gangen i samme forbindelse. Vent med ordre 14 til slide 32. Afslut med `ROLLBACK`.

Data følger SQL-H1, `web/public/forloeb/joins/assets/minicafe.sql`. Hver ordre har ét produkt og et antal. Ordre 13 har ingen tilknyttet kunde. I [ORDER BY med Raymond](https://lup.dk/slides/order-by/) starter klassen med de samme fire ordrer. Åbn [sorteringsøvelserne](../order-by/minicafe.sql) i en ny forbindelse.

## Videre læsning

I PostgreSQL 16 kan eleverne efterprøve [JOIN og filtrering](https://www.postgresql.org/docs/16/queries-table-expressions.html#QUERIES-JOIN), [EXISTS og NOT IN](https://www.postgresql.org/docs/16/functions-subquery.html), [COUNT og SUM](https://www.postgresql.org/docs/16/functions-aggregate.html) og [sortering med NULL](https://www.postgresql.org/docs/16/queries-order.html).
