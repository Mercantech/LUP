import csv
import json
from datetime import datetime, timedelta
from pathlib import Path

folder = Path(__file__).resolve().parent
with (folder / "trips.csv").open(encoding="utf-8", newline="") as file:
    trip = next(csv.DictReader(file))
with (folder / "readings.jsonl").open(encoding="utf-8") as file:
    readings = [json.loads(line) for line in file]


def timestamp(value):
    return datetime.fromisoformat(value.replace("Z", "+00:00"))


def on_trip(row):
    return (row["sensor_id"] == trip["sensor_id"]
            and timestamp(trip["start_utc"]) <= timestamp(row["measured_at"])
            < timestamp(trip["end_utc"]))


by_id = {row["event_id"]: row for row in readings if on_trip(row)}
order = ["m-101", "m-102", "m-104", "m-104", "m-103", "m-105", "m-106"]
arrivals = [by_id[key] for key in order]
unique = {row["event_id"]: row for row in arrivals}
rows = sorted(unique.values(), key=lambda row: timestamp(row["measured_at"]))
hot = [row for row in rows if row["temp_c"] > 8.0]
alarms = [b["measured_at"] for a, b in zip(hot, hot[1:])
          if a["sensor_id"] == b["sensor_id"]
          and timestamp(b["measured_at"]) - timestamp(a["measured_at"]) == timedelta(minutes=1)]
print(trip["trip_id"], trip["truck_id"], len(rows), len(hot), alarms[0])

rate = 2400 * 5 / 10
print(f"{rate:.0f} events/s, {rate * 86400 * 100 / 1e9:.3f} GB/day")
print(f"{rate * 140:.0f} B/s, {max(0, rate - 1000):.0f} queued/s")
