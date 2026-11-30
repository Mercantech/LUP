---
type: feature
status: done
tags:
  - feature
  - gdpr
  - sikkerhed
---

# GDPR og brugerrettigheder

## Problem

Brugere (elever/undervisere) skal kunne forstå, hvilke personoplysninger platformen behandler, og udøve grundlæggende rettigheder (indsigt og sletteanmodning), uden at vi bygger fuld DPO-proces i v1.

## Forslag

- Offentlig side `/privatliv` (formål, datakategorier, Auth vs app vs Lectio, kontakt).
- Authenticated `/rettigheder`: JSON-eksport + sletteanmodning.
- API under `/api/privacy/*`.
- Principper i [[ADR-002-gdpr-principper]].

## Acceptkriterier

- [x] `/privatliv` offentlig
- [x] `GET /api/privacy/export`
- [x] `POST /api/privacy/deletion-request`
- [x] Links fra nav/profil
- [x] ADR + denne note

Wordle, Dagens ord, Taljagt og Dagens rute gemmer den officielle rundes dato, træk og status med spillerens Auth-sub. Dagens rute gemmer start, mål og de lande, spilleren har afsløret. Ved gennemførelse gemmes den fundne rute. Eksporten viser også antallet af grænsekryds og ekstra gæt. Ældre runder bevarer de registrerede rejsetrin og gæt fra den tidligere spilform.

Brugeren kan hente sine egne runder med privatlivseksporten. Ved en verificeret sletteanmodning skal drift også slette rækker fra `wordle_plays` og `daily_game_plays`, der matcher brugerens `UserSub`. Dagens fælles opgaver og planlægningsnøgler er fælles driftsdata uden brugeroplysninger.

Ranglister i minispil kræver, at spilleren aktivt vælger at vise sit LUP-visningsnavn og sine scoretal. Valget gælder for den fælles rangliste og brugerens hold. Indstillingen fremgår af privatlivseksporten. Slet spillerens række i `daily_game_ranking_preferences` ved en verificeret sletteanmodning. Sletning af det valgte profilnavn fjerner også tilmeldingen.

## Afhængigheder

- Auth (JWT / `sub`)
- Senere: domæne-DB (#4) til rigtig sletning/eksport af Membership m.m.

## Risks

- Bruger forveksler app-sletning med Auth/Lectio-sletning — teksten skal være tydelig.
- Eksport må ikke lække tokens.

## Out of scope

- Automatisk sletning i Mercantec Auth / Lectio
- Juridisk godkendt samtykke-flow
- Retention-jobs

## Relateret

- [[Ansvarsområder]] — Sikkerhed / GDPR (Fælles)
- [[Feature-oversigt]]
- [[Sprints]]
- Issue [#18](https://github.com/Mercantech/Mercantec.tech/issues/18)
