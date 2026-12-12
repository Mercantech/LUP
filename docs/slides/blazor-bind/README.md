# Binding i Blazor med Iben Ildflue

[Åbn præsentationen](https://lup.dk/slides/blazor-bind) · [Vælg mellem 34 slides](https://lup.dk/slides/blazor-bind/oversigt) · [Prøv Ibens værksted i LUP](https://lup.dk/characters/iben#iben-binding)

## Forslag til timen på H1

Begynd med spørgsmålet »Når jeg skriver et bogstav i feltet, hvad står der så i C# lige nu?«. Lad eleverne sige værdien højt, før du klikker videre. Koden står til venstre, og linjen under koden viser feltets aktuelle værdi. Pilene viser, hvilken vej værdien rejser.

| Slides | Vis på storskærmen | Spørg klassen |
| --- | --- | --- |
| [1–5](https://lup.dk/slides/blazor-bind) | Lysdæmperen, en Razor-komponent og de to retninger | Hvor får siden sin startværdi fra? |
| [6–11](https://lup.dk/slides/blazor-bind#envejsbinding) | `value`, en eksplicit handler og `@bind` | Hvorfor kan feltet vise Ibena, mens hilsenen siger Iben? |
| [12–16](https://lup.dk/slides/blazor-bind#typer) | Tekst, tal, flueben, knap og dropdown | Hvilken C#-type passer til hvert felt? |
| [17–21](https://lup.dk/slides/blazor-bind#konvertering) | Konvertering, `@bind:get`, `@bind:set` og `@bind:after` | Hvad er forskellen på at indtaste 8x og 140? |
| [22–28](https://lup.dk/slides/blazor-bind#bind-value) | `Value`, `ValueChanged` og `EditForm` | Hvem ejer tallet, når skyderen er en komponent? |
| [29–34](https://lup.dk/slides/blazor-bind#to-handlere) | Find fejlen, prøv selv og byg en natlampe | Hvilken værdi viser lampen, hvis vi dæmper den, mens den er slukket? |

Brug Page Down og Page Up. Trykker du frem midt i en animation, går den til slutningen af det aktuelle trin. Et tryk mere går videre. I et aktivt tekstfelt eller en skyder kan du bruge piletasterne til at redigere. Esc giver styringen tilbage til præsentationen.

## To forsøg i Slides

Øvelserne er lokale HTML-simuleringer. I kan prøve dem med mus og tastatur eller bruge klikkeren til at vise et fast eksempel. Når du skifter trin, indlæses trinnets eksempel.

1. [Lysdæmperen](https://lup.dk/slides/blazor-bind#proev-selv). Indstil 65 %, sluk, og tænd igen. Når lampen er slukket, er `taendt` lig med `false`. Tallet `lys` er stadig 65. Det synlige lys er udtrykket `taendt ? lys : 0`. Prøv at trykke Dæmp, mens lampen er slukket, og bed klassen forudsige resultatet, før I tænder igen.
2. [Navneskiltet](https://lup.dk/slides/blazor-bind#navneskilt). Skriv Liv i første felt og hold en pause før Tab. Teksten i feltet og C#-værdien kan være forskellige, indtil ændringen bekræftes. I det andet felt følger hilsenen hvert input. Felterne har hver sin variabel, så klassen kan sammenligne resultaterne.

## Kør eksemplet i Blazor

Brug .NET 10 SDK. Start PowerShell i denne mappe. Kommandoerne opretter et nyt projekt med interaktive serverkomponenter.

```powershell
dotnet new blazor --interactivity Server --empty -o IbensLab
Copy-Item -Path .\eksempel\*.razor -Destination .\IbensLab\Components\Pages\
dotnet run --project .\IbensLab --no-launch-profile --urls http://localhost:5178
```

Åbn [Ibens lanterne](http://localhost:5178/ibens-lanterne). Har du allerede en Blazor Web App med Interactive Server, kan du kopiere de to filer til samme mappe under `Components/Pages`.

- [IbensLanterne.razor](eksempel/IbensLanterne.razor) ejer `navn`, `lys` og `taendt`. Begge tekstfelter deler nu `navn`. Skriv Liv i det første og tryk Tab. Skriv så Ida i det andet. Begge felter følger nu Ida, men kvitteringen viser stadig Liv. Metoden er kun koblet på det første felts binding.
- [LysSkyder.razor](eksempel/LysSkyder.razor) modtager `Value` fra forælderen. Når du trækker, kalder barnet `ValueChanged.InvokeAsync(vaerdi)`. Forælderen opdaterer `lys` og giver den nye værdi tilbage. Skriv 145 i talfeltet og tryk Tab. `SaetLys` begrænser værdien til 100.

**Ekstraopgave.** Lav en knap med teksten Natlys. Knyt den til en metode med `@onclick`, og sæt `lys` til 10 i metoden. Lad den eksisterende kode bestemme, om lampen skal lyse. Afprøv knappen både med og uden flueben.

## Fagligt grundlag

Forløbet bygger videre på [Ibens materialer](../../../web/Characters/IbenMaterials.cs) og [bindingsøvelsen i LUP](../../../web/Pages/Characters/IbenBindingLab.razor). Microsofts vejledninger for ASP.NET Core 10 uddyber [databinding på HTML-elementer og komponenter](https://learn.microsoft.com/en-us/aspnet/core/blazor/components/data-binding?view=aspnetcore-10.0), [hændelser og EventCallback](https://learn.microsoft.com/en-us/aspnet/core/blazor/components/event-handling?view=aspnetcore-10.0) samt [inputkomponenter i formularer](https://learn.microsoft.com/en-us/aspnet/core/blazor/forms/input-components?view=aspnetcore-10.0).
