# LUP – Lokal UndervisningsPlatform

Central læringsplatform for undervisning (Kasper & Mathias).

[LUP i Discord](discord-bot/README.md) giver elever genveje til søgning og klassespil samt dagens Taljagt med tal og mål direkte i Discord.

På `/characters` kan alle møde Game Design-underviseren LUPP, Vatson fra Videnscenter for Automation og Teknologi (VATek), Raymond fra SQL-H1 og Bæver/Ræv fra Sikkerhed og test. Hver karakter har sin egen underside. VATek er et separat univers, hvor Kasper arbejder; Vatsons profil linker til VATek.dk og centerets Videnscenterportal. LUPPs originale Notion-billeder og Raymonds SQL-H1-illustrationer er genbrugt. Se [karaktersiderne](obsidian/03-features/Karaktersider.md).

Repository og domæne hedder fortsat `Mercantec.tech` / `mercantec.tech`.

## Start Blazor-appen

Den aktuelle LUP-flade ligger i web/. Start lokalt fra repoets rod:

~~~bash
dotnet run --project web
~~~

Åbn **http://localhost:3000**. HTTP-startprofilen bruger denne port, fordi den er registreret til Mercantec Auths lokale callback. Login bruger fortsat Mercantec Auth. For rigtige hold- og Lectio-data skal API og Postgres også køre; se Docker-opstart nedenfor. Grundtemaerne vælges under **profil → Udseende**: System, Lyst, Mørkt, Jul, Nytår og Hacker. Temavalg findes også før login. I Nytår skyder den lilla figur fyrværkeri mod programmeringsfejl og dele af interfacet. Spillet har seks fejltyper, fem kombinerbare boosts og stigende fart uden tidsgrænse; afslutning gendanner siden. Temaoverblik: [Temaer og nytår](obsidian/03-features/Temaer-og-nytaar.md).

[Julegaver og sne](obsidian/03-features/Julegaver-og-sne.md) beskriver rigtig gavelevering mellem konti, modtagere og sneindstillinger. Begge brugere skal bruge samme API/database.

[Designgennemgangen](obsidian/03-features/Blazor-designgennemgang.md) beskriver, hvad der er genskabt i Blazor, og hvilke datakoblinger der stadig mangler.

## Anonym evaluering

Elever åbner [lup.dk/eval](https://lup.dk/eval) og indtaster holdets kode. Et direkte link har formen `/eval/KODE`. Undervisere finder **Evalueringer** under **Underviserværktøjer**. Oprettelse, deling, adgangskontrol og resultater ligger fortsat i [Evaluering](https://github.com/Mercantech/Evaluering).

Nginx serverer elevsiden som et selvstændigt dokument uden LUPs loginopstart. Den genbruger spørgetyper, skalaer og betingelser fra Evaluering. Formularen holder svarene i hukommelsen, og kun synlige svar sendes. LUPs API videresender kun kodeopslag og svar til Evaluering. Dit navn, din konto, cookies og klientens IP-adresse sendes ikke videre med besvarelsen. Underviseren kan læse den enkelte besvarelse, så undgå personlige oplysninger i fritekst.

Docker bygger siden sammen med web. Ved lokal udvikling uden nginx kører du `npm --prefix editor run dev:eval` og åbner `/eval` på Vites adresse. Angiv eventuelt `EVAL_DEV_API` for LUP-API'ets origin (standard `http://localhost:8080`). LUP-API'et bruger `EVAL_API_URL` i Compose eller `Eval__ApiUrl` ved direkte kørsel. Standardadressen peger på den rigtige evalueringstjeneste. Brug en separat testinstans til prøvesvar.

Med afhængighederne i `release-news` og Playwright Chromium installeret tester `node tests/eval-browser.mjs http://127.0.0.1:5173` hele elevforløbet med fiktive API-svar. Browserkontrollen blokerer rigtige indsendelser.

## LUP Arena

[LUP Arena](obsidian/03-features/LUP-Arena.md) på `/arena` er et platformskampspil med profilavatarer, tre baner, lokal CPU-træning og serverstyret online multiplayer for 2–4 spillere. Opret et rum, del invitationen, og spil fra hver sin computer. Online bruger det eksisterende login/API; træning kan spilles uden login.

## Den oprindelige designreference

Den oprindelige klikbare designreference ligger i [`design/lup/`](design/lup/README.md). Fra repoets rod:

```bash
python -m http.server 3001 --bind 127.0.0.1 --directory design/lup
```

Åbn **http://localhost:3001**. På Windows kan [`design/lup/start.cmd`](design/lup/start.cmd) også dobbeltklikkes. Visningen kræver hverken .NET, database, login eller en API-nøgle; lokale valg gemmes i browseren. Docker-opstart står i [designets README](design/lup/README.md).

Det er UI-skabelonen til samarbejdet, ikke en erstatning for Blazor-/API-appen. Se [LUP-design og leveranceplan](obsidian/03-features/LUP-design-og-leveranceplan.md) og [den samlede featureplan](obsidian/03-features/Feature-oversigt.md).

## Den eksisterende .NET-app

[Forløbseditor på `/notion`](obsidian/03-features/Forloebseditor.md) er en selvhostet testversion med BlockNote, Yjs, Hocuspocus og holdbaseret adgang. Dokumentationen beskriver opsætning, kommandoer og deployment.

[Matematikvideoer med Manim](tools/manim/README.md) viser, hvordan du renderer grafer og formler som MP4 og lægger videoerne på en undervisningsside.

[Min notesbog og logbog](obsidian/03-features/Logbog.md) på `/notebook` følger eleven på tværs af hold med noter, skabelonbaseret logbog, søgning, backlinks, graf og valgfri læsedeling. Alle undervisere kan læse og kommentere. Læreroversigten ligger på `/teacher/notebooks`, og det fælles skabelonbibliotek på `/teacher/notebook-templates`.

**Stack:** .NET 10 — Blazor WebAssembly PWA (`web/`) + ASP.NET Core API med controllers (`api/`) + Postgres.

Planlægning: [`obsidian/`](obsidian/) — [Start her](obsidian/00-home/Start%20her.md).  
Sprints: [Project #9](https://github.com/orgs/Mercantech/projects/9/views/1) · [Sprints](obsidian/03-features/Sprints.md).

## Struktur

| Sti | Indhold |
|-----|---------|
| `api/` | .NET 10 Web API + EF/Postgres (Forløb, Hold, Membership) |
| `web/` | Blazor WASM PWA + nginx i Docker |
| `docker-compose.yml` | Projektspecifikt net; kun web og MinIO-console på `dokploy-network` |
| `docker-compose.local.yml` | Lokale porte uden `dokploy-network` |
| `design/lup/` | Selvstændig klikbar LUP-designreference (port 3001) |
| `obsidian/` | AI-workflows, features, badges |

**Aliases:** `mercantec-tech-api` · `mercantec-tech-db` · `mercantec-tech-minio`  
**Prod:** [`https://mercantec.tech`](https://mercantec.tech) (apex) · alias [`https://lup.dk`](https://lup.dk)  
**Auth:** client_id `mercantec-tech` — se [Auth-Mercantec](obsidian/02-ai-workflows/Auth-Mercantec.md)

## Docker (anbefalet lokalt)

```bash
# Start
docker compose -f docker-compose.yml -f docker-compose.local.yml up --build

# Stop
docker compose -f docker-compose.yml -f docker-compose.local.yml down
```

| Service | URL |
|---------|-----|
| Web | http://localhost:3000 |
| API health | http://localhost:8080/api/health (eller `/api/health` via web) |
| MinIO S3 API | http://localhost:9000 |
| MinIO Console (admin UI) | http://localhost:9001 |
| Login | http://localhost:3000/login |

Kopiér `.env.example` → `.env` ved behov (secrets commit'tes ikke). MinIO-credentials sættes via `MINIO_ROOT_USER` / `MINIO_ROOT_PASSWORD` (aldrig i git). Image: `pgsty/silo` (ikke `quay.io/minio/*` — de returnerer 401).

### MinIO Console (admin UI)

1. Start med lokal overlay (porte **9000** / **9001**):  
   `docker compose -f docker-compose.yml -f docker-compose.local.yml up -d minio`
2. Åbn **http://localhost:9001** (eller http://127.0.0.1:9001).
3. Log ind med `MINIO_ROOT_USER` / `MINIO_ROOT_PASSWORD` fra `.env`.

I produktion holder `docker-compose.production.yml` MinIO på det private net. LUPs API bruger `mercantec-tech-minio:9000` med `MINIO_ROOT_*` fra Dokploy.

Fil-upload (underviser, kræver JWT): `POST /api/files` (multipart). Status: `GET /api/files/status`. Download: `GET /api/files/{key}`.

## Lokal udvikling (uden Docker)

```bash
dotnet run --project api --launch-profile http
dotnet run --project web
```

- API: `http://localhost:8080` — `GET /api/health`
- Web: `http://localhost:3000` med HTTP-startprofilen; Development peger API mod port 8080. Brug `dotnet run --project web --launch-profile http`, hvis din IDE vælger en anden profil.

## Domæne-API (stubs)

Kræver Bearer JWT. Underviser/Admin til create.

| Metode | Sti |
|--------|-----|
| GET/POST | `/api/forloeb` |
| GET | `/api/forloeb/{id}` |
| GET | `/api/holds/{id}` · `/api/holds/{id}/memberships` |
| POST | `/api/holds/{id}/memberships` |
| GET | `/api/me/memberships` |

Julegaver: `POST /api/gifts/profile`, `GET /api/gifts/recipients`, `GET/POST /api/gifts` og `POST /api/gifts/{id}/open`. Alle kræver login; se [adgangsregler og drift](obsidian/03-features/Julegaver-og-sne.md).

Afstemninger: `GET /api/polls/holds`, `GET/POST /api/polls`, `GET /api/polls/{id}`, `POST /api/polls/{id}/answer` og `POST /api/polls/{id}/state`. Se [oprettelse, adgang og tavlevisning](obsidian/03-features/Afstemninger-og-stemning.md). Delte API-/Blazor-kontrakter ligger i `shared/`; begge Docker-builds bruger repoets rod som kontekst.

Migreringer køres automatisk ved API-start (`Database.Migrate()`).

## Test

```bash
dotnet test tests/Mercantec.Tech.Api.Tests
node --test tests/lup-ui.test.cjs
dotnet build web
```

Gave- og afstemningstestene bruger en isoleret SQLite-database; ingen rigtige gaver eller elevsvar sendes. Sneens tre regressionstests bruger Nodes indbyggede testkører uden npm-afhængigheder.

## Dokploy

Et push til `main` starter [LUP images](https://github.com/Mercantech/LUP/actions/workflows/lup-images.yml). GitHub Actions bygger seks images, validerer Compose og opdaterer `mags/dokploy-lup`. Dokploy henter de færdige images automatisk. Se [Dokploy-drift](obsidian/02-ai-workflows/Dokploy-drift.md) for indstillinger, kontrol og tilbagerulning.

I produktion bruger `web` port 3000 bag Traefik på `mercantec.tech`, `lup.dk` og `www.lup.dk`. API, database, MinIO og collaboration ligger bag web på interne netværk. Miljøværdierne ligger i Dokploy.

## Scaffold-check (#1)

- [x] API med health-endpoint
- [x] Web (Blazor PWA) der bygger
- [x] Privat netværk pr. Compose-projekt og fælles ingress til Traefik
- [x] `docker-compose.local.yml`
- [x] README med compose-kommandoer
