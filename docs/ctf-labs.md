# CTF-miljøer i LUP

LUP administrerer miljøkataloget, godkendelser, kø, tidsfrister, aktive medlemskaber og hentning af gemte arbejdsfiler. Under **CTF → Miljøer** kan alle med LUP-login indsende en miljøversion. Kun udpegede CTF-ansvarlige kan vurdere versionen og ændre indstillinger.

**Forudsætning for at starte miljøer.** Der skal findes en separat, godkendt tjeneste, som afvikler de isolerede miljøer, håndterer web- og terminalforbindelser og gemmer arbejdsmapper uden for den enkelte server. Dette modul indeholder LUPs klient og adgangskontrol. Den eksterne tjeneste, isolationen, det vedvarende lager og en kapacitet på 100 kørende miljøer skal etableres og afprøves særskilt. Uden tjenestens konfiguration er kataloget tilgængeligt, og start af en øvelse afvises.

## Konfiguration i Dokploy og lokal udvikling

Sæt variablerne i første kolonne i Dokploy eller i miljøet til Docker Compose. [Grundfilen](../docker-compose.yml) oversætter dem til navnene i anden kolonne inde i API-containeren. Ved direkte start af .NET-API'et uden Compose bruges navnene i anden kolonne.

| Dokploy og Compose | API-container | Brug |
| --- | --- | --- |
| `CTF_ENABLED` | `Ctf__Enabled` | Slår hele CTF-modulet til eller fra. |
| `CTF_MANAGER_SUBS` | `Ctf__ManagerSubs` | Kommaseparerede Mercantec Auth-id'er for godkendte CTF-ansvarlige. En tom liste giver ingen tekniske godkendere. |
| `CTF_LABS_CONTROLLER_URL` | `Ctf__Labs__ControllerUrl` | Privat HTTPS-origin for controlleren. Brug et værtsnavn uden sti, brugerinfo, query eller fragment. |
| `CTF_LABS_CONTROLLER_TOKEN` | `Ctf__Labs__ControllerToken` | Hemmelig tjenestenøgle med 32–256 printbare ASCII-tegn uden mellemrum, genereret tilfældigt og leveret fra en sikker konfiguration. |
| `CTF_LABS_ACCESS_ORIGIN` | `Ctf__Labs__AccessOrigin` | Særskilt HTTPS-origin for browseradgang. Skal være adskilt fra controlleren, LUP og Auth. |

- **Lokal udvikling.** Med [det lokale tillæg](../docker-compose.local.yml) oven på grundfilen er `CTF_ENABLED` som standard `true`. Ved direkte start i .NET-miljøet `Development` er modulet også som standard slået til.
- **Produktion.** Grundfilen alene eller med [produktionstillægget](../docker-compose.production.yml) bruger `false` som standard. Åbn først modulet med `CTF_ENABLED=true`, når det pågældende miljø er klar. En eksplicit værdi har forrang for begge Compose-standarder.
- **Miljøserver.** De fire øvrige Compose-variabler er tomme som standard. Når CTF er aktiveret, kan kladder, katalog og almindelige opgaver bruges uden en tilsluttet miljøserver. Start af Docker-opgaver kræver alle tre `CTF_LABS_…`-værdier og den eksterne tjeneste.

Brug egne værdier i test og produktion. LUPs eksisterende private objektlager bruges til indsendte ZIP-filer. Uden et konfigureret lager er GitHub-link stadig muligt. Tjenesten til arbejdsfiler skal bruge sit eget adskilte lager. Ændringer i indstillinger for opbevaring påvirker også eksisterende mapper ved næste oprydning.

## Teknisk godkendelse

1. Vælg **Indsend miljø**. Angiv et konkret GitHub-commit med et fuldt commit-id eller en ZIP med en Dockerfile i roden. ZIP-filen må højst fylde 20 MiB, rumme 500 poster og omfatte 100 MiB udpakket indhold.
2. En CTF-ansvarlig kontrollerer kilden og den registrerede version. LUP læser kun arkivets indholdsfortegnelse og beregner filens SHA-256. Det erstatter ikke en sikker behandling af indsendt materiale. Bygning, sikkerhedsvurdering og prøve skal foregå isoleret fra LUP og uden produktionsadgang.
3. Afprøv webapp og terminal med øvelsens ressourcegrænser. Dokumentér den afprøvede artefakt i controllerens eget katalog. Bind dens uforanderlige image-digest til præcis den vurderede kilde og de godkendte tjenester. Ved drift skal controlleren kontrollere godkendelsen før hver start.
4. Vælg **Til vurdering → Vurdér miljø**. Angiv det testede image-digest i formatet `sha256:` efterfulgt af 64 små hextegn. Vælg eventuelle nødvendige domæner enkeltvis. Der er intet valgt som standard. Brug **Kræv rettelser** med feedback ved fejl. Ændringer kræver ny indsendelse.
5. Underviseren gennemfører den faglige test i den godkendte version før udgivelse. Testmiljøer tæller med i kapacitetsgrænsen og holdes adskilt fra træning og konkurrencer.

## Kontrakt for den private tjeneste

LUPs API sender JSON over HTTPS med `Authorization: Bearer` og tjenestenøglen. Controllerens svar må højst fylde 16 KiB. Kald har en frist på 10 sekunder. Tidspunkter sendes som UTC i ISO 8601. Opret et nyt sessions-id ved genstart, og genbrug arbejdsmappe-id ved fortsat arbejde.

| Kald fra LUP | Funktion |
| --- | --- |
| `PUT /v1/sessions/{sessionId}` | Start eller genfind samme session. Modtag `workspaceId`, `teamId`, `labVersionId`, `imageDigest`, `allowedDomains`, `web`, `terminal`, `expiresUtc`, `backupMinutes` og opgavens `flags`. Gendan seneste fuldførte kopi. |
| `POST /v1/sessions/{sessionId}/sync` | Returnér seneste status og afstem frist og interval med LUP. |
| `POST /v1/sessions/{sessionId}/extend` | Anvend den absolutte frist fra LUP. Et gentaget kald må ikke lægge flere minutter til. |
| `POST /v1/sessions/{sessionId}/save` | Tag en kopi med det samme. Bekræft først med nyt tidsstempel, når kopien er komplet. |
| `POST /v1/sessions/{sessionId}/stop` | Luk forbindelser, gem den sidste kopi og frigiv ressourcer. Gentagelser skal være uskadelige. |
| `POST /v1/tickets` | Modtag `workspaceId`, `sessionId`, `viewer` og `tool` med værdien `web`, `terminal` eller `files`. Returnér et uforudsigeligt engangsbevis i feltet `token`, 32–256 Base64URL-tegn uden padding. |
| `POST /v1/revoke` | Luk den flyttede brugers forbindelser til det tidligere team ud fra `viewer` og `teamId`. |
| `DELETE /v1/workspaces/{workspaceId}` | Slet alle kopier af mappen efter udløbet opbevaring. Bekræft også allerede udført sletning. |

Alle fire handlinger under en session modtager `expiresUtc` og `backupMinutes`. De og startkaldet returnerer et JSON-objekt med `state` (`starting`, `ready`, `failed` eller `closed`), `savedUtc`, `backupFailed` og `lastActivityUtc`. Tiderne kan være null. Svar ved sletning og tilbagekaldelse kræver blot en bekræftet successtatus.

Den private tjeneste skal selv sikre tidsfristen, automatisk kopiering og adgangskontrollen, også hvis forbindelsen til LUP afbrydes. En filkopi skal være adskilt efter arbejdsmappe-id, og kun den seneste komplette kopi må bruges til gendannelse. Registrér faktisk brugeraktivitet i `lastActivityUtc`. Statusforespørgsler og automatisk lagring må ikke forlænge opbevaringen. Ved utilgængelig controller bevares den reserverede plads, indtil lukning og kopiering er bekræftet.

### Browser og medlemskab

Browseren åbner `/open` på den adskilte adgangstjeneste med engangsbeviset i URL-fragmentet. Indløs det én gang med en kort frist, fjern fragmentet og bind forbindelsen til den konkrete bruger, session og funktion. Browseren og øvelsen må aldrig få adgang til controllerens nøgle, LUPs tokens eller administrationsnet.

Controllerens adgangstjeneste kontrollerer forbindelsen hos LUP via `POST /api/ctf/labs/check` med felterne `sessionId`, `viewer` og `tool`. Tjenesteheaderen `X-LUP-Lab-Access` er små hextegn for HMAC-SHA256 af UTF-8-strengen `lup-ctf-access-v1` med tjenestenøglen som UTF-8-nøgle. Begræns denne rute til den betroede adgangstjeneste ved netværksgrænsen. Kun HTTP 204 betyder godkendelse. Kontrollér ved indløsning, nye forespørgsler og løbende for åbne forbindelser. Afbryd straks ved manglende godkendelse, teamskift eller udløb. Tilbagekaldelsen supplerer de løbende kontroller.

Controlleren skal altid afgrænse miljøerne fra hinanden, skolens interne systemer, værten og administrationen. Kun præcist godkendte eksterne tjenester er tilladt. Den indsendte liste af værtsnavne er kun en anmodning. Kontrollér destinationerne på selve adgangsgrænsen og afvis private eller lokale adresser, også ved ændret navneopslag og viderestilling. Undlad at logge beviser, kildeindhold, flag og tjenestenøgler.

## Acceptprøver før drift

`dotnet test tests/Mercantec.Tech.Api.Tests --filter FullyQualifiedName~CtfLabsTests` kontrollerer bl.a. godkendelser, frister, teamskift og kø med 101 syntetiske arbejdsmapper mod en falsk HTTP-controller på SQLite. Den prøve måler hverken Docker-kapacitet eller samtidighed i PostgreSQL.

- Afprøv web og terminal for to medlemmer af samme team samt en afvist bruger fra et andet team. Flyt ét medlem, og kontrollér at kun den flyttedes tidligere forbindelser lukker.
- Gem en fil, verificér manuel, automatisk og afsluttende kopi. Afbryd en kopi, og gendan den forrige fra en anden server. Kontrollér adgang til ZIP efter afslutning og sletning efter den valgte frist.
- Kør en isoleret prøve med PostgreSQL ved 10, 25, 50 og 100 aktive miljøer med flere samtidige forbindelser og rigtig filkopiering. Kontrollér at forespørgsel 101 venter. Mål starttider, CPU, hukommelse, lager, fejl, intervaller mellem fuldførte kopier og svartider under pointgivning. Registrér hardware og resultater før grænsen ændres.
