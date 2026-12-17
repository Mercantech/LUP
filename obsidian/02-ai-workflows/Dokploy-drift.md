---
type: workflow
status: active
tags:
  - dokploy
  - hosting
  - ai
---

# Dokploy-drift

Brug [Deployment i LUP](https://lup.dk/notion/cae2b3bf-5d25-458e-b567-073cd5074c4a) til den fælles teori. Kapitlet [Fra Git til drift med Dokploy](https://lup.dk/notion/f357faac-317b-4c53-a297-dcb65267ad9c) viser vejen fra Git-revision til en verificeret release. Herunder står LUP-projektets konkrete driftsindstillinger.

## Domæne

| Miljø | Host |
|-------|------|
| **Prod (primær)** | **`mercantec.tech`** (apex — **intet** subdomæne) |
| **Prod (alias)** | **`lup.dk`** (+ `www.lup.dk`) — samme `web`:3000 |
| Dev (senere) | aftales separat (branch + env) — ikke hardcod i kode |

Dokploy: domain på service **`web`**, port **3000**. For mercantec.tech / lup.dk bag Cloudflare: følg org-praksis (`certificateType` / https ift. tunnel).

`lup.dk` er Traefik-labels på `web` (Host `lup.dk` eller `www.lup.dk`). Alternativt Dokploy MCP `domain-create` for begge hosts. DNS/Cloudflare skal pege apex + www til **samme origin/tunnel** som `mercantec.tech`.

## Fra main til produktion

Push kildekode til `main`. [LUP images](https://github.com/Mercantech/LUP/actions/workflows/lup-images.yml) bygger seks Linux-images i tre parallelle job med Docker Bake. De ligger i [GitHub Container Registry](https://github.com/orgs/Mercantech/packages/container/package/lup) med tags som `web-<commit>`. Pakken er offentlig, inklusive de genererede slidefiler. Hold alle miljøværdier og nøgler i Dokploy.

Når alle tre byggejob er gennemført, sammenligner `scripts/dokploy-compose.mjs` den genererede produktionsopsætning med kilden. Kun `build` bliver erstattet af `image` med SHA-256-digest. Begge init-tjenester deler image med deres respektive tjeneste. Workflowet kontrollerer anonym læseadgang til alle seks images og tjekker, at committen stadig er nyest på `main`.

GitHub Actions opdaterer derefter `mags/dokploy-lup`. Grenen har separat historik og indeholder kun de to Compose-filer. Den genereres automatisk. Ret Compose i `main`, så ændringerne kommer med ved næste push.

### Indstillinger og kontrol

- Behold GitHub som kilde i Dokploy. Vælg `Mercantech/LUP`, gren `mags/dokploy-lup`, sti `./docker-compose.yml` og automatisk deployment ved push. GitHub App leverer hændelsen. GitHub Actions behøver ingen nøgle til Dokploy.
- Bevar det nuværende projektnavn, env-fil og alle `-f`-argumenter i rækkefølge, inklusive værtens private override. Brug `up -d --no-build --pull missing --remove-orphans`. Nye digests hentes ved behov. Den lokale Compose-kommando er uændret.
- En grøn kørsel i Actions viser, at udgivelsen er klar. Kontrollér særskilt i Dokploy, at de nye containere startede. Feltet `Source` i udgivelsescommittet peger på den oprindelige commit i `main`. Sammenlign `revision` i `/release.json` og `/api/platform-updates/deployment` med `node release-news/fingerprint.mjs .` fra et rent checkout af den commit. Selve udgivelsesobservatøren følger fortsat `main`.
- Ved fejl før publicering fortsætter den seneste udgivelse. Ret fejlen i `main` eller kør workflowet igen på seneste `main`. Hvis Dokploy fejler, så kontrollér pull og opstart i deploymentloggen. Ved behov for tilbagerulning skal du først tjekke databasekompatibiliteten. Tilbagefør den fejlbehæftede ændring på `main` for at udgive en rettet version. Bevar volumenerne.

## Netværk (påkrævet)

Produktionsstakken **Mercantec.tech → Production** genbruger sin eksisterende private Docker-bridge. Tilføj `-f ./docker-compose.production.yml` efter `-f ./docker-compose.yml` i Dokploys Compose-kommando. Behold projektets navn, som bestemmer navnene på bridgen og datavolumenerne. Hvis bridgen har et særskilt navn, sæt `LUP_PRIVATE_NETWORK_NAME` til navnet på den bridge, produktionsdatabasen allerede bruger. Brug **Deploy** til at starte produktion, så Dokploy bruger kommandoen med begge Compose-filer.

1. `default` er det private net for databasen, API'et, collaboration og object storage. Web bruger også `dokploy-network` til Traefik.
2. Aliaser på det private net er **`mercantec-tech-api`**, **`mercantec-tech-db`** og **`mercantec-tech-minio`**.
3. Nginx bruger `resolver 127.0.0.11` og `set $upstream_api http://lup-api-internal:8080`.
4. Connection string: `Host=mercantec-tech-db`
5. Object storage går fra API'et til `http://mercantec-tech-minio:9000` med S3 path-style. `MINIO_ROOT_USER` og `MINIO_ROOT_PASSWORD` skal være udfyldt i Dokploy. Produktionsoverlayet afviser tomme værdier før opstart og bruger de samme credentials i MinIO, initialisering, API og previewworker.
6. Image: **`pgsty/silo`** (pinned tag i compose). Brug **ikke** `quay.io/minio/minio` / `quay.io/minio/mc` — Quay returnerer **401** (community-images fjernet).
7. Produktionsoverlayet tilslutter kun MinIO til det private net, sætter `traefik.enable=false` og fjerner arvede routerlabels og publicerede porte. Browseren henter filer gennem LUPs API med de eksisterende adgangskontroller og mediebilletter. Offentlige karakteroriginaler bruger den eksisterende katalogkontrollerede nginx/API-rute. MinIO Console kan tilgås lokalt på `http://localhost:9001` med `docker-compose.local.yml`.

Behold produktionsprojektets navn og eksisterende datavolumener. PostgreSQL bruger `mercantec_tech_pg`, og MinIO bruger `mercantec_tech_minio` under samme Compose-projekt. Produktionsoverlayet ændrer kun adgangen til object storage.

Proxyér **aldrig** til generisk `http://api:...` på det delte net.

## .NET API

- `DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE=false`
- `ASPNETCORE_URLS=http://+:8080`
- Connection string fra **env** (`ConnectionStrings__Default` / `CONNECTION_STRING`)

## MCP-flow

Brug **Dokploy MCP** (ikke ad hoc curl):

1. Compose peger på GitHub repo/branch + `composePath`
2. `compose-saveEnvironment` (`createEnvFile: true`) — `CORS_SPA_ORIGINS` skal inkludere `https://mercantec.tech;https://lup.dk;https://www.lup.dk` (+ lokale origins efter behov)
3. `domain-create` → host **`mercantec.tech`**, service `web`, port 3000
4. `domain-create` → host **`lup.dk`**, service `web`, port 3000 (og evt. `www.lup.dk`) — eller stol på Traefik-labels i compose
5. Kontroller, at Compose-kommandoen inkluderer `docker-compose.production.yml`, og at MinIO kun har det private net og `traefik.enable=false` i den effektive konfiguration.
6. Automatisk push fra Actions starter deployment. Brug `compose-deploy` til at genkøre den seneste udgivelse manuelt.
7. Fejl: `deployment-readLogs` / `compose-readLogs`

Typiske fejl: subnet-pool, inotify, localhost-DB, nginx upstream DNS.

## Relateret

- [[Stack-og-hosting]]
- [[Deploy-Dokploy]] (prompt)
- [[Husregler-fra-Cursor]]
- Issue #5 (Dokploy setup)
