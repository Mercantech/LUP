# Bilbos Bod · ORM i C# og PostgreSQL

Følg [Bilbos forklaring fra H1](https://lup.dk/slides/orm-ef-core/) eller [start ved H2](https://lup.dk/slides/orm-ef-core/#h2). Øvelserne findes på slide 33 og 34.

Se, hvordan EF Core 10 omsætter LINQ til SQL, holder styr på ændringer og gemmer en ordre sammen med det nye lager. Se også, hvorfor to ens ordrelister kan koste forskelligt mange opslag.

## Kør forsøget

Du skal bruge Docker Compose med Linux-containere. Har du modtaget labbet som ZIP-fil, så pak den ud. Åbn en terminal i mappen med `compose.yaml`, og kør

```sh
docker compose up --build --attach lab --exit-code-from lab
```

Første build henter .NET, Npgsql og PostgreSQL. Læs linjerne med `lab-1` i terminalen. Begge containere stopper automatisk, når demoen er færdig. Kør samme kommando igen efter hver ændring.

PostgreSQL 16 har en tom database i hukommelsen ved hver start. De to containere har netværket slået fra og deler kun en lokal Unix-socket. Ingen porte åbnes. Databasen forsvinder, når den stopper. Ryd labbets stoppede containere og socket op i samme mappe med `docker compose down -v`.

## Prøv selv

Åbn `Program.cs`. Brug `Model.cs` til at finde primærnøglen, fremmednøglen og relationen fra en ordre til en vare. Kør første gang uden ændringer. Prøv derefter én ændring ad gangen og gendan den, inden du går videre.

1. **H1 · Filter.** Skift `min` fra 2 til 3. Hvilke rækker kommer med, og hvilke kolonner vælger SQL?
2. **H1 · Lager.** Lad Ida bestille tre glas i ordre 42. Forudsig lageret lige efter ordren og efter alle tre køb. Find tallene i udskriften.
3. **H2 · Sporing.** Find de to tilstande lige før og efter `SaveChangesAsync`. Hvorfor kalder vi `Clear()` inden genlæsning?
4. **H2 · N+1.** Sæt `await Buy(45, saved, 1);` lige efter købet af ordre 44. Gæt antallet af SQL-kald i hver løsning og find `JOIN` i udskriften.

## Facit

Ved normal kørsel viser filteret Brombær (5) og Jordbær (2). Efter ordre 42 er der tre glas Brombær og én ordre. Efter ordre 44 er lageret 2, 0 og 1 glas i id-rækkefølge. Begge forespørgsler filtrerer på samme kunde (`CustomerId = Ida`) og sorterer efter ordrenummer. Løkken henter hele objekter. Projektionen henter netop de tre felter, der står i begge udskrifter.

| Ordre | Vare | Antal glas |
| --- | --- | --- |
| 42 | Brombær | 2 |
| 43 | Jordbær | 1 |
| 44 | Brombær | 1 |

1. Kun Brombær opfylder kravet. `SELECT` henter `Name` og `Stock`. Databasen kan sortere efter `Id`, selv om feltet udelades fra resultatet.
2. Der er to glas Brombær tilbage efter ordre 42 og ét efter ordre 44. Jordbær ender på ét glas.
3. Varen er `Modified`, og ordren er `Added`. Efter en vellykket lagring er begge `Unchanged`. `Clear()` fjerner sporede objekter, så næste `FindAsync` henter fra databasen. Det sletter ingen rækker.
4. Fire ordrer giver fem kald i løkken mod ét i projektionen. Med de oprindelige tre ordrer er det fire mod ét. Hver `SingleAsync` udfører en forespørgsel, selv når konteksten allerede sporer en vare med samme id. Projektionen lader PostgreSQL kombinere rækkerne i ét kald. Tælleren måler udførte SQL-kommandoer, og `ToQueryString()` viser kun SQL-teksten.

Labbet bruger faste id’er og `EnsureCreatedAsync` til det korte forsøg. I en varig database bør du planlægge skemaændringer med migreringer og lade id’er blive tildelt konsekvent.

## Læs videre

- [Fra LINQ til SQL med EF Core](https://learn.microsoft.com/en-us/ef/core/querying/how-query-works)
- [Sådan sporer DbContext ændringer i objekter](https://learn.microsoft.com/en-us/ef/core/change-tracking/)
- [Projektion og N+1-problemet](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying)
- [Migrationer i EF Core](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/)
- [Npgsql til PostgreSQL](https://www.npgsql.org/efcore/)
