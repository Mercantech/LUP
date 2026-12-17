# LINQ med Bilbo Backend

[Åbn gennemgangen i LUP](https://lup.dk/slides/linq/) · [Vælg et slide](https://lup.dk/slides/linq/oversigt)

Ida vil købe to glas af en smag. Bilbo har kun plads til to navne på skiltet. Hvilke smagsvarianter kan han tilbyde, hvis dem med flest glas skal stå først?

| Name | Blackberry | Raspberry | Strawberry | Blueberry | Apricot |
|---|---:|---:|---:|---:|---:|
| Stock | 5 | 0 | 2 | 8 | 1 |

## Kør eksemplet

Gæt de to navne. Åbn en terminal i mappen med `BilboLinq.csproj`, og kør med .NET 10 SDK.

```sh
dotnet run
```

Du kan også bruge Docker Compose med Linux-containere.

```sh
docker compose run --build --rm lab
```

Alle data ligger i en C#-liste. Åbn [Program.cs](Program.cs), og sammenlign de to første linjer i udskriften. Beskeden om filteret til sidst er et tip til den ufærdige øvelse i afsnit 6.

## Læs én linje ad gangen

I løkken afgør `if`, om Bilbo må skrive et navn på skiltet. Med LINQ deler vi arbejdet op i små spørgsmål, som vi kan kombinere.

| Kode | Læs det højt |
|---|---|
| `Where(j => j.Stock >= 2)` | For hver vare `j`, er der mindst to glas? Behold varen, hvis svaret er ja. |
| `OrderByDescending(j => j.Stock)` | Hvilket tal skal bestemme rækkefølgen? Brug lageret, størst først. |
| `Take(2)` | Hvor mange varer er der plads til? Tag højst to. |
| `Select(j => j.Name)` | Hvad skal stå på skiltet for hver vare? Behold kun navnet. |
| `ToList()` | Læs resultatet nu, og gem navnene i en ny liste. |

`j => j.Stock >= 2` er en lille funktion, en *lambda*. Til venstre for pilen giver vi én vare navnet `j`. Til højre står det svar, funktionen giver for den vare. I `Where` skal svaret være `true` eller `false`. I `Select` kan det fx være en tekst. Prøv at skrive `jam => jam.Name` i stedet for `j => j.Name`.

## Gæt, ret, kør

Gendan hver ændring, før du går videre.

1. **Skift rækkefølge.** Sammenlign `names` og `firstTwo` i afsnit 2. Hvilken vare går Bilbo glip af, hvis han tager to, før han sorterer? Giver skrivemåden med `from` i afsnit 3 samme resultat som `names`?
2. **Tæl det rigtige.** Hvilket spørgsmål besvarer `Any` i afsnit 4? Forklar forskellen på `Count` og `Sum`. Skift kun betingelsen i `FirstOrDefault` til `j.Stock >= 9`. Hvad viser programmet?
3. **Prøv et nyt tidspunkt.** I afsnit 5 kommer `Cherry` på lager. Flyt `copy.Add(...)` op lige før `var snapshot`. Hvilke tal ændrer sig?
4. **Lav en liste til genopfyldning.** Erstat kommentaren med `TODO` i afsnit 6 med to linjer. Vælg kun varer med ét eller to glas. Vis varen med færrest glas først. Kør igen, og læs tippet efter `Low stock`. Prøv bagefter at ændre lageret for `Blackberry` fra 5 til 1. Virker din løsning stadig?

<details>
<summary>Vis facit og forklaringer</summary>

1. Efter filteret er rækkefølgen `Blackberry` (5), `Strawberry` (2), `Blueberry` (8). Tager vi straks to, mister vi `Blueberry`. Sorterer vi først, står der `Blueberry, Blackberry` på skiltet. Det gælder også med `from`, hvor vi tager to efter at have valgt navnene. Der er stadig ét navn pr. vare.
2. `Any` giver `True`, fordi `Raspberry` er udsolgt. `Count` finder **3 varianter** med mindst to glas. `Sum` lægger alle lagerantal sammen til **16 glas**. Det første match er normalt `Blackberry`. Ingen har ni glas, så `FirstOrDefault` returnerer `null` for vores `Jam`. Koden vælger derfor teksten `none`.
3. Oprindeligt går `query.Count()` fra 3 til 4. Hvert kald tæller på ny i den aktuelle liste. `snapshot.Count` bliver på 3, fordi `ToList()` allerede har gemt de tre varer. Flytter vi tilføjelsen op, står der 4 alle fire steder.
4. `Apricot` (1) kommer før `Strawberry` (2). `Raspberry` (0) er helt udsolgt og hører ikke med på denne liste. Med ét glas `Blackberry` kommer den også med.

```csharp
var lowStock = jams
    .Where(j => j.Stock > 0 && j.Stock <= 2)
    .OrderBy(j => j.Stock)
    .Select(j => j.Name)
    .ToList();
```

</details>

## EF Core ♥ LINQ

I [næste lektion om EF Core](https://lup.dk/slides/orm-ef-core/#linq) flytter Bilbo lageret til PostgreSQL. Her kan han stadig bruge `Where`, `OrderByDescending`, `Take` og `Select`. Når EF Core kan oversætte forespørgslen til SQL, kan databasen finde de to navne, så appen slipper for at hente hele lageret først.

## Til dig, der underviser

Et forslag til 45 minutter. Eleverne skal kende lister, egenskaber og en almindelig løkke. De behøver hverken LINQ, SQL eller en database.

| Tid | Gør det sammen |
|---|---|
| 0–7 min. | [Åbn boden](https://lup.dk/slides/linq/#boden). Lad klassen vælge glas og følge løkken. Spørg, hvilken linje de ville rette, hvis Ida ville købe tre glas. |
| 7–17 min. | [Skil lambdaen ad](https://lup.dk/slides/linq/#pil). Lad to elever læse `=>` og `>=` højt. [Skriv betingelsen](https://lup.dk/slides/linq/#skriv) og prøv både `j.Stock = 0` og `j.Stock == 0`. Skift mellem navn, antal og betingelse i [lambdaøvelsen](https://lup.dk/slides/linq/#proev-pilen). |
| 17–25 min. | [Byg kæden](https://lup.dk/slides/linq/#kaede) og byt om på de to midterste led. Lad klassen [ændre kravene](https://lup.dk/slides/linq/#vaerksted) og forudsige, hvornår listen bliver tom. |
| 25–32 min. | [Spørg efter ét svar](https://lup.dk/slides/linq/#et-svar). Få alle til at gætte to tal i [forsøget med Cherry](https://lup.dk/slides/linq/#tid). Vis forespørgselssyntaksen, hvis der er tid. |
| 32–40 min. | [Saml Idas forespørgsel](https://lup.dk/slides/linq/#byg) i par. Lad eleverne skrive deres egen løsning på opgave 4 ovenfor og køre den i konsollen. |
| 40–45 min. | [EF Core ♥ LINQ](https://lup.dk/slides/linq/#ef-core). Lad eleverne finde de fire genkendelige linjer og forklare forskellen på fem hele varer og to navne. |

Brug piletaster eller PageDown og PageUp. Et ekstra tryk frem under en animation afslutter bevægelsen. De små streger øverst vælger et bestemt trin. Ved brug af skyderne ændrer piletasterne værdien. Vælg **Kapitler** for at hoppe. Svar og indstillinger bevares, mens sættet er åbent.

Øvelserne på slides bruger det viste datasæt. Feltet accepterer en enkelt sammenligning af `j.Stock` med et heltal. Brug konsolprojektet til vilkårlig C# og nye datasæt. I SQL-eksemplet er teksten fra `ToQueryString()` med EF Core 10 og Npgsql. En anden udbyder eller version kan vise anden SQL. Ved ens lagerantal kan man indføre en ekstra sorteringsnøgle med `ThenBy(j => j.Name)`.

## Læs videre hos Microsoft

- [Kilde, forespørgsel og udførelse i LINQ](https://learn.microsoft.com/en-us/dotnet/csharp/linq/get-started/introduction-to-linq-queries)
- [Lambdaudtryk i C#](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/lambda-expressions)
- [Vælg felter og begræns resultater i EF Core](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying)
- [Hvad kan EF Core oversætte til SQL?](https://learn.microsoft.com/en-us/ef/core/querying/client-eval)
