# Gitmejsen og det fjerde lån

[Branches i LUP](https://lup.dk/slides/git-branches/#vaerksted) · [Pull requests i LUP](https://lup.dk/slides/pull-requests/#kodegennemgang) · [Startprojekt](LoanDesk/)

**Gitmejsen spørger** »Når du vil låne et kamera mere, har vi så allerede talt kameraet med?« Lad hver elev forudsige svaret på papir. Bed dem efter øvelsen vise en test, der afgør det.

Eleverne arbejder to og to. Den ene styrer tastaturet, den anden forudsiger næste ændring og tjekker resultatet. Byt rolle efter første øvelse. Sæt ca. 20 minutter af til branches og 30 minutter til pull requests. Hver øvelse kan bruges alene.

## Gør et øverepo klar

Brug en computer med Git, en Git-identitet og .NET 10 SDK. Første `dotnet test` henter pakker fra NuGet. Til den anden øvelse skal begge elever have adgang til at skrive i samme øverepo på GitHub.

Begynd **hver øvelse med en frisk kopi** af mappen `LoanDesk` uden for andre Git-repoer. Medtag `.gitignore` og `.github`. Åbn terminalen i kopien ved siden af `LoanDesk.Tests.csproj`. Opret de to første commits.

```sh
dotnet test
git init -b main
git add .gitignore README.md
git commit -m "docs: introduce LoanDesk"
git add LoanDesk.Tests.csproj LoanPolicy.cs LoanPolicyTests.cs .github/workflows/test.yml
git commit -m "test: cover the current loan limit"
git status --short --branch
```

Alle fire tests skal bestå, og status skal kun vise `## main`. På Gitmejsens tavle hedder de to commits A og B. På computeren har de hver deres id.

## Øvelse 1 · Hvilken branch flyttede sig?

Åbn [Gitmejsens værksted](https://lup.dk/slides/git-branches/#vaerksted). Prøv først med knapperne, derefter i terminalen. Hele øvelsen foregår lokalt.

### 1. Flyt grænsen fra to til tre lån

```sh
git switch -c feature/loan-limit
git branch -v
```

Bed makkeren pege på de to commit-id'er og stjernen. Ret `LoanPolicy.cs` fra `activeLoans < 2` til `activeLoans < 3`. Ret i `LoanPolicyTests.cs` forventningen ved to aktive lån til `[InlineData(2, true)]`.

```sh
dotnet test
git diff
git add LoanPolicy.cs LoanPolicyTests.cs
git diff --staged
git commit -m "Allow three loans"
git log --oneline --graph --decorate --all
```

**Stop før næste tryk.** Hvilken grænse vil der stå i filen efter et skift til `main`? Se også den anden version uden at skifte tilbage.

```sh
git switch main
git show HEAD:LoanPolicy.cs
git show feature/loan-limit:LoanPolicy.cs
```

### 2. Prøv en fast-forward uden at flytte main

```sh
git switch -c demo/fast-forward
git merge --ff-only feature/loan-limit
git branch -v
git switch main
```

**Facit.** Begge oprindelige navne pegede på B, lige da I oprettede feature-branchen. Den nye commit flyttede kun `feature/loan-limit`. Derfor viser `main` stadig grænsen to. Forsøgsbranchen startede ved B og kunne flyttes direkte frem til den nye commit uden en ekstra merge-commit.

### 3. Lad arbejdet forgrene sig

På `main` tilføjer makkeren linjen `Install the .NET 10 SDK before running the tests.` i `README.md`. Det er et separat stykke arbejde. Forudsig de to tal, før I kører sidste kommando.

```sh
git add README.md
git commit -m "Update setup guide"
git rev-list --left-right --count main...feature/loan-limit
```

Prøv nu samme slags fletning igen.

```sh
git merge --ff-only feature/loan-limit
```

**Facit.** I får `1` og `1`. Begge sider har én unik commit. Git afviser en fast-forward, selv om ændringerne ligger i forskellige filer. Tjek derefter, at en almindelig fletning kan bevare begge ændringer.

```sh
git merge -m "Merge loan limit into main" feature/loan-limit
git log --oneline --graph --decorate --all
git show -s --format=%P HEAD
dotnet test
```

Den sidste commit har to forældre. Find dem i grafen. Grænsen er tre, installationstrinnet står i README, og fire tests består.

**Ekstra forsøg.** Gentag i en ny kopi. I trin 3 kan I i stedet ændre præcis samme linje på `main` til `activeLoans <= 1` og bruge `git add LoanPolicy.cs` samt `git commit -m "refactor: express the original limit another way"` i stedet for README-ændringen. Ved den almindelige fletning beder Git nu om et valg. Kør `git status`, behold reglen `activeLoans < 3`, fjern konfliktmarkørerne og kør `dotnet test`, `git add LoanPolicy.cs` og `git commit -m "Resolve the loan limit conflict"`. Startede I med et rent arbejdstræ, kan I under konflikten også afbryde med `git merge --abort`.

## Øvelse 2 · Ville du godkende ændringen?

Åbn en frisk kopi med A og B som beskrevet øverst. Opret et tomt øverepo på GitHub uden ekstra filer. Brug `main` som standardbranch. Giv makkeren skriveadgang. Den ene elev er forfatter, den anden reviewer.

### 1. Gør kravet testbart

Forfatteren erstatter adressen i eksemplet med adressen til parrets eget tomme repo.

```sh
git remote add origin https://github.com/OWNER/LoanDesk.git
git push -u origin main
```

Opret et issue med titlen `Allow up to three active loans`. Skriv de to grænsetilfælde fra tabellen i beskrivelsen. I præsentationen er det issue #12 og pull request #18. GitHub tildeler jeres egne numre.

| Aktive lån før forespørgslen | Hvad forsøger eleven? | Forventet resultat |
|---|---|---|
| 2 | Låne tredje genstand | `true` |
| 3 | Låne fjerde genstand | `false` |

### 2. Send en fejl til review i øverepoet

```sh
git switch -c feature/loan-limit
```

Opdatér testen ved to lån til `[InlineData(2, true)]`. Behold `[InlineData(3, false)]`. Indfør med vilje denne fejl i `LoanPolicy.cs`.

```csharp
public static bool CanBorrow(int activeLoans) => activeLoans <= 3;
```

Kør `dotnet test`. Gem det fejlede eksempel som dokumentation i beskrivelsen. Send forsøget til jeres øvebranch.

```sh
git add LoanPolicy.cs LoanPolicyTests.cs
git diff --staged
git commit -m "feat: update the loan limit"
git push -u origin feature/loan-limit
git fetch origin
git diff origin/main...HEAD
```

Vælg **Pull requests** og **New pull request** på GitHub. Sæt **base** til `main` og **compare** til `feature/loan-limit`. Opret en åben PR med nedenstående tekst i beskrivelsen. Erstat `#12` med jeres eget issue-nummer. Vælger I en kladde, så brug **Ready for review**, før I går videre.

```text
Allow a third active loan without allowing a fourth.

dotnet test: 3 passed, 1 failed.
Please check the case with three active loans.

Closes #12
```

**Gitmejsen spørger** »Hvorfor viser GitHub kun to ændrede filer?« Sammenlign **Files changed** med den lokale diff. De tre punktummer lader Git begynde ved den fælles forfader. Et selvstændigt bidrag til README på `main` kommer derfor ikke med i forslaget.

### 3. Begrund dit review

Revieweren prøver [kodegennemgangen i LUP](https://lup.dk/slides/pull-requests/#kodegennemgang) og går derefter til **Files changed** i parrets PR.

1. Find den ændrede linje i `LoanPolicy.cs`. Læs derefter testen ved tre lån.
2. Se på **Checks**. Det medfølgende [workflow](LoanDesk/.github/workflows/test.yml) kører `dotnet test` på GitHub ved åbning og nye pushes til en PR mod `main`, når Actions og de anvendte handlinger er tilladt. Uden Actions bruger I den lokale test og skriver resultatet i PR'en.
3. Vælg **Review changes** → **Request changes**. Skriv én observation, én konsekvens og ét forslag. Vælg **Submit review**.

Et eksempel på konkret feedback i repoet er `With three active loans, <= 3 allows a fourth. Use < 3 and rerun the boundary tests.`

### 4. Ret i samme PR

Forfatteren ændrer kun `<= 3` til `< 3` i `LoanPolicy.cs`. Behold testene.

```sh
dotnet test
git add LoanPolicy.cs
git commit -m "fix: reject a fourth loan"
git push
```

Find den nye commit i samme PR. Opdatér beskrivelsen med slutresultatet, og lad revieweren kontrollere den seneste ændring. Når de fire tests består, vælger revieweren **Review changes** → **Approve** → **Submit review**.

I øvelsen kræver parret et godkendt review og beståede tests før fletning. Om GitHub også blokerer knappen, afhænger af repoets regler. Vælg **Create a merge commit** i menuen, hvis det er tilladt, og bekræft fletningen. Kontrollér, at det tilknyttede issue blev lukket. `Closes` i beskrivelsen gælder ved fletning til standardbranchen.

Forfatteren henter nu det fælles resultat i sin kopi.

```sh
git switch main
git pull --ff-only
git log --oneline --graph --decorate -6
dotnet test
```

**Facit.** Med den forkerte sammenligning fejler kun testen med tre aktive lån. Den forventer `false` og får `true`. Efter rettelsen består alle fire. Fik I en merge-commit, kan I se begge forældre. Brugte I squash, ser I i stedet ét nyt samlet bidrag på `main`.

## Afslut med to beviser

- Lad makkeren vise den commit, der flyttede feature-branchen, og den commit, der ændrede `main`. Hvad viser branchens navn, og hvad viser commit-id'et?
- Bed revieweren pege på den test, som ville stoppe det fjerde lån. Hvilken fejl kunne slippe igennem, hvis man kun testede med to aktive lån?

## Læs videre

- Git om [brancheskift](https://git-scm.com/docs/git-switch), [fast-forward og konflikter](https://git-scm.com/docs/git-merge) og [optælling af commits](https://git-scm.com/docs/git-rev-list).
- GitHub om [sammenligning af branches](https://docs.github.com/en/pull-requests/collaborating-with-pull-requests/proposing-changes-to-your-work-with-pull-requests/about-comparing-branches-in-pull-requests), [reviews](https://docs.github.com/en/pull-requests/collaborating-with-pull-requests/reviewing-changes-in-pull-requests/approving-a-pull-request-with-required-reviews), [kobling til issues](https://docs.github.com/en/issues/tracking-your-work-with-issues/using-issues/linking-a-pull-request-to-an-issue) og [.NET i Actions](https://docs.github.com/en/actions/tutorials/build-and-test-code/net).
