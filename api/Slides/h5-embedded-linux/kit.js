// These files are copied verbatim from the slide player.
window.ColdKit = {
    "gateway.py": String.raw`"""ColdChain • Python 3.10+ • run from a dedicated exercise directory."""
import argparse
import json
import os
import re
import sqlite3
import time
from datetime import datetime
from threading import Thread

READINGS = [
    f"m-{101+i},TC-07,2026-01-15T08:0{i}:00Z,{value}"
    for i, value in enumerate([4.1, 4.4, 8.2, 8.6, 4.7, 4.6])
]


def parse(line):
    if not line.isascii() or line.count(",") != 3:
        raise ValueError("expected four ASCII fields")
    event_id, sensor_id, measured_at, raw = line.split(",")
    if not re.fullmatch(r"m-[0-9]{3}", event_id):
        raise ValueError("invalid event_id")
    if sensor_id != "TC-07":
        raise ValueError("missing or unknown sensor")
    timestamp = datetime.strptime(measured_at, "%Y-%m-%dT%H:%M:%SZ")
    if timestamp.isoformat() + "Z" != measured_at:
        raise ValueError("invalid UTC timestamp")
    if not re.fullmatch(r"-?[0-9]+(\.[0-9]+)?", raw):
        raise ValueError("invalid temperature")
    temp_c = float(raw)
    if not -40 <= temp_c <= 85:
        raise ValueError("temperature outside sensor range")
    return dict(event_id=event_id, sensor_id=sensor_id,
                measured_at=measured_at, temp_c=temp_c,
                truck_id="TR-07", gateway_id="edge-07", trip_id="T-42")


def open_queue(path):
    db = sqlite3.connect(path)
    db.execute("CREATE TABLE IF NOT EXISTS outbox "
               "(event_id TEXT PRIMARY KEY, payload TEXT NOT NULL)")
    return db


def enqueue(db, line):
    try:
        event = parse(line)
    except ValueError as error:
        print("Rejected:", error)
        return False
    with db:
        saved = db.execute("INSERT INTO outbox VALUES (?, ?) "
                           "ON CONFLICT(event_id) DO NOTHING",
                           (event["event_id"], json.dumps(event)))
    print("Queued:" if saved.rowcount else "Already queued:", event["event_id"])
    return True


def drain(db, send):
    while row := db.execute("SELECT event_id, payload FROM outbox "
                            "ORDER BY rowid LIMIT 1").fetchone():
        event_id, payload = row
        send(event_id, payload)  # Return only after confirmation
        with db:
            db.execute("DELETE FROM outbox WHERE event_id = ?", (event_id,))
        print("Confirmed:", event_id)


def receive(receiver, event_id, payload):
    with receiver:
        saved = receiver.execute("INSERT INTO measurements VALUES (?, ?) "
                                 "ON CONFLICT(event_id) DO NOTHING",
                                 (event_id, payload))
    print("Stored:" if saved.rowcount else "Duplicate:", event_id)


def open_receiver():
    receiver = sqlite3.connect("receiver.db")
    receiver.execute("CREATE TABLE IF NOT EXISTS measurements "
                     "(event_id TEXT PRIMARY KEY, payload TEXT NOT NULL)")
    return receiver


def simulate(action):
    db = open_queue("outbox.db")
    receiver = open_receiver()

    def send(event_id, payload):
        if action in ("offline", "restart"):
            raise ConnectionError("offline")
        receive(receiver, event_id, payload)

    if action == "offline":
        for line in READINGS[:4]:
            enqueue(db, line)
    if action == "online":
        for line in READINGS[4:]:
            enqueue(db, line)
    if action == "replay":
        enqueue(db, READINGS[2])
    if action == "errors":
        sample = READINGS[2]
        for line in [sample[:-3] + "?", sample.replace("TC-07", ""),
                     sample[:-3] + "99", sample.replace("08:", "25:")]:
            if enqueue(db, line):
                raise SystemExit("FAIL: invalid event accepted")
        print("PASS: 4 invalid lines rejected")
    elif action != "check":
        try:
            drain(db, send)
        except ConnectionError:
            print("Offline: retry after reconnect")

    pending = [row[0] for row in db.execute("SELECT event_id FROM outbox ORDER BY rowid")]
    print(f"Pending: {len(pending)}", *pending)
    if action == "check":
        rows = receiver.execute("SELECT event_id, payload FROM measurements ORDER BY event_id")
        events = [(key, json.loads(body)) for key, body in rows]
        expected = [(line.split(",")[0], parse(line)) for line in READINGS]
        for key, event in events:
            print(key, event["measured_at"], event["temp_c"])
        alerts = sum(event["temp_c"] > 8 for key, event in events)
        if events != expected or pending or alerts != 2:
            raise SystemExit("FAIL: check event IDs, values and pending queue")
        print("PASS: 6 unique events, 2 alerts, 0 pending")


def publish(db, params):
    import pika
    with pika.BlockingConnection(params) as connection:
        channel = connection.channel()
        channel.confirm_delivery()

        def send(event_id, payload):
            channel.basic_publish(
                exchange="", routing_key="coldchain", body=payload.encode(),
                mandatory=True, properties=pika.BasicProperties(
                    delivery_mode=2, content_type="application/json", message_id=event_id))

        drain(db, send)


def forward(params):
    import pika
    db = open_queue("broker-outbox.db")
    delay = 1
    while True:
        try:
            if db.execute("SELECT 1 FROM outbox LIMIT 1").fetchone():
                publish(db, params)
            delay = 1
        except (pika.exceptions.AMQPError, OSError) as error:
            print(f"{type(error).__name__}: retry in {delay}s")
            time.sleep(delay)
            delay = min(delay * 2, 30)
            continue
        time.sleep(1)


def read_lines(port):
    # A timeout may split a line. Keep the fragment until LF.
    buffer = b""
    while True:
        chunk = port.read_until(size=128)
        if len(buffer) <= 128:
            buffer += chunk
        if chunk.endswith(b"\n"):
            if len(buffer) > 128:
                print("Rejected: line too long")
            else:
                yield buffer[:-1].removesuffix(b"\r").decode("ascii", errors="replace")
            buffer = b""


def run_serial(device):
    import serial
    url = os.environ.get("AMQP_URL")
    if url is None:
        print("Simulation: SQLite receiver")
        db = open_queue("outbox.db")
        receiver = open_receiver()
        drain(db, lambda key, body: receive(receiver, key, body))
    else:
        import pika
        import ssl
        if not url.startswith("amqps://") or "?" in url:
            raise SystemExit("Use an amqps URL without query parameters")
        try:
            params = pika.URLParameters(url)
            params.ssl_options = pika.SSLOptions(ssl.create_default_context(), params.host)
        except (ValueError, TypeError):
            raise SystemExit("Invalid broker settings") from None
        params.blocked_connection_timeout = 15
        params.heartbeat = 30
        db = open_queue("broker-outbox.db")
        worker = Thread(target=forward, args=(params,), daemon=True)
        worker.start()
    with serial.Serial(device, 115200, timeout=1) as port:
        print("Listening:", device)
        for line in read_lines(port):
            enqueue(db, line)
            if url is None:
                drain(db, lambda key, body: receive(receiver, key, body))
            elif not worker.is_alive():
                raise SystemExit("Forwarder stopped")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("action", choices=["offline", "restart", "online", "replay",
                                           "check", "errors", "serial"])
    parser.add_argument("--broker", action="store_true", help="Require AMQP_URL")
    parser.add_argument("port", nargs="?", default=os.getenv("SERIAL_PORT"))
    args = parser.parse_args()
    if args.action == "serial":
        if not args.port:
            parser.error("Provide a serial port or SERIAL_PORT")
        if args.broker and not os.getenv("AMQP_URL"):
            parser.error("AMQP_URL required")
        run_serial(args.port)
    else:
        simulate(args.action)
`,
    "coldchain/coldchain.ino": String.raw`// Arduino Uno: replay a fixed trip, two seconds per simulated minute.
void setup() {
  Serial.begin(115200);
  delay(2000);
  Serial.println(F("m-101,TC-07,2026-01-15T08:00:00Z,4.1"));
  delay(2000);
  Serial.println(F("m-102,TC-07,2026-01-15T08:01:00Z,4.4"));
  delay(2000);
  Serial.println(F("m-103,TC-07,2026-01-15T08:02:00Z,8.2"));
  delay(2000);
  Serial.println(F("m-104,TC-07,2026-01-15T08:03:00Z,8.6"));
  delay(2000);
  Serial.println(F("m-105,TC-07,2026-01-15T08:04:00Z,4.7"));
  delay(2000);
  Serial.println(F("m-106,TC-07,2026-01-15T08:05:00Z,4.6"));
}

void loop() {}
`,
    "coldchain.service": String.raw`[Unit]
Description=ColdChain serial gateway

[Service]
User=coldchain
SupplementaryGroups=dialout
StateDirectory=coldchain
WorkingDirectory=/var/lib/coldchain
EnvironmentFile=/etc/coldchain.env
ExecStart=/opt/coldchain/.venv/bin/python -u /opt/coldchain/gateway.py serial --broker
Restart=on-failure
RestartSec=10
NoNewPrivileges=yes
ProtectSystem=strict
ProtectHome=yes
PrivateTmp=yes
UMask=0077

[Install]
WantedBy=multi-user.target
`,
    "README.md": String.raw`# Embedded Linux · Nordic ColdChain

## Uden hardware

Gem gateway.py i en ny, tom øvelsesmappe. Brug Python 3.10+ med SQLite.
Kør fra samme mappe hver gang. På Linux hedder kommandoen ofte python3.

    python gateway.py errors
    python gateway.py offline
    python gateway.py restart
    python gateway.py check
    python gateway.py online
    python gateway.py replay
    python gateway.py check

Notér id'erne før og efter genstart. Hvert kald er en ny proces. Offline
afbryder vi forbindelsen i kode. Den første kontrol skal derfor fejle.
Online tilføjer afspilleren de sidste to målinger. Genafsend m-103 og
sammenlign kø og modtager. Check sammenholder alle seks rækker med
testdata, inkl. tidspunkt, temperatur og id. Brug en ny mappe til næste forsøg.

outbox.db er Pi'ens kø. receiver.db afløser i dette forsøg både broker
og central tjeneste. En lokal kvittering følger en SQLite-commit.
Med RabbitMQ betyder en bekræftelse alene, at brokeren har overtaget
beskeden. Modtageren skal selv gemme id og data atomisk før sit eget ACK.

## Med Raspberry Pi og Arduino Uno

Brug Raspberry Pi Imager med Pi 4, Raspberry Pi OS Lite 64-bit og et
dedikeret øvelseskort. Kontrollér kortets navn og størrelse før skrivning.
Vælg edge-07, din egen bruger, LAN og SSH med din offentlige nøgle.
Sammenlign værtsnøglens fingeraftryk med det fra den lokale konsol før
første SSH-login. Kopiér gateway.py og coldchain.service til Pi'en.

Gem sketchen som coldchain/coldchain.ino. Vælg Uno og den korrekte
port i Arduino IDE, upload og luk seriel monitor. Sketchen afspiller
faste temperaturer med to sekunders pause pr. simuleret minut.
Tilslut via USB til Pi'en. Start i en tom øvelsesmappe med de to filer.

    sudo apt update
    sudo apt install python3-venv
    python3 -m venv .venv
    .venv/bin/python -m pip install pyserial==3.5 pika==1.3.2
    ls -l /dev/serial/by-id/
    id
    read -r -p "Serial path: " port
    .venv/bin/python gateway.py serial "$port"

Indtast hele stien fra by-id. Mangler du adgang, så tjek enhedens
gruppe og aftal evt. medlemskab af dialout. Log ind igen efter ændring.
Uden AMQP_URL skriver programmet til den lokale simulator. Tryk RESET
på Uno, når porten er åben. Vent på seks linjer, stop med Ctrl+C og kør
.venv/bin/python gateway.py check. Kontrollér USB, baudrate, genstart og
adgang på det fysiske udstyr. Afspilleren tester ingen fysisk temperaturføler.

## Pi som tjeneste med RabbitMQ

Kræver en eksisterende durable kø coldchain, TLS med betroet CA og en
separat udgiverkonto med minimale rettigheder på øvelsens vhost.
Brug samme kø som i Receiver/README.md. Installér én gang på et nyt
øvelseskort. Gennemgå filerne inden installation.

    sudo useradd --system --user-group --no-create-home --shell /usr/sbin/nologin coldchain
    sudo install -d /opt/coldchain
    sudo install -m 0644 gateway.py /opt/coldchain/
    sudo python3 -m venv /opt/coldchain/.venv
    sudo /opt/coldchain/.venv/bin/python -m pip install pyserial==3.5 pika==1.3.2
    sudo install -m 0644 coldchain.service /etc/systemd/system/
    sudo touch /etc/coldchain.env
    sudo chmod 600 /etc/coldchain.env
    sudoedit /etc/coldchain.env

Sæt SERIAL_PORT til den fulde USB-sti og AMQP_URL til din udleverede
amqps://-adresse uden query. Brug én linje pr. variabel i formen NAVN=værdi.
Hold filen uden for Git, screenshots og afleveringer. Tjenesten kræver
AMQP_URL og bruger en separat kø i /var/lib/coldchain/broker-outbox.db.

    sudo systemctl daemon-reload
    sudo systemctl enable --now coldchain
    sudo journalctl -u coldchain -f

Tryk RESET. Test kun udfald på aftalt labnet med lokal konsol til rådighed.
Afbryd net, registrér forsøg og genstart tjenesten med sudo systemctl restart
coldchain. Tilslut igen. Kontrollér modtagerens seks id'er og værdier
centralt. Gentag RESET og dokumentér, at resultatet er uændret. Id'erne
gælder kun dette datasæt. Nye målinger skal have nye, globalt entydige id'er.

## Opdatering og gendannelse

Registrér udgangsversion, kø og seneste centrale id. Afprøv en verificeret
opdatering på et reservekort. Stop datakilden og tjenesten i et aftalt
servicevindue. Tag sikker kopi af kø, konfiguration og tidligere version.
Opdatér først én Pi og test SSH, USB, genstart og central levering.
Ved fejl rulles kode tilbage med den aktuelle, kompatible kø bevaret.
Gendan kun køkopien ved skade efter afstemning mod modtageren. Kontrollér
id'er, dubletter og eventuelle manglende målinger efter genstart.
`
};
