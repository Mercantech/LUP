# Fra to til tre lån med Gitmejsen og Dockerhvalen

**Underviserark · 40 minutter · to og to**

Ida har lånt et kamera og en mikrofon gennem skolens udlån. Nu vil hun også låne et stativ. Skolen har lige hævet grænsen fra to til tre lån. Hvorfor siger den kørende app stadig nej til stativet, selv om alle test er grønne?

Brug [slidet om hooks](https://lup.dk/slides/git-dokploy/#hooks) før øvelsen og [kontrolrummet](https://lup.dk/slides/git-dokploy/#kontrolrum) til opsamling. Lad én elev styre terminalen, mens makkeren forudsiger resultatet og noterer Git-revision, version og svar for to aktive lån. Byt roller efter det første afviste push.

## 1. Genskab den gamle regel · 5 min.

Kopiér hele mappen [LoanDesk](LoanDesk/) med skjulte filer til en ny, tom øvemappe uden for andre Git-repositorier. Åbn en terminal i kopien af `LoanDesk`, hvor `LoanDesk.slnx` ligger. Brug Git Bash på Windows eller en POSIX-shell på Linux og macOS.

I skal bruge Git med jeres egen profil, .NET 10 SDK, curl og Docker med Linux-containere og nyere Compose. NuGet-pakker og Docker-images kan kræve internet første gang. Øvelsen bruger udelukkende en lokal Git-modtager og kræver ingen GitHub-konto.

Projektet leveres som **v2**. Ret de tre steder i kopien til **v1**. Tallet i URL'en er antallet af lån **før** det nye lån. Derfor tjekker vi `/loans/2`, når Ida står med kamera og mikrofon og spørger om stativet.

| Fil | v1 · højst to lån | v2 · højst tre lån |
| --- | --- | --- |
| [src/LoanPolicy.cs](LoanDesk/src/LoanPolicy.cs) | `activeLoans < 2` | `activeLoans < 3` |
| [src/Program.cs](LoanDesk/src/Program.cs) | `version = "v1"` | `version = "v2"` |
| [tests/LoanPolicyTests.cs](LoanDesk/tests/LoanPolicyTests.cs) | `[InlineData(2, false)]` | `[InlineData(2, true)]` |

## 2. Gem v1 og prøv det lokale hook · 5 min.

Læs [.githooks/pre-push](LoanDesk/.githooks/pre-push), før I kører det. Det består af to linjer.

```sh
#!/bin/sh
exec dotnet test
```

[Git kalder pre-push](https://git-scm.com/docs/githooks#_pre_push), før modtagerens branch opdateres. Med `exec` får Git testprogrammets afslutningskode. Værdien nul betyder succes. En anden værdi afbryder push. Her kører testene på filerne i arbejdsmappen, som kan afvige fra det commit, der sendes.

Opret en tom lokal Git-modtager ved siden af kopien. Tjek med `git remote -v`, at `origin` kun peger på `../class.git`. Flaget `-c` vælger hook-mappen for ét enkelt Git-kald.

```sh
dotnet test
git init -b main
git init --bare -b main ../class.git
git remote add origin ../class.git
git remote -v
chmod +x .githooks/pre-push
git add .
git add --chmod=+x .githooks/pre-push
git commit -m "Release loan policy v1"
git tag lesson-v1
git -c core.hooksPath=.githooks push origin main
git ls-remote origin refs/heads/main
```

**Kontrol.** Alle fire test skal også køre under push. Notér det commit-id, som modtageren viser på sidste linje.

## 3. Byg, start og efterprøv v1 · 10 min.

Følg [Dockerfile](LoanDesk/Dockerfile) fra SDK til runtime. SDK'et bygger programmet. Kun de publicerede filer kopieres til det sidste image, der kører som en bruger uden root-rettigheder. [Basisfilen](LoanDesk/docker-compose.yml) beskriver tjenesten `web`. [Lokalfilen](LoanDesk/docker-compose.local.yml) forbinder port 5080 på egen maskine med port 8080 i containeren.

**Byg og start.** Gentag denne blok efter hver release. [Compose venter med `--wait`](https://docs.docker.com/reference/cli/docker/compose/up/) på, at tjenesten bliver klar. Ved fejl kan I læse de sidste loglinjer.

```sh
docker compose -f docker-compose.yml -f docker-compose.local.yml config -q
docker compose -f docker-compose.yml -f docker-compose.local.yml up -d --build --wait --wait-timeout 60
docker compose -f docker-compose.yml -f docker-compose.local.yml ps
docker compose -f docker-compose.yml -f docker-compose.local.yml logs --tail 20 web
```

**Mål resultatet.** Gentag alle fire GET-kald efter hver ændring. `curl` viser svar og HTTP-status.

```sh
for path in health version loans/2 loans/3
do
  curl -sS -w '  HTTP %{http_code}\n' "http://127.0.0.1:5080/$path"
done
```

Uden Docker kan I starte API'et i et andet terminalvindue med `dotnet run --project src --urls http://127.0.0.1:5080`. Genstart efter hver ændring. Stop med Ctrl+C, inden Docker skal bruge samme port.

## 4. Få ét push afvist og det næste accepteret · 10 min.

Skift **kun** de to filer i `src` til v2 efter tabellen. Lad testen beholde v1-forventningen. Bed makkeren forudsige, hvilken af de fire test der fejler.

```sh
git add src/LoanPolicy.cs src/Program.cs
git commit -m "Allow three active loans"
git -c core.hooksPath=.githooks push origin main
git rev-parse HEAD
git ls-remote origin refs/heads/main
```

**Facit.** Tre test består. Ved to aktive lån er det forventede svar stadig `false`, men koden returnerer `true`. Det lokale commit findes, og `origin/main` peger stadig på v1. Hvis alle test bestod, så gennemgå ændringerne og tjek, om hooket faktisk kørte.

Læs kravet igen. Ida må nu låne stativet som tredje lån. Når hun har alle tre ting, skal et fjerde lån afvises. Ret testen ved to lån til `[InlineData(2, true)]`. Behold `[InlineData(3, false)]`.

```sh
git add tests/LoanPolicyTests.cs
git commit -m "Update the third loan test"
git -c core.hooksPath=.githooks push origin main
git ls-remote origin refs/heads/main
```

**Stop før næste build.** Kør GET-kaldene igen. Hvad viser `/version`? Den lokale Git-modtager har nu v2. Den har ingen forbindelse til Docker, så containeren svarer stadig v1. Gentag begge blokke fra trin 3. Nu skal LoanDesk sige ja til stativet.

## 5. Rul tilbage og bevis resultatet · 10 min.

Forestil jer, at reglen først må træde i kraft i næste uge. Kontrollér, at arbejdsmappen er ren, og at de eneste commits efter mærket er de to fra trin 4.

```sh
git status --short
git log --oneline lesson-v1..HEAD
```

Kun i denne korte, lineære øvehistorik kan vi trygt fortryde hele intervallet. [Git revert](https://git-scm.com/docs/git-revert) laver de modsatte ændringer. Med `--no-commit` kan vi samle dem i ét nyt commit og beholde historikken.

```sh
git revert --no-commit lesson-v1..HEAD
git diff --staged
dotnet test
git commit -m "Restore the v1 loan limit"
git -c core.hooksPath=.githooks push origin main
git diff --stat lesson-v1 HEAD
```

Sidste kommando skal give tomt output. Gentag trin 3 og udfyld sidste kolonne, før I ser facit.

| GET · alle fire giver HTTP 200 | Første build | Nyt build | Efter tilbagerulning |
| --- | --- | --- | --- |
| `/health` | `ok` | `ok` | `ok` |
| `/version` | `{"version":"v1"}` | `{"version":"v2"}` | `{"version":"v1"}` |
| `/loans/2` | `{"canBorrow":false}` | `{"canBorrow":true}` | `{"canBorrow":false}` |
| `/loans/3` | `{"canBorrow":false}` | `{"canBorrow":false}` | `{"canBorrow":false}` |

**Opsamling.** Healthchecket kalder `/health` inde i containeren. Det tester hverken domænet eller lånereglen. Versionsfeltet bygges ind i programmet og er en læsbar etiket. Et commit-id identificerer kildekoden, mens et image-digest identificerer det konkrete image. Et nyt build af gammel kode kan bruge et nyere basisimage. Her har vi genskabt adfærden. En eventuel database kræver sin egen plan.

Stop den lokale tjeneste, når I er færdige.

```sh
docker compose -f docker-compose.yml -f docker-compose.local.yml down
```

## Ekstraøvelse for underviseren · Fra pull request til Dokploy

Brug et separat testmiljø, som du selv råder over. Behold den lokale øvelse adskilt fra dette forløb. Domænet `loandesk.example.org` er fiktivt. Brug dit eget testdomæne med DNS til din server.

1. **Start med v1.** Opret et selvstændigt GitHub-repository med indholdet af v1-mappen i roden. Så ligger [workflowet](LoanDesk/.github/workflows/test.yml) i `.github/workflows/test.yml`. Det kører `dotnet test` og `docker compose build web` på pull requests mod `main`.
2. **Beskyt main.** Åbn en prøve-PR, så jobbet `test` registreres. [Kræv pull request og bestået statuskontrol](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/managing-protected-branches/about-protected-branches) før merge. Blokér direkte push. Den lokale kontrol kan springes over, og Dokploy venter ikke automatisk på et separat CI-job.
3. **Tilslut kilden.** Opret en Docker Compose-tjeneste i Dokploy. Vælg GitHub-integrationen med adgang til øverepositoriet, branch `main` og stien `./docker-compose.yml`. Brug [Auto Deploy](https://docs.dokploy.com/docs/core/auto-deploy) via GitHub-integrationen. Undlad en ekstra webhook til samme hændelse.
4. **Alternativ med webhook.** Ved manuel integration aktiverer du Auto Deploy og tilføjer Dokploys webhook-URL i Git-udbyderens indstillinger for push-hændelser. Behandl URL'en som en hemmelighed. En [webhook](https://docs.github.com/en/webhooks/about-webhooks) er en HTTP-besked mellem systemer efter en hændelse. En vellykket levering fortæller kun, at modtageren har besvaret beskeden.
5. **Kontrollér v1.** Tilføj dit domæne under [Domains](https://docs.dokploy.com/docs/core/docker-compose/domains) med tjeneste `web` og intern port `8080`. Opsæt HTTPS og start første deploy. Lokalfilen og værtsport 5080 hører kun til på elevens maskine. Gentag de fire GET-kald på domænet.
6. **Udrul v2.** Åbn en PR med samme ændring som i trin 4. Lad holdet se den røde CI-test og rette den. Flet først efter grøn kontrol. Find den nye revision på `main`, følg build og opstart i Dokploy, og sammenlign domænets svar med tabellen. Ved en gammel version skal I kontrollere branch, hændelse, log og routing i den rækkefølge.
7. **Fortryd i fællesskab.** Opret en ny PR, der fortryder netop v2-ændringen. Kontrollér diff, test, merge, deploy og domæne igen. Deaktivér automatisk deploy for øvelsen og fjern det midlertidige miljø, når demonstrationen er slut.

## Tre spørgsmål til opsamlingen

1. **Kan en lokal test være grøn og CI rød?** Prøv [testen af arbejdsmappe og commit](https://lup.dk/slides/git-dokploy/#proeve). Ret kun filen, og prøv et push. Det lokale hook læser den rettede fil. Den åbne pull request får det gamle commit med fejlen. Gem rettelsen i et nyt commit, og gentag. Læs om [GitHubs prøvefletning ved pull requests](https://docs.github.com/en/actions/reference/workflows-and-actions/events-that-trigger-workflows#pull_request).
2. **Bliver to leveringer altid til to builds?** Send et push til main to gange med samme leverings-id i [webhookøvelsen](https://lup.dk/slides/git-dokploy/#levering). Den simulerer en modtager, vi selv har designet. Den gemmer jobbet én gang og kvitterer igen ved genlevering. Signaturkontrollen og svarene er eksempler. GitHub beskriver [validering af signaturer](https://docs.github.com/en/webhooks/using-webhooks/validating-webhook-deliveries) og [håndtering af genlevering](https://docs.github.com/en/webhooks/using-webhooks/best-practices-for-using-webhooks).
3. **Hvilken fejl slipper igennem de fire tests?** Vælg *Fejl i API* i kontrolrummet. Her lægger HTTP-ruten fejlagtigt én til antallet af lån, før den kalder reglen. De fire tests kalder reglen direkte. Lad holdet foreslå en test af selve ruten. I øveprojektet er fejlen allerede rettet.

Læs videre om [Dockerfiles med flere trin](https://docs.docker.com/build/building/multi-stage/), [netværk i Compose](https://docs.docker.com/compose/how-tos/networking/) og [drift med Dokploy i LUP](https://lup.dk/notion/f357faac-317b-4c53-a297-dcb65267ad9c).
