# Projekter → Deployments

Åbn [Deployments i LUP](https://lup.dk/projects/deployments) med Mercantec Auth. Alle med login kan se projekterne på tværs af hold, også arkiverede grupper og private reponavne. Adgangen til kode, arbejdsrum og afleveringer følger fortsat deres egne rettigheder.

Øverst står den seneste vellykkede deployment i Mercantec-GHC. **Seneste aktivitet** viser de fem senest oprettede forsøg, også når samme tjeneste er blevet deployet flere gange. Begge visninger bruger de hændelser, som Dokploy sender med tjenesterne. Vælg **Storskærm** til klassen og luk med Esc. Siden opdateres hvert minut. Der kan gå længere, før Dokploy leverer nye data.

Vælg **Se detaljer** eller et forsøg i listen for at åbne tjenesten. Vælg derefter **Historik** for at se tidligere deployments. En fejlet deployment kan efterlade den forrige version online. Sammenlign derfor tidspunkt og status med den seneste måling af den konkrete webadresse. Se også [Fra Git til drift med Dokploy](https://lup.dk/notion/f357faac-317b-4c53-a297-dcb65267ad9c).

## Sådan hænger data sammen

- LUP læser alle gruppeprojekter og deres GitHub-koblinger. Tjenester fra Dokploy matches med organisationen Mercantec-GHC. GitHubs faste repo-id har forrang ved omdøbning. Tjenester uden en kendt gruppe vises under **Uden LUP-gruppe**.
- En underviser kan rette tilknytningen eller vælge **Brug automatisk kobling**. Rettelsen gælder kun på denne side. Alle undervisere kan vedligeholde manuelle adresser på både projekter og repoer. Genindlæs og kontrollér den seneste rettelse, hvis en anden har ændret samme post.
- LUP henter tjenesternes deployments fra Dokploy. Kun udvalgte felter og faste fejlbeskeder forlader serveren. Historikken kan kun gå så langt tilbage, som Dokploy tillader. Det eksisterende OLC-dashboard har fortsat sin egen visning.
- Aktive offentlige domæner og stier fra Dokploy samt manuelle HTTPS-adresser samles på serveren. Brug standardporten uden login, parametre eller fragment. UptimeDaddy kontrollerer DNS og måler adressen. Hver sti vurderes for sig.
- Et tjek kan bruges af flere projekter. Kun tjek oprettet af integrationen i **LUP** kan sættes på pause. Sidste reference skal være væk i et komplet opslag. Tjekket genoptages med samme id og historik, når adressen vender tilbage. Personlige målinger fortsætter uafhængigt af LUP.

## Drift

Konfigurér de to API-servere gennem Dokploy pr. miljø. Se [UptimeDaddys opsætning](https://github.com/Mercantech/UptimeDaddy/blob/main/docs/lup.md) for adgang, arbejdsområde og alarmer.

| Variabel i LUP | Funktion |
| --- | --- |
| `OLC_DOKPLOY_URL` og `OLC_DOKPLOY_API_KEY` | Den eksisterende OLC-forbindelse skal kunne læse tjenesteoversigten, Application, Compose og deres deploymenthistorik. |
| `LUP_PROJECT_GITHUB_TOKEN` | Den eksisterende GitHub-forbindelse skal kunne læse repoernes metadata, også for private projekter. |
| `LUP_UPTIME_BASE_URL` | UptimeDaddys HTTPS-origin. |
| `LUP_UPTIME_KEY` | Samme særskilte nøgle som `LUP_INTEGRATION_KEY` i UptimeDaddy. Mindst 32 tilfældige tegn. |
| `LUP_UPTIME_MODE` | `off` stopper synkroniseringen. `preview` viser de beregnede handlinger i API-loggen uden at ændre monitorer. `active` afstemmer tjek hvert 65. sekund. UptimeDaddy styrer selv intervallet for målingerne. |

Udgiv UptimeDaddy først. Kontrollér arbejdsområdets navn, ejer, alarmvalg og id. Sammenhold planlagte oprettelser, genbrug og pauser med adresserne i LUP. Aktivér derefter synkronisering. Gentag kontrollen og se efter dubletter. Brug `off` og genudrul API’et for at stoppe synkroniseringen. Eksisterende målinger fortsætter i UptimeDaddy.

LUP henter oplysninger i mindre portioner for at holde sig inden for Dokploys kaldsgrænse. Ved cirka 110 kandidater kræver en helt ny installation mindst 17 runder, typisk flere hvis andre læser fra samme konto. Listen udvides løbende. LUP viser en advarsel og forhindrer automatiske pauser, mens der mangler data. Ved HTTP 429 bevarer LUP de kendte tjenester og afventer Dokploys genforsøgsfrist.

Docker-volumenet `mercantec_deployment_cache` gemmer kortvarigt to fingeraftryk, et tidspunkt og en markering af, om en tjeneste matchede. Det hjælper ved genstart. Oplysninger om relevante tjenester og hændelser hentes på ny. Ved tab af dette indeks gennemgås hele listen igen.

## Kontrol ved ændringer

Kør API- og webtestene, og kontrollér Compose-filerne fra projektroden.

```powershell
dotnet test tests/Mercantec.Tech.Api.Tests
dotnet test tests/Mercantec.Tech.Web.Tests
docker compose -f docker-compose.yml -f docker-compose.local.yml config --quiet
```

Afprøv et projekt med to tjenester, en fejl, et privat repo og en delt adresse. En gæst skal få HTTP 401 fra `/api/projects/deployments`, en elev skal kunne læse oversigten og få HTTP 403 ved rettelser, og en underviser skal kunne ændre koblingen. Brug et særskilt testmiljø til pause og genoptagelse. Send aldrig en tom, komplet liste til produktion som test.
