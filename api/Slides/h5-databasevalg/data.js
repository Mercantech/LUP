// The sandbox cannot fetch files. Mirror the exercise files verbatim for offline use.
window.coldFiles = {
  'start.sql': `SET TIME ZONE 'UTC';

CREATE TEMP TABLE readings (
  event_id text PRIMARY KEY,
  sensor_id text NOT NULL,
  measured_at timestamptz NOT NULL,
  temp_c numeric(4,1) NOT NULL
);

INSERT INTO readings (event_id, sensor_id, measured_at, temp_c)
VALUES
  ('m-101', 'TC-07', '2027-03-17T08:00:00Z', 4.1),
  ('m-102', 'TC-07', '2027-03-17T08:01:00Z', 4.4),
  ('m-103', 'TC-07', '2027-03-17T08:02:00Z', 8.2),
  ('m-104', 'TC-07', '2027-03-17T08:03:00Z', 8.6),
  ('m-105', 'TC-07', '2027-03-17T08:04:00Z', 4.7),
  ('m-106', 'TC-07', '2027-03-17T08:05:00Z', 4.6);`,
  'readings.jsonl': `{"event_id":"m-101","sensor_id":"TC-07","measured_at":"2027-03-17T08:00:00Z","temp_c":4.1}
{"event_id":"m-102","sensor_id":"TC-07","measured_at":"2027-03-17T08:01:00Z","temp_c":4.4}
{"event_id":"m-103","sensor_id":"TC-07","measured_at":"2027-03-17T08:02:00Z","temp_c":8.2}
{"event_id":"m-104","sensor_id":"TC-07","measured_at":"2027-03-17T08:03:00Z","temp_c":8.6}
{"event_id":"m-105","sensor_id":"TC-07","measured_at":"2027-03-17T08:04:00Z","temp_c":4.7}
{"event_id":"m-106","sensor_id":"TC-07","measured_at":"2027-03-17T08:05:00Z","temp_c":4.6}`,
  'trips.csv': `trip_id,truck_id,sensor_id,start_utc,end_utc
T-42,TR-07,TC-07,2027-03-17T08:00:00Z,2027-03-17T09:00:00Z`,
  'solutions.sql': `SELECT DISTINCT ON (sensor_id)
  sensor_id, measured_at, temp_c
FROM readings
ORDER BY sensor_id, measured_at DESC, event_id DESC;

SELECT MAX(temp_c) AS peak_c
FROM readings
WHERE sensor_id = 'TC-07'
  AND measured_at >= '2027-03-17T08:00:00Z'
  AND measured_at <  '2027-03-17T08:06:00Z';`
};
window.coldReadings = window.coldFiles['readings.jsonl'].split('\n').map(line => JSON.parse(line));
