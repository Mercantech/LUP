# Lærervejledning til Næsebladet og plads 42

Åbn [kapiteloversigten i LUP](https://lup.dk/slides/http-mqtt-amqp/#kapitler) med login. Kapitlerne kan bruges hver for sig. Brug piletasterne til det styrede forløb eller knapperne på tavlen til egne forsøg. Parkeringskælderen er en lokal simulation. Skolens to eksterne øvelser kræver internet.

Begynd med [mysteriet om plads 42](https://lup.dk/slides/http-mqtt-amqp/#mysteriet). Bilen er kørt. Appen viser ledigt, men skiltet viser optaget. Lad eleverne skrive ned, hvem der sidst har hørt fra sensoren, og hvilket bevis de mangler.

## [H1 · HTTP og HTTPS](https://lup.dk/slides/http-mqtt-amqp/#h1)

Stop ved [serverens svar](https://lup.dk/slides/http-mqtt-amqp/#svaret). Dæk JSON-indholdet. Kan bilisten ud fra `200 OK` afgøre, om pladsen er ledig?

**Facit.** Opslaget lykkedes. Først `"occupied": false` viser, at pladsen var ledig ved måling 18. En sikker forbindelse kan godt levere en gammel måling. Bed eleverne forklare, hvad et nyt opslag kan ændre.

## [H2 · API og TLS 1.3](https://lup.dk/slides/http-mqtt-amqp/#h2)

I [TLS-forsøget](https://lup.dk/slides/http-mqtt-amqp/#tls-lab) vælges **Normal drift**. Gå frem til trin 5 af 6. Skift mellem **App**, **Server** og **Tilskuer**. Hvem kan læse stien `/spaces/42`?

**Facit.** App og server kan læse stien. Tilskueren kan i dette håndtryk se de første hilsner, men HTTP-kaldet er krypteret. Skift til **App**, gå til trin 6, og sammenlign to fejl.

- **Forkert navn** får appen til at afvise certifikatet. Serveren modtager intet HTTP-kald.
- **HTTP 503** viser, at TLS lykkedes. Serveren svarer, at den midlertidigt er utilgængelig. Pladsens status er stadig ukendt.

## [H3 · MQTT](https://lup.dk/slides/http-mqtt-amqp/#h3)

Åbn [skiltforsøget](https://lup.dk/slides/http-mqtt-amqp/#mqtt-lab). Vælg **Nulstil**, **Afbryd skilt**, **Kør bilen ud** og **Tilslut skilt**. Gentag fra **Nulstil**, men slå **RETAIN** fra, inden bilen kører.

**Facit.** Backend får måling 18 i begge forsøg. Skiltet starter en ny session og abonnerer igen. Med RETAIN får det straks måling 18. Uden RETAIN har brokeren her ingen gemt værdi, så skiltet viser stadig måling 17.

Prøv [skolens MQTT-demo](https://mqtt.mercantec.tech/#demo) med fiktive data. Lad eleverne forudsige, hvilke af de tre filtre der matcher alarmen. Alle tre matcher, så én besked kan nå både dashboard, mobil og log.

## [H5 · AMQP 1.0](https://lup.dk/slides/http-mqtt-amqp/#h5)

Åbn [betalingsforsøget](https://lup.dk/slides/http-mqtt-amqp/#amqp-lab). Vælg **Giv plads til én**, **Overfør én** og **Acceptér én**. Hvorfor venter B og C stadig?

**Facit.** Overførslen af A brugte den ene kredit. `Accepted` angiver udfaldet for A. Her styrer modtageren kredit manuelt og må give plads igen. Nulstil, giv plads tre gange og overfør alle tre, før I accepterer den første.

Sammenlign med [skolens RabbitMQ-side](https://rabbitmq.mercantec.tech/#protokoller), der bruger **AMQP 0-9-1**. I [Seks målinger](https://rabbitmq.mercantec.tech/#sensor) deler to modtagere arbejdet på én kø. Fordelingen kan være skæv. Med to matchende køer kan begge få alle seks målinger.

## [Finale · Hele parkeringskælderen](https://lup.dk/slides/http-mqtt-amqp/#finale)

Bliv på samme trin og brug tavlens knapper. Bed klassen forudsige resultatet før hvert valg.

1. Vælg **Nulstil**, **Afbryd skilt**, **Stop modtager** og **Kør bilen ud**. API’et har måling 18, app og skilt viser 17, og én betaling venter.
2. Vælg **Tilslut skilt** og **Hent status**. Skiltet får brokerens gemte status ved et nyt abonnement. Appen henter sit eget svar over HTTPS.
3. Vælg **Fejl før kvittering** og **Start modtager**. Betalingen er bogført, men køen mangler en kvittering. Lad holdet gætte, hvad der sker ved endnu en start.
4. Vælg **Start modtager** igen. Kontrollér, at køen er tom, og at to leveringer har givet én bogføring. Modtageren genkender betalings-id’et `P42-1` ved genlevering.

Slut med [beviset for betalingen](https://lup.dk/slides/http-mqtt-amqp/#bevis). Bed eleverne begrunde, hvorfor de vil tælle bogføringer frem for leveringer, og hvad de ville kontrollere hos en ekstern betalingsudbyder.

## Primære kilder

- [RFC 9110 om HTTP-svar](https://www.rfc-editor.org/rfc/rfc9110.html#section-15) og [RFC 8446 om TLS 1.3-håndtrykket](https://www.rfc-editor.org/rfc/rfc8446.html#section-2).
- [OASIS MQTT 5.0](https://docs.oasis-open.org/mqtt/mqtt/v5.0/mqtt-v5.0.html), især afsnit 3.3.1.3 om RETAIN og 4.3 om QoS.
- [OASIS AMQP 1.0, del 2 om transport og kredit](https://docs.oasis-open.org/amqp/core/v1.0/os/amqp-core-transport-v1.0-os.html) og [del 3 om leveringsudfald](https://docs.oasis-open.org/amqp/core/v1.0/os/amqp-core-messaging-v1.0-os.html).
