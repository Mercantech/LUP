# Normalformer med Raymond

[Start præsentationen](https://lup.dk/slides/normalformer) eller [vælg en slide](https://lup.dk/slides/normalformer/oversigt). Et tryk midt i en bevægelse afslutter den. Vent på klassens bud, før du trykker igen.

## Gennemgang

| Slides | Spørg klassen | Lyt efter |
| --- | --- | --- |
| 1–7 | Hvor mange steder skal Anna flytte? | Tre linjer, to boner og kun én aktuel by. |
| 8–14 | Hvornår er en række entydig? | Højst én linje pr. vare pr. bon er en forretningsregel. Uden den kan vi få brug for et linjenummer. |
| 15–19 | Er et ekstra id nok til at nå 2NF? | Alle kandidatnøgler tæller. Varenummeret alene bestemmer varenavnet. |
| 20–24 | Hvorfor er en bon med en enkelt nøgle stadig et problem? | Kundens by afhænger af kunden. En historisk leveringsby kan tilhøre en bestemt levering. |
| 25–30 | Hvornår genskaber et JOIN det oprindelige ark? | Fire korrekte linjer. Det forkerte JOIN danner desuden parrene (10, 2), (12, 1) og (12, 3). |
| 31–36 | Hvilke regler kan vi kontrollere lokalt? | Fordybelse om BCNF, uafhængige valg og trepartsaftaler. |
| 37–40 | Kan eleverne forklare hver pil i en ny tabel? | Lad to elever tegne hver sin opdeling og derefter prøve hinandens med data. |

Til en kortere H1-time kan du gå fra [bonens total](https://lup.dk/slides/normalformer#bon-total) direkte til [klasseopgaven](https://lup.dk/slides/normalformer#proeve).

## Vis det i PostgreSQL

Kør [minicafe.sql](minicafe.sql) i en ny PostgreSQL-session. Filen opretter midlertidige tabeller og et view, gennemfører eksemplerne og ruller til sidst transaktionen tilbage. Ved en trinvis gennemgang skal du bruge samme forbindelse hele vejen. Spørg før prisændringen, om bon 10 ændrer sig. Den oprindelige pris er 78,50 kr. Dagens menukort ville give 82,50 kr.

## Fagligt grundlag

Forløbet udvider minicaféen i Mercantech/SQL-H1. Navne og varenumre følger `web/public/forloeb/joins/assets/minicafe.sql`. Menupriserne og flytteeksemplet bygger på `content/seeds/shop.sql`, `content/lessons/relations-04-normalization.md` og `content/lessons/relations-06-tradeoffs.md`. Vi bruger kun registrerede kunder, indfører en bon med flere linjer og lader Anna få rabat på bon 12. Det gør købsprisen synlig som en selvstændig oplysning.

- [University of Waterloo om kandidatnøgler og 2NF](https://student.cs.uwaterloo.ca/~cs346/1259/course/slides/Week09-01-Databases.pdf#page=19)
- [Cornell University om 3NF, BCNF og bevarelse af afhængigheder](https://www.cs.cornell.edu/courses/cs432/2006fa/slides/2006-11-06-NormalForms.pdf)
- [University of Washington om tabsfri opdeling og 4NF](https://courses.cs.washington.edu/courses/cse444/97au/slides/k-higher.pdf)
- [Gordon College om 5NF og trepartsrelationer](https://www.cs.gordon.edu/courses/cps352/lectures/dbdesign.pdf#page=42)
