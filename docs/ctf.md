# Capture the Flag i LUP

CTF åbnes under profilbilledet via **Capture the Flag** eller direkte på `/ctf`. LUP bruger den aktuelle Mercantec Auth-konto, underviserrollen, undervisningsholdene og notifikationerne. Deltagerens nøgle er kontoens `sub`. Et nyt alias ændrer derfor hverken point, holdtilknytning eller tidligere løsninger.

## Afprøv en hel konkurrence uden miljøserver

Brug et testmiljø, en underviser og to deltagere med hver sin LUP-konto. Vælg et unikt alias på hver konto. Den, der opretter eller vurderer opgaven, kan ikke selv vinde point på den. Der oprettes ingen elever eller opgaver automatisk.

1. Åbn **Mine opgaver → Ny opgave** som underviser. Vælg kategorien *Logik*, titlen *Find mønstret* og teksten *Hvad er det næste tal i rækken 36, 38, 40? Indsend svaret som LUP{tal}.* Vælg **Samme flag for alle** og skriv `LUP{42}`. Lad miljøet stå på **Ingen**.
2. Vælg en faldende pointværdi med 500 som start, et fald på 25 pr. løsning og 100 som minimum. Vælg **Gem og vis kladde**. Test flaget med **Kontrollér**, og vælg **Godkend til konkurrencer**.
3. Vælg **Konkurrencer → Ny konkurrence**. Sæt start og slut i fremtiden, vælg individuel konkurrence og markér opgaven. Vælg **Opret konkurrence**. Begge deltagere tilmelder sig fra **Konkurrencer** inden start. Tilmeld også underviseren, hvis du vil afprøve spærren for facitadgang.
4. Efter start indsender den ene deltager først `LUP{41}` og derefter `LUP{42}`. Kun det andet svar giver point. Den anden deltager indsender det korrekte svar. Ranglisten skal vise 500 og 475. Gentagelser og underviserens egen løsning skal lade begge tal stå.
5. Når konkurrencen er slut, vælger arrangøren opgaven under **Frigiv til træning** og trykker **Frigiv valgte**. Opgaven vises nu under **Træning** med en fast værdi på 450 point. En ny deltager kan få 450, mens de to første beholder 500 og 475. En frigivet opgave kan ikke vælges til nye konkurrencer.

## Når eleverne bidrager

En elev gemmer en kladde og vælger **Send til vurdering**. Underviserne kan se køen **Til vurdering** under **Mine opgaver**. Den underviser, der vælger **Tag opgaven** eller **Overtag vurdering**, får adgang til facit og bliver registreret som udelukket fra point for opgaven. At åbne køen giver ingen adgang til facit.

Underviseren kan give feedback og vælge **Send tilbage til rettelse**. Eleven kan se afgørelsen i LUP og tidligere feedback på opgaven. Godkendelse kræver test af alle flag, også for underviserens egne opgaver. Ændringer af selve indholdet kræver en ny test. Konkurrencer bruger den valgte version, også når forfatteren senere ændrer sin kladde.

Faste og individuelle flag kan kombineres med begge pointmodeller. Uden Docker kan en skabelon oprette talopgaver, kodeeksempler eller en CSV-fil. Den samme deltager eller det samme team får samme dynamiske flag på samme version. Ved flere flag gives hele belønningen ved sidste nødvendige flag. Kun pointgivende løsninger sænker pointværdien. Frigivelse kræver, at alle konkurrencer med opgaven er slut.

## Teams og ranglister

- Arrangøren vælger selvvalgte teams, manuel fordeling eller import fra egne undervisningsgrupper og angiver mindste og største teamstørrelse. Importen kopierer medlemmer på importtidspunktet.
- Efter start kan kun den underviser, der arrangerer konkurrencen, flytte deltagere. Det gamle team beholder sine point, delvise løsninger og arbejdsfiler. Det nye team overtager ingen resultater. En eksisterende udelukkelse på grund af facitadgang bliver hos det gamle team og gælder også på det nye. Et team, der har opfyldt minimumskravet under konkurrencen, kan fortsætte efter en flytning.
- Teamresultater vises separat. En deltager kan senere løse opgaven individuelt i træningsbanken og få personlige point én gang. Ved pointlighed i konkurrencen vinder den, der først opnåede den aktuelle score.
- Alle med LUP-login kan se ranglisterne. **Skjul mig på den samlede rangliste** påvirker den personlige rangliste og dens filtre. I konkurrencer vises stadig alias, teamnavn og medlemmernes aliaser. Kun undervisere har opslaget **Deltagere**. Periodefiltre følger dansk kalendertid og holdfilteret følger eksisterende adgang til hold.

## Lokal drift og udgivelse

Brug LUPs sædvanlige miljøkonfiguration med PostgreSQL og Mercantec Auth. Migrationen `20261215110337_CtfPlatform` tilføjer CTF-tabeller i LUPs database. Kontrollér migrationsstatus i testmiljøet før aktivering. Materialer og ZIP-upload kræver LUPs private objektlager.

```powershell
docker compose -f docker-compose.yml -f docker-compose.local.yml config --quiet
docker compose -f docker-compose.yml -f docker-compose.local.yml up --build
```

Docker Compose aktiverer CTF som standard i både lokal udvikling og produktion. Indtil miljøserveren er på plads, kan alle med LUP-login afprøve almindelige opgaver, konkurrencer og ranglister. Efter migrering viser API-loggen `CTF startup after migrations. Enabled=True, LabsConfigured=False` ved denne opsætning.

For at lukke modulet igen sættes `CTF_ENABLED=false`, og API-containeren genskabes med den nye konfiguration. Resultater og opgaver bliver i databasen. Luk aktive miljøer kontrolleret før deaktivering. Til direkte .NET-start svarer indstillingen til `Ctf__Enabled`.

**Docker-opgaver kræver en separat tjeneste.** LUP indeholder katalog, vurdering, adgangskontrol, kø og klienten til tjenesten. Se [opsætning og kontrakt for miljøserveren](ctf-labs.md). Afprøv isolation, to brugere i samme team, adgang efter flytning, webapp, terminal, sikkerhedskopiering og gendannelse på en dedikeret server. Kapacitetsgrænsen på 100 i køen er en indstilling. Reel kapacitet kræver en måling med 100 samtidige miljøer før fælles konkurrence.

## Kontrol

```powershell
dotnet test tests/Mercantec.Tech.Api.Tests --filter "FullyQualifiedName~Ctf|FullyQualifiedName~ActionCenter|FullyQualifiedName~PlatformUpdates"
dotnet test tests/Mercantec.Tech.Web.Tests --filter "FullyQualifiedName~Ctf|FullyQualifiedName~ActionCenter|FullyQualifiedName~PlatformUpdates|FullyQualifiedName~MainLayout"
```

PostgreSQL-prøven aktiveres med `CTF_TEST_POSTGRES` i testprocessens miljø. Brug en lokal testinstans med ret til at oprette databaser. Prøven opretter en ny database med et tilfældigt navn, anvender migrationerne, tester samtidige indsendelser og fjerner testdatabasen. Uden indstillingen springes denne ene prøve over.

Browserprøven bruger fiktive API-svar og det lokalt kørende LUP-websted. Installér Playwright via `npm ci --ignore-scripts --prefix release-news` og kør `node scripts/qa-ctf.mjs http://127.0.0.1:5187` med den lokale webport. Brug Chrome som standard. Prøven erstatter ikke en afprøvning med rigtige LUP-konti.
