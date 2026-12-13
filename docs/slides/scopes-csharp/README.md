# Hvilken kurv får Bilbo?

Følg [Iben, Bilbo og Raymond i LUP](https://lup.dk/slides/scopes-csharp/). I dette forsøg spiller en lille konsolapp rollen som webserver. Kald A og B beder begge om `GET /products/42`. I hvert kald henter vi de samme tre typer fra .NETs DI-container to gange. Hvilke objekter tror du, Bilbo får igen?

## Kør forsøget

Åbn en terminal i mappen med `Scopes.csproj`. Med .NET 10 SDK kan du køre

```sh
dotnet run
```

Du kan også bruge Docker med Linux-containere.

```sh
docker build -t bilbo-scopes .
docker run --rm --network none bilbo-scopes
```

Begge varianter bruger den rigtige DI-container. Der sendes ingen HTTP-kald, og forsøget kræver ingen database.

## Læs sporene

I [Program.cs](Program.cs) giver `Tracked<T>` hver ny instans et nummer og skriver en linje, når containeren kalder `Dispose()`. Tællerne starter ved 1 for hver type. Prøv at udfylde den sidste række, før du læser udskriften.

| Opslag | `PriceTag` · transient | `Cart` · scoped | `ProductCatalog` · singleton |
| --- | ---: | ---: | ---: |
| A1 | 1 | 1 | 1 |
| A2 | 2 | 1 | 1 |
| B1 | 3 | 2 | 1 |
| B2 | ? | ? | ? |

Iben kan pege på de to afsluttende klammer i `ShowProduct`. Ved løkkens slutning forsvinder det lokale navn `cart`. Ved metodens slutning kalder `using var` automatisk `Dispose()` på scopet. Først dér rydder containeren op i kurven og begge prisskilte. Varekataloget deles frem til appens stop.

Bilbo opretter her selv ét scope pr. kald for at gøre grænsen synlig. I en ASP.NET Core-webapp opretter frameworket normalt dette scope. Der kan du få dine services gennem en konstruktør eller som parametre til et endpoint. En scoped kurv kan kun huske data inden for samme kald. Skal kurven overleve næste HTTP-kald, må du gemme indholdet et andet sted, fx i databasen.

## Prøv én ændring ad gangen

Gendan filen mellem forsøgene.

1. **H1 · Synlighed.** Skriv `Console.WriteLine(cart);` lige efter løkkens slutklamme i `ShowProduct`. Kan programmet starte?
2. **H1 · Levetid.** Skift `AddScoped<Cart>()` til `AddTransient<Cart>()`. Hvilket nummer får kurven i B2? Hvornår ryddes kurv 1 op?
3. **H2 · Forkert ejer.** Skift `var di = scope.ServiceProvider;` til `var di = app;`. Hvorfor hjælper det ikke, at der stadig står `CreateScope()` linjen før?
4. **H2 · Closure.** Indsæt koden nedenfor lige før `var services`. Hvad skriver de to første linjer i terminalen? Prøv derefter at tilgå `quantity` direkte uden for `CreateCounter`.

```csharp
var next = CreateCounter();
Console.WriteLine(next());
Console.WriteLine(next());

static Func<int> CreateCounter()
{
    var quantity = 0;
    return () => ++quantity;
}
```

<details>
<summary>Vis facit</summary>

B2 giver **4, 2, 1**. Du får et nyt prisskilt ved hvert opslag, en ny kurv ved første opslag i hvert scope og ét varekatalog i hele appen.

1. Kompileren stopper med `CS0103`. Navnet er kun synligt inde i løkkens blok.
2. B2 får kurv 4. Kurv 1 bliver stadig ryddet op ved afslutningen af A. Transient afgør, hvornår en ny instans oprettes. Scopet holder her styr på oprydningen.
3. `app` er rodcontaineren. Opslaget går uden om scopet, og `validateScopes: true` udløser en `InvalidOperationException`, når du beder roden om kurven.
4. Du får 1 og 2. Lambdaen fastholder variablen, også efter at metoden er vendt tilbage. Navnet `quantity` er kun synligt inde i `CreateCounter`.

</details>

## Raymonds forsøg med to forbindelser

Åbn [køen på slide 30](https://lup.dk/slides/scopes-csharp/#koe). A, B og C beder om en forbindelse samtidig. To pladser er ledige. A og B får dem først. Hvert kald bruger 20 ms i databasen og henter derefter en fragtpris hos et eksternt API.

Vælg en fragttid, og gæt, hvornår C kan begynde sit opslag. Tryk én gang for at se, hvad der sker, når forbindelsen først afleveres efter fragtsvaret. Tryk igen for at se effekten af at aflevere forbindelsen lige efter SQL. Tallene er beregnede eksempler uden ekstra ventetid til netværk, oprettelse eller planlægning.

| Tid hos fragt-API | C venter med langt lån | C er færdig med langt lån | C venter med kort lån | C er færdig med kort lån |
|---:|---:|---:|---:|---:|
| 180 ms | 200 ms | 400 ms | 20 ms | 220 ms |
| 480 ms | 500 ms | 1.000 ms | 20 ms | 520 ms |
| 980 ms | 1.000 ms | 2.000 ms | 20 ms | 1.020 ms |

En kort lånetid betyder ikke, at databasen skal lukke sin fysiske session for hvert kald. Når pooling er aktiv, kan Npgsql give forbindelsen videre. I en åben transaktion skal de sammenhørende kommandoer derimod bruge den samme forbindelse, indtil transaktionen er afsluttet.

## Kilder til undervisningen

### Iben om C# og Blazor

- [Navnes gyldighedsområde i C#-specifikationen, afsnit 7.6](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/basic-concepts#76-scopes) og [adgang til typer og medlemmer](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/keywords/access-modifiers).
- [CS0103 om ukendte navne](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-messages/cs0103) og [CS0165 om manglende tildeling](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/compiler-messages/cs0165).
- [Lambdaer og indfangede variabler](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/operators/lambda-expressions#capture-of-outer-variables-and-variable-scope-in-lambda-expressions), [oprydning med using](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/using) og [scoped ved referencer](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/statements/declarations#scoped-ref).
- [Dependency injection i Blazor](https://learn.microsoft.com/en-us/aspnet/core/blazor/fundamentals/dependency-injection?view=aspnetcore-10.0) og [Blazor med EF Core](https://learn.microsoft.com/en-us/aspnet/core/blazor/blazor-ef-core?view=aspnetcore-10.0).

### Bilbo om .NET og EF Core

- [Transient, scoped og singleton](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection/service-lifetimes), [ejerskab og oprydning](https://learn.microsoft.com/en-us/dotnet/core/extensions/dependency-injection-guidelines) og [scopes i en BackgroundService](https://learn.microsoft.com/en-us/dotnet/core/extensions/scoped-service).
- [Levetid og konfiguration af DbContext](https://learn.microsoft.com/en-us/ef/core/dbcontext-configuration/) og [transaktioner i EF Core](https://learn.microsoft.com/en-us/ef/core/saving/transactions).

### Raymond om PostgreSQL og forbindelser

- [NpgsqlDataSource, forbindelser og parametre](https://www.npgsql.org/doc/basic-usage.html) og [indstillinger for forbindelsespuljen](https://www.npgsql.org/doc/connection-string-parameters.html#pooling).
- [Forskellen på kontekstpuljer og forbindelsespuljer](https://learn.microsoft.com/en-us/ef/core/performance/advanced-performance-topics) og [hvornår data læses løbende](https://learn.microsoft.com/en-us/ef/core/performance/efficient-querying#buffering-and-streaming).
- [PostgreSQL 16 om sessioner og pg_stat_activity](https://www.postgresql.org/docs/16/monitoring-stats.html#MONITORING-PG-STAT-ACTIVITY-VIEW).
