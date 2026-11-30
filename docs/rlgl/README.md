# Red Light, Green Light i LUP

LUP har én fælles bane. Åbn `/rlgl` for at følge den live. Undervisere kan åbne `/rlgl/admin`, skifte lys, ændre indstillinger og starte en ny runde. En ny runde fjerner placeringer og rydder frakoblede spillere. Arduinoer, der allerede er tilsluttet, fortsætter automatisk.

Spiltilstanden ligger i API'ets hukommelse og nulstilles ved genstart. Op til 32 Arduinoer kan være på banen samtidig. Signalstyrken viser en relativ placering på banen, og løbestregen holder den sidste friske måling ved signaludfald. Standardmålet er −30 dBm eller stærkere ved grønt lys. Spillerens accelerometer registrerer bevægelse på rødt efter en kort bremsetid. Spilleren er ude resten af runden, medmindre spilleren allerede er kommet i mål.

## Kalibrér ved målstregen

På `/rlgl/admin` kan læreren trykke **Stop**, holde en spillers Arduino ved den valgte målstreg i samme højde og retning som under spillet og trykke **Kalibrér ved mål** ud for spilleren. Hold den stille, indtil der står **kalibreret**. Gentag ved samme streg for de andre spillere. LUP bruger medianen af fem nye scanvinduer og giver 2 dB spillerum. Ved manglende signal udløber forsøget efter 30 sekunder. Den tidligere grænse gælder, indtil en ny kalibrering er færdig.

Løbestregen viser medianen af op til fem friske scanvinduer. På grønt skal tre af de seneste fem, herunder det nyeste, nå spillerens mål. Målingerne skal ligge inden for ti sekunder, og efter mere end fem sekunders signalpause tæller LUP forfra. Uden kalibrering gælder fællesgrænsen på 30 som standard. En ændring af fællesgrænsen flytter også de kalibrerede mål tilsvarende. Kalibreringen følger enheden mellem runder, så længe den er registreret på banen. Ved API-genstart eller fjernelse fra banen skal den kalibreres igen.

## Klargør hver Arduino én gang

1. Behold GOAL-koden og den eksisterende ændring i `GAP.cpp`. Spillernes sketch ligger i `ble_player_lup` og bruger ArduinoHttpClient, ArduinoJson 7, WiFiNINA 2.x, ArduinoBLE 2.x og Arduino_MKRIoTCarrier.
2. Kopiér `secrets.example.h` til `secrets.h`. Udfyld `SSID`, `PASS` og `RLGL_DEVICE_KEY`. En underviser kan hente den fælles nøgle under **Vis Arduino-nøgle** på `/rlgl/admin`. Brug samme nøgle til alle spillerne og hold `secrets.h` lokalt.
3. Upload sketchen. Enheden tilslutter sig banen automatisk, når den har Wi-Fi, og prøver igen ved afbrydelse. Serial Monitor kan bruges til at se forbindelsesstatus. WiFiNINA skal have tillid til webstedets TLS-certifikat.

Spillerens første LED viser status. Hvid betyder, at LUP-forbindelsen og målsignalet er tilgængelige. Gul betyder, at en af dem mangler. Rød betyder, at Bluetooth-scanningen er stoppet. De fire andre LED'er viser spillet samlet. Rød og grøn følger lyset, blå betyder mål, og lilla betyder ude. Ved stop slukker spillelyset for deltagere, der stadig er med. Mål og ude vises til næste runde. Uden forbindelse til LUP er alle fire spil-LED'er slukket.

I Docker gemmes Arduino-nøglen i API'ets vedvarende nøglevolumen under `rlgl/device-key`. Den overlever nye runder og deploys. Ved kørsel uden Docker kan `DataProtection__KeyDirectory` pege på en skrivbar, vedvarende mappe. Uden den indstilling lever nøglen, indtil API-processen stopper.

## Protokol og test

Arduinoen åbner `wss://lup.dk/api/rlgl/connect` og sender `{ "key": "…", "deviceId": "782184AA6E9A" }` som første tekstbesked. Derefter sender den målinger som `{ "rssi": -45.2, "rawRssi": -48, "samples": 1, "fresh": true, "signalAgeMs": 0 }`. Svaret indeholder `light`, `round`, `alpha`, `intervalMs`, `threshold`, `place`, `isOut` og `redPhase`. Når accelerometeret registrerer bevægelse, sender spiller-sketch V0.6 også `motionRedPhase` med fasen, hvor bevægelsen skete. Enheder deler nøglen, så den bør kun udleveres til dem, der klargør hardware.

Spilsiden henter automatisk opdateringer fra `GET /api/rlgl/snapshot` med LUP-login. `POST /api/rlgl/control` og `GET /api/rlgl/device-key` kræver underviseradgang.

Kør `dotnet test tests/Mercantec.Tech.Api.Tests --filter FullyQualifiedName~Rlgl` og `dotnet build web`. Afprøv også Wi-Fi-genforbindelse, BLE og TLS med fysisk Arduino.
