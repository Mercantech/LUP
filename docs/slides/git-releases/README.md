# Gitmejsens udgivelse af LoanDesk

**30 minutter · to og to** · [Vælg version i LUP](https://lup.dk/slides/git-releases/#vaerksted) · [Se slidet om tags](https://lup.dk/slides/git-releases/#tag)

Ida har allerede et kamera, en mikrofon og et stativ. LoanDesk giver hende alligevel lov til at låne en lampe. I har fundet fejlen i version 1.4.2. Hvilken udgave skal I sende til skolen?

Én styrer terminalen. Makkeren læser kontrakten og forudsiger svarene. Byt roller efter første test. Aflevér en ZIP-fil, et commit-id og en kladde til en GitHub Release på papir.

## 1. Genskab udgivelsen lokalt · 5 min.

Brug Git med jeres eksisterende profil, [.NET 10 SDK](https://learn.microsoft.com/en-us/dotnet/core/sdk/file-based-apps) og Git Bash på Windows eller Bash på Linux og macOS. Kopiér [LoanDesk](LoanDesk/) til en ny, tom øvemappe uden for andre Git-projekter. Åbn terminalen i kopien af `LoanDesk` ved siden af `Check.cs`.

I gemmer de to HTTP-svar som filer, så I kan køre en rigtig C#-klient uden en server. Git-modtageren ligger også lokalt. I behøver ingen GitHub-konto.

```sh
git init -b main
git init --bare -b main ../class.git
git remote add origin ../class.git
git remote -v
```

Kontrollér, at `origin` kun peger på `../class.git`. I genskaber den allerede udgivne version med dens kendte fejl.

```sh
git add CONTRACT.md CHANGELOG.md Check.cs loans-2.json loans-3.json
git commit -m "Capture LoanDesk 1.4.2 responses"
git tag -a v1.4.2 -m "LoanDesk 1.4.2"
git push origin main refs/tags/v1.4.2
```

## 2. Find fejlen · 5 min.

Læs [kontrakten](LoanDesk/CONTRACT.md). Tallet i URL'en er antallet af lån **før** det nye lån. Forudsig resultaterne for to og tre aktive lån. Kør så [klienten](LoanDesk/Check.cs).

```sh
dotnet run --file Check.cs
```

Klienten afslutter med en fejl. Find den fil, der bryder aftalen. Hvad ville der ske med Idas fjerde lån, hvis I ændrede testen i stedet? Vælg den mindste korrekte version efter [Semantic Versioning](https://semver.org/spec/v2.0.0.html), før I går videre.

## 3. Ret svaret, og skriv udgivelsesnoten · 7 min.

Byt roller. I denne øvelse repræsenterer det rettede svar API'ets nye opførsel. Ret kun værdien i [loans-3.json](LoanDesk/loans-3.json). Bevar feltets navn og type.

```json
{"canBorrow":false}
```

Tilføj dette lige under hovedoverskriften i [CHANGELOG.md](LoanDesk/CHANGELOG.md). Bevar afsnittet om 1.4.2.

```markdown
## 1.4.3

- Fixed approval of a fourth loan when the student already has three active loans.
```

```sh
dotnet run --file Check.cs
git diff
```

Begge kald skal bestå, og kun to filer må være ændret. Lad makkeren forklare, hvorfor den eksisterende klient stadig kan læse svaret.

```sh
git add loans-3.json CHANGELOG.md
git commit -m "Reject a fourth loan"
git status --short
git push origin main
git ls-remote --tags origin
```

Hvilket tag mangler på modtageren, selv om rettelsen ligger på `main`?

## 4. Mærk udgaven, og pak den · 8 min.

Opret et [annoteret tag](https://git-scm.com/docs/git-tag) med en besked. Sammenlign det gamle og det nye svar, før I deler tagget.

```sh
git tag -a v1.4.3 -m "LoanDesk 1.4.3"
git show --no-patch v1.4.3
git show v1.4.2:loans-3.json
git show v1.4.3:loans-3.json
git push origin refs/tags/v1.4.3
git ls-remote --tags origin "refs/tags/v1.4.3*"
git rev-parse "v1.4.3^{commit}"
```

Find linjen med det samme commit-id på modtageren. Lav et [arkiv fra tagget](https://git-scm.com/docs/git-archive).

```sh
git archive --format=zip --prefix=LoanDesk-1.4.3/ -o ../LoanDesk-1.4.3.zip v1.4.3
```

Pak ZIP-filen ud i en tom mappe. Tjek `loans-3.json` i arkivet. Skriv en [GitHub Release](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases) som kladde på papir med tag, titel, ændring, konsekvens for eksisterende klienter og filnavn. Hvad ville I skrive til en udvikler, som forventede det gamle, forkerte svar?

## 5. Hvad kommer bagefter? · 5 min.

Tilbage i den oprindelige øvekopi skal I bedømme to fremtidige udgivelser i rækkefølge.

1. Holdet tilføjer `GET /limits` med svaret `{"maxLoans":3}`. De eksisterende ruter virker uændret. Hvilket nummer følger efter 1.4.3?
2. I næste udgivelse erstatter holdet `canBorrow` med `allowed` uden at bevare det gamle felt. Afprøv konsekvensen ved at ændre [loans-2.json](LoanDesk/loans-2.json) i arbejdsmappen til `{"allowed":true}`. Hvilket nummer kræver det?

```sh
dotnet run --file Check.cs
git show v1.4.3:loans-2.json
git diff -- loans-2.json
```

Sammenlign fejlmeldingen med filen i arkivet. Skift feltet i arbejdsmappen tilbage til `canBorrow`, og kør til sidst klienten igen.

## Facit til opsamlingen

| Ændring | Version | Begrundelse |
| --- | --- | --- |
| Afvis lån nummer fire | **1.4.3** · patch | Kontrakten lovede allerede et nej ved tre lån. Klienten forventer en boolesk værdi og kan læse rettelsen. |
| Tilføj en valgfri rute | **1.5.0** · minor | En ny funktion virker sammen med gamle klienter. Patchdelen nulstilles. |
| Fjern det gamle feltnavn | **2.0.0** · major | Den gamle klient kan ikke finde feltet. Både minor og patch nulstilles. |

**Det afgørende bevis** er, at klienten først finder en forkert værdi ved tre lån, derefter godkender begge svar og til sidst savner et felt ved to lån. Et svar med korrekt værdi kan altså stadig bryde klienten.

**De to id'er** hører til hvert sit objekt. Linjen med `refs/tags/v1.4.3` viser tagobjektet. Linjen med `^{}` peger her på det commit, der også vises af `git rev-parse`. Et push af `main` garanterer ikke, at tagget følger med. Derfor deler vi det eksplicit.

**Kladde til modtageren** · *LoanDesk 1.4.3* · `v1.4.3` · Skolen afviser igen et fjerde lån. Eksisterende klienter kan fortsætte med at læse `canBorrow`. Hvis jeres brugerflade regnede med at kunne låne en fjerde ting, skal I nu vise afslaget. Vedhæft `LoanDesk-1.4.3.zip`.

**Gitmejsen spørger** »Hvis en kunde allerede har hentet 1.4.3, må vi så flytte tagget til en ny rettelse?« Bevar den udgivne pakke. Giv en efterfølgende kompatibel fejlrettelse sin egen version, fx 1.4.4. ZIP-filen her indeholder eksempelkoden og svarene. En kørende tjeneste skal [udrulles særskilt](https://lup.dk/slides/git-dokploy/#kontrolrum).
