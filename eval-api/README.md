# Evaluering i LUP

Privat NestJS-tjeneste på port 3001. Koden stammer fra `Mercantech/Evaluering`, `apps/api` ved `71746e9`. Prisma-skemaet og alle otte migrationer er bevaret. Tjenesten kører på LUPs private Compose-net. Kun LUPs .NET-API videresender kald fra browseren.

## Adgang og data

- `GET /public/evaluations/by-code/:code` og `POST /public/evaluations/:code/responses` kræver ingen bruger. Tjenesten knytter hverken IP-adresse, login eller klient-id til svar. Elever kan selv skrive personoplysninger i fritekst.
- `GET /health` er et internt driftstjek. `/evaluations` og `/templates` kræver en gyldig Mercantec Auth-token med underviser- eller administratorrolle. LUPs .NET-API kontrollerer rollen, og tjenesten validerer tokenet igen med RS256, JWKS, nøgle-id, udsteder, målgruppe og udløbstid.
- En undervisers signerede `sub` slås op direkte i `Teacher.externalId`. Ved første adgang oprettes en ny række med en tilfældig adresse under `eval.invalid` i den påkrævede ældre e-mailkolonne. Et identisk navn eller en identisk e-mail giver aldrig adgang til eksisterende data. Ældre rækker uden `externalId` kræver eksplicit tilknytning ved dataflytningen.
- Kun ejeren kan arbejde med evalueringen, dens svar, rapporter og AI eller gemme spørgsmålene som skabelon. Skabeloner er fælles og kan redigeres af alle undervisere som i Evaluering. De indeholder ingen besvarelser.
- Når første besvarelse er gemt, låses spørgsmålsstrukturen. Titel og hold kan stadig ændres. Brug en kopi fra en skabelon til nye spørgsmål. PostgreSQL-rækkelåse koordinerer indsendelser, ændringer og lukning. Hver spørgsmål-/matrixrække accepteres kun én gang pr. besvarelse. Selvstændige anonyme indsendelser har intet fælles bruger-id, så POST-kald må ikke genprøves automatisk.
- Kun når ejeren bruger en AI-funktion, sendes de relevante oplysninger til OpenAI. Rapporterne kan inkludere fritekstsvar. Uden API-nøgle returnerer AI-kald 503, og resten fungerer stadig.

## Drift

Compose opretter databasen `lup_evaluering` og en dedikeret rolle inden første opstart. `docker-entrypoint.cjs` bygger forbindelsesstrengen og kører `prisma migrate deploy` før NestJS starter. Dataflytning foregår separat. Der er ingen seed, genimport eller nulstilling ved genstart.

| Variabel | Formål |
| --- | --- |
| `EVAL_DATABASE_HOST`, `EVAL_DATABASE_NAME`, `POSTGRES_USER` | PostgreSQL-vært med valgfri port, databasenavn og begrænset rolle |
| `POSTGRES_PASSWORD_FILE` | Hemmelighed monteret som en skrivebeskyttet fil, læsbar for UID 1000 |
| `POSTGRES_PASSWORD` | Bruges kun hvis der ikke er valgt en fil |
| `DATABASE_URL` | Fuld forbindelse til lokal test. Har forrang over de øvrige databasevariabler |
| `AUTH_ISSUER`, `AUTH_AUDIENCE`, `JWKS_URI` | LUPs Mercantec Auth-konfiguration |
| `OPENAI_API_KEY`, `OPENAI_MODEL` | Valgfrie AI-indstillinger. Standardmodellen er `gpt-4o-mini` |

## Lokal kontrol

Brug Node 22.12 eller nyere. Kør fra `eval-api`.

```powershell
npm ci
npx prisma generate
npm test
```

Integrationstesten kræver en separat, lokal PostgreSQL-testdatabase. Angiv dens forbindelse i `EVAL_TEST_DATABASE_URL` i det aktuelle miljø.

```powershell
$env:DATABASE_URL = $env:EVAL_TEST_DATABASE_URL
npx prisma migrate deploy
npm test
```

Testen starter NestJS og en lokal JWKS-server på ledige loopback-porte. Den bruger syntetiske brugere, rydder sine egne rækker op og erstatter OpenAI-kald med lokale testsvar. Uden `EVAL_TEST_DATABASE_URL` springes integrationstesten over. For at starte tjenesten lokalt med samme database kan du sætte `$env:API_HOST = '127.0.0.1'` og køre `npm start`.
