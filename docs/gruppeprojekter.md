# Fra hold til gruppeprojekt

Denne vejledning dækker holdguiden, gruppeprojekterne og afprøvningen før udgivelse. Nye grupper får automatisk et projekt. Eksisterende grupper flyttes fra holdets projektindstillinger.

## Sådan arbejder underviseren

1. Åbn **Mine hold → Nyt hold**. Vælg manuelt eller Lectio. Angiv navn, klasse, periode og eventuelle medundervisere. Du er ansvarlig underviser. Medundervisere vælges blandt eksisterende holdoprettere med en LUP-profil. Der kræves stadig en underviserrolle ved brug.
2. Vælg en undervisningsplan for H1–H6, et valgfag eller en egen plan. Tilpas undervisningsforløb, mål og udvalgte standardquests. Kladder er skjult for eleverne. Udgiv også forløbet, hvis de tilknyttede quests skal være tilgængelige med det samme.
3. Gennemgå eleverne. Manuel tilføjelse understøtter søgning i Lectio, Lectio-id og Auth-id. Vælg enmandsgrupper, manuel inddeling, lodtrækning eller senere inddeling. Ens gruppenavne i guiden samler eleverne. Elever uden gruppenavn afventer inddeling.
4. Vælg et navnemønster med `{gruppe}`, og angiv om projekterne skal knyttes til forløbet. En ny gruppe får automatisk et projekt, også når gruppen oprettes senere via andre dele af LUP. Et forslag i grupperouletten bliver først et projekt ved gemning.
5. Angiv Git-valgene. En allerede forbundet organisation kan vælges i guiden. Ellers gemmes ønskerne på holdet. Åbn **Projekter → Projektindstillinger** for at forbinde en organisation og oprette skabeloner. Gem Git-indstillingerne. Et standardrepo er privat og tomt. En skabelon giver hver gruppe sin egen kopi. Ved ét tilladt valg opretter baggrundstjenesten repoet. Ved flere vælger gruppen selv.
6. Vælg eventuelt den automatiske gruppequest for demovideo. Indstil gruppesæt, frist i dansk tid, XP og guld. Udgiv nu eller gem som kladde. På eksisterende hold kan en egnet gruppequest tilknyttes under **Projektindstillinger → Quests til demovideo**.
7. Kontrollér tallene under **Gennemse**. **Tilbage** bevarer de øvrige valg. **Gem kladde** gemmer én privat, versionskontrolleret kladde pr. underviser. Åbn **Nyt hold → Fortsæt kladde** for at hente den igen. **Opret hold** gemmer holdet og sender dig til holdets projekter. Hurtig oprettelse uden grupper er også fortsat mulig.

## Sådan arbejder eleverne

- Åbn **Mine projekter**, en gruppe på holdet eller linket fra en tilknyttet opgave. Projektets ID følger gruppen og ændres ikke ved omdøbning. Medlemmerne kan redigere projektets navn og beskrivelse. Underviseren kan ændre periode og vælge flere undervisningsforløb på samme hold.
- Under **Git og README** vælger gruppen fælles repo, hvis der er flere muligheder. Hver elev bekræfter sin egen GitHub-konto. Acceptér en eventuel invitation på GitHub og vælg **Bekræft min adgang**. Kun adgange i det LUP-administrerede team styres af LUP. Gennemgå også manuelle og nedarvede organisationstilladelser ved et gruppeskift.
- README læses fra standardgrenen ved åbning, med **Hent seneste** og hvert andet minut, mens editoren er åben. **Gem på GitHub** gemmer ændringen eller opretter et forslag, hvis grenen kræver godkendelse. Ved konflikt vises begge versioner. Et åbent forslag er stadig en afventende ændring. Gemte afleveringer beholder deres henvisning til den daværende commit, hvis den kunne hentes.
- **Notesbog** giver én fælles forside og én underside pr. medlems-ID. Alle aktive elever i gruppen kan redigere alle siderne. Underviseren kan læse og give feedback. Ved et skift lukkes gammel skriveadgang, mens sider og historik bevares. Den personlige logbog forbliver adskilt.
- Under **Video og billede** kan gruppen tilføje et projektbillede og en demovideo. Billeder kan være JPG, PNG eller WebP op til 12 MiB og 20 megapixel. Brug MP4 eller WebM op til 100 MiB til video. Et billede udløser ingen videoquest. Ved flere gyldige videoquests vælger eleven den konkrete opgave.
- LUP gemmer deltagerlisten, når en komplet video modtages. Efter verificeret behandling oprettes én fælles afleveringsversion og en godkendelse til deltagerne. Holdet viser både antal gruppeafleveringer og antal forskellige elever, der har løst en videoquest. Kontoløse deltagere bevarer medlems-ID til senere tilknytning. Gentagne kald og nye versioner giver ingen ekstra belønning for samme quest.
- En afbrudt browseroverførsel skal startes igen. En fuldt modtaget video med behandlingsfejl kan forsøges behandlet igen inden for 24 timer. En ændret eller lukket regel kan kræve en ny aflevering. Fejl i Git blokerer hverken notesbog eller aflevering. Quizzer, den personlige logbog, Game Design, uploadede spil og projektgalleriet har deres egne visninger. CV-editorens projektlink er privat.

## Flytning af et eksisterende hold

Åbn **Projekter → Projektindstillinger → Forhåndsvis overførsel**. Kontrollér gruppenavne, medlemstal, eksisterende GitHub-arbejdsområder, Game Design-quests og filer. Ved flere repos vælges højst ét som primært. Uafklarede forbindelser kan vente. Øvrige forbindelser og gamle commits bevares.

Vælg **Overfør grupper og valgte forbindelser**. Åbn prøvevisningen igen. En gentagelse må ikke give ekstra projektposter, notesbøger, medlemssider, afleveringer eller belønninger. Overførsel opretter ingen nye Git-repos. Først bagefter kan du særskilt aktivere Git for importerede grupper uden eksisterende repos. En ældre gruppe, der redigeres før overførsel, får også projekt og notesbog med Git sat på pause.

## Teknisk afprøvning og drift

- API'et kører EF-migreringerne ved start. Den første tilføjer projektdata, Git, medier og notesbogens projekttilknytning. Den anden tilføjer medundervisere. Tag en konsistent sikkerhedskopi af database og fillager før en reel opgradering. Afprøv først på en isoleret kopi uden produktionslegitimationsoplysninger.
- Byg web, API, `storage-worker`, `preview-worker` og `collaboration` fra samme revision. Opdatér også `release-news` med de nye optagelsesscenarier. Det isolerede konverteringstrin skal kunne køre FFmpeg. Sørg for at proxy og fillager tillader multipart-overførsler med plads til 100 MiB plus formularfelter.
- Gruppe, medlemmer, projekt og notesbog gemmes i samme transaktion. Git-provisionering og videobehandling fortsætter bagefter. En ny gruppe får altid et projekt på installerede versioner. Pausekontakten er pr. hold og gælder ny Git-oprettelse og automatisk videokreditering. Den er ikke en global funktionskontakt. Afprøv hele versionen i et separat miljø, hvis andre hold skal friholdes.
- Følg `project_repositories`, `project_git_grants`, `project_media_receipts`, `project_media_versions` og `project_import_log`. Ved fejl sammenholdes projekt-ID, upload-ID, afleveringsrevision og deltager-ID. Genforsøg kun det berørte trin. Undgå at kopiere adgangstokens eller private elevdata til logs.

### Prøvehold før frigivelse

| Prøve | Forventet resultat |
| --- | --- |
| Maja og Ali i Atlas, Noor i Nova. Gentag oprettelsen med samme nøgle | To grupper, to projekter, to fælles notesbøger og tre medlemssider |
| Vælg et tomt repo og en skabelon i en godkendt testorganisation med private repos | Hver gruppe har ét separat repo. Gentagelse og afbrudt Git-svar skaber ingen kopier |
| Ret README i begge systemer, også samme linje samtidigt | Ét commit pr. endelig ændring. Begge udkast kan sammenholdes ved konflikt. Et forslag afventer sammenfletning |
| Maja uploader en gyldig video gennem rigtigt fillager og begge workers | Én fælles aflevering, to løste elevresultater, Noor mangler stadig. Gentagelse giver ingen ekstra XP, guld eller badge |
| Skift et medlem under behandling, og prøv direkte links fra en anden gruppe | De oprindelige deltagere bevares. Aktive ressourcer følger den nye gruppe. Gamle live-sessioner afvises |
| Arkivér og gendan et enkelt projekt, et gruppesæt og et hold | ID'er og gemt historik bevares. Den aktive adgang følger arkivstatus |
| Prøv et eksisterende hold med flere repos to gange | Ingen nye repos eller belønninger fra gamle uploads. Valgt primært repo bevares |

### Pause og tilbagerulning

1. Kontrollér modtagne uploads og igangværende Git-job inden en planlagt pause. Holdets **Sæt automatik på pause** stopper nye automatiske handlinger. Hvis kun Git skal vente, bruges **Sæt Git-oprettelse på pause**. Allerede startede kald til GitHub kan stadig afsluttes.
2. Ved behov kan enkelte projekter arkiveres og gendannes under **Projektindstillinger**. Arkivér et helt gruppesæt under **Klassen**. LUP fjerner styret Git-adgang i baggrunden. Kontrollér fejlede kald og organisationens egne rettigheder særskilt.
3. Bevar database, fillager, Git-repos, historik, adgangslog og udbetalte belønninger. Undgå at køre en ældre binær version direkte mod projektnotesbøger med tom personlig ejer. Migreringerne afviser tilbagerulning med projektdata eller medundervisere. Hvis en komplet tilbagerulning er nødvendig, gendan en isoleret kopi fra før ændringen og afstem senere ændringer, før der skiftes miljø.
4. Kontrollér gamle og nye afleveringer, medlemskaber, Git-adgange og belønninger, før der genåbnes. Genoptag automatikken og kontrollér først ét hold.

### Afprøvning den 14. december 2026

- Alle 2.562 test bestod på den samlede version. Det omfatter 1.311 API-test, 1.098 webtest, 87 test af samarbejdstjenesten, 50 test af Nyt i LUP og 16 test af Discord-botten. NuGet-kontrollen af alle syv projekter, inklusive indirekte afhængigheder, fandt ingen kendte sårbare pakker efter opdateringen til 10.0.16.
- EF fandt ingen modelændringer uden migrering. PostgreSQL 17.5 i PGlite kørte den hidtidige struktur, begge nye migreringer og en gentagelse af opgraderingsscriptet. Testen bekræftede bevarelse af en eksisterende personlig notesbog, unikke projektforbindelser, korrekt ejerskab og blokering af en datatabsgivende tilbagerulning.
- Den byggede Blazor-grænseflade blev afprøvet med fiktive API-svar ved 1.440 og 390 pixels. Prøven omfattede seks trin, gem og genåbn kladde, tilbage, oprettelse, projektkort, Git, README, notesbog og historik. To samtidige Yjs-brugere og afbrudt skriveadgang blev også testet. Lokale FFmpeg-prøver konverterede MP4 og WebM og afviste en omdøbt PNG.
- Den nye holdguide blev afprøvet med almindeligt Mercantec-login og rigtige læseopslag mod Lectio Collector. Et anonymiseret hold med ni elever gav ni enmandsgrupper, projekter, notesbøger og medlemssider, ét forløb og én videoquest. Et gentaget kald oprettede ingen dubletter. Prøven brugte en database i hukommelsen. Ingen elevdata blev importeret til produktion.
- LUPs GitHub-klient læste og sammenlignede README fra en separat GitHub-gren. Skrivekald fra klienten blev udført via GitHub-forbindelsen. GitHub afviste den forældede filversion med HTTP 409. Fil og filtræ blev gendannet og sammenlignet med udgangspunktet. Private repos, skabelonkopier, teamrettigheder og rettighedsskift er dækket af automatiserede test med simulerede svar. Kontrollér organisationens egne rettigheder ved første tilslutning.
- I den isolerede Docker-prøve indgik web, API, PostgreSQL, S3-lager, videobehandling med FFmpeg og samarbejdstjenesten. Med tre fiktive elever blev der testet både et soloprojekt og et tomandsprojekt. Gyldige videoer gav én belønning pr. deltager. Afbrudt upload, ugyldig fil, samtidige uploads, udskiftning af video, delvis afspilning og adgang fra en fremmed gruppe blev også afprøvet. To elever kunne skrive samtidig i en fælles notesbog.
