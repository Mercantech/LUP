// The sandbox and the standalone exercise share the same source files.
window.ColdExercise = {
    'readings.jsonl': `{"event_id":"m-101","sensor_id":"TC-07","measured_at":"2027-03-17T08:00:00Z","temp_c":4.1}
{"event_id":"m-102","sensor_id":"TC-07","measured_at":"2027-03-17T08:01:00Z","temp_c":4.4}
{"event_id":"m-103","sensor_id":"TC-07","measured_at":"2027-03-17T08:02:00Z","temp_c":8.2}
{"event_id":"m-104","sensor_id":"TC-07","measured_at":"2027-03-17T08:03:00Z","temp_c":8.6}
{"event_id":"m-105","sensor_id":"TC-07","measured_at":"2027-03-17T08:04:00Z","temp_c":4.7}
{"event_id":"m-106","sensor_id":"TC-07","measured_at":"2027-03-17T08:05:00Z","temp_c":4.6}
`,
    'trips.csv': `trip_id,truck_id,sensor_id,start_utc,end_utc
T-42,TR-07,TC-07,2027-03-17T08:00:00Z,2027-03-17T09:00:00Z
`,
    'rules.json': `{ "key": "sensor_id" }
`,
    'pipeline.py': `import argparse
import csv
import json
import math
from datetime import datetime, timedelta
from pathlib import Path


def timestamp(value):
    if not isinstance(value, str) or not value.endswith("Z"):
        raise ValueError("Expected UTC timestamp")
    return datetime.fromisoformat(value)


def validate(raw, trips):
    row = json.loads(raw)
    if not isinstance(row, dict):
        raise ValueError("Expected an object")
    for field in ("event_id", "sensor_id"):
        if not isinstance(row[field], str) or not row[field].strip():
            raise ValueError(f"Invalid {field}")
    value = row["temp_c"]
    if type(value) not in (int, float) or not math.isfinite(value):
        raise ValueError("Expected numeric temp_c")
    time = timestamp(row["measured_at"])
    matches = [t for t in trips if row["sensor_id"] == t["sensor_id"]
               and timestamp(t["start_utc"]) <= time < timestamp(t["end_utc"])]
    if len(matches) != 1:
        raise ValueError("Expected exactly one trip")
    return {**row, "trip_id": matches[0]["trip_id"]}


def process(lines, trips, key):
    if key not in ("event_id", "sensor_id", "none"):
        raise ValueError("Unknown key")
    rows, rejected, seen = [], [], set()
    for raw in lines:
        try:
            row = validate(raw, trips)
        except (ValueError, KeyError, OverflowError) as error:
            rejected.append({"input": raw, "reason": str(error)})
            continue
        if key != "none":
            if row[key] in seen:
                continue
            seen.add(row[key])
        rows.append(row)
    rows.sort(key=lambda r: (r["sensor_id"], timestamp(r["measured_at"])))
    return rows, rejected


def alarms(rows):
    hot = set()
    result = []
    for row in rows:
        sensor = row["sensor_id"]
        minute = timestamp(row["measured_at"]).replace(second=0, microsecond=0)
        if row["temp_c"] <= 8 or (sensor, minute) in hot:
            continue
        if (sensor, minute - timedelta(minutes=1)) in hot:
            result.append(f"{sensor} {minute:%H:%M} UTC")
        hot.add((sensor, minute))
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--replay", action="store_true")
    parser.add_argument("--invalid", action="store_true")
    args = parser.parse_args()
    key = json.loads(Path("rules.json").read_text(encoding="utf-8-sig"))["key"]
    lines = Path("readings.jsonl").read_text(encoding="utf-8-sig").splitlines()
    if args.replay:
        lines = [lines[i] for i in (0, 1, 3, 3, 2, 4, 5)] + lines[6:]
    if args.invalid:
        lines.append('{"event_id":"m-107","sensor_id":"TC-07",'
                     '"measured_at":"2027-03-17T08:06:00Z","temp_c":"hot"}')
    with open("trips.csv", encoding="utf-8-sig", newline="") as file:
        rows, rejected = process(lines, list(csv.DictReader(file)), key)
    for name, data in [("report", rows), ("errors", rejected)]:
        Path(name + ".json").write_text(json.dumps(data, indent=2), encoding="utf-8")
    for row in rows:
        print(row["trip_id"], row["event_id"], row["measured_at"], row["temp_c"])
    print("Rows:", len(rows), "Hot:", sum(r["temp_c"] > 8 for r in rows),
          "Rejected:", len(rejected))
    print("Alarms:", ", ".join(alarms(rows)) or "none")


if __name__ == "__main__":
    main()
`,
    'policy.json': `{
  "transport": "mqtt://broker.example.test",
  "verify_hostname": false,
  "dashboard": ["report:read", "raw:read", "report:write"]
}
`,
    'check_policy.py': `import json
from pathlib import Path

policy = json.loads(Path("policy.json").read_text(encoding="utf-8-sig"))
checks = {
    "TLS endpoint": policy.get("transport") == "mqtts://broker.example.test",
    "Hostname check": policy.get("verify_hostname") is True,
    "Read-only report": policy.get("dashboard") == ["report:read"],
}
for name, passed in checks.items():
    print(name, "PASS" if passed else "FAIL")
raise SystemExit(0 if all(checks.values()) else 1)
`
};
