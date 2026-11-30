# Red Light, Green Light i LUP

LUP har én fælles bane. Åbn `/rlgl` for at følge den live. Undervisere kan åbne `/rlgl/admin`, skifte lys, ændre indstillinger og starte en ny runde. En ny runde fjerner placeringer og rydder frakoblede spillere. Arduinoer, der allerede er tilsluttet, fortsætter automatisk.

Spiltilstanden ligger i API'ets hukommelse og nulstilles ved genstart. Op til 32 Arduinoer kan være på banen samtidig. Visningen bruger spillernumre, og signalstyrken viser en relativ placering på banen. En Arduino kan kun komme i mål med en frisk måling på grønt lys. Rødt lys pauser målregistreringen.

## Klargør hver Arduino én gang

1. Behold GOAL-koden og den eksisterende ændring i `GAP.cpp`. Spillernes sketch ligger i `ble_player_lup` og bruger ArduinoHttpClient, ArduinoJson 7, WiFiNINA 2.x, ArduinoBLE 2.x og Arduino_MKRIoTCarrier.
2. Kopiér `secrets.example.h` til `secrets.h`. Udfyld `SSID`, `PASS` og `RLGL_DEVICE_KEY`. En underviser kan hente den fælles nøgle under **Vis Arduino-nøgle** på `/rlgl/admin`. Brug samme nøgle til alle spillerne og hold `secrets.h` lokalt.
3. Upload sketchen. Enheden tilslutter sig banen automatisk, når den har Wi-Fi, og prøver igen ved afbrydelse. Serial Monitor kan bruges til at se forbindelsesstatus. WiFiNINA skal have tillid til webstedets TLS-certifikat.

I Docker gemmes Arduino-nøglen i API'ets vedvarende nøglevolumen under `rlgl/device-key`. Den overlever nye runder og deploys. Ved kørsel uden Docker kan `DataProtection__KeyDirectory` pege på en skrivbar, vedvarende mappe. Uden den indstilling lever nøglen, indtil API-processen stopper.

## Protokol og test

Arduinoen åbner `wss://lup.dk/api/rlgl/connect` og sender `{ "key": "…", "deviceId": "782184AA6E9A" }` som første tekstbesked. Derefter sender den målinger som `{ "rssi": -45.2, "rawRssi": -48, "samples": 1, "fresh": true, "signalAgeMs": 0 }`. Svaret indeholder `light`, `round`, `alpha`, `intervalMs`, `threshold` og `place`. Enheder deler nøglen, så den bør kun udleveres til dem, der klargør hardware.

Spilsiden henter automatisk opdateringer fra `GET /api/rlgl/snapshot` med LUP-login. `POST /api/rlgl/control` og `GET /api/rlgl/device-key` kræver underviseradgang.

Kør `dotnet test tests/Mercantec.Tech.Api.Tests --filter FullyQualifiedName~Rlgl` og `dotnet build web`. Afprøv også Wi-Fi-genforbindelse, BLE og TLS med fysisk Arduino.
