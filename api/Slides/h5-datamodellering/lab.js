// Embedded copies of data/ for the offline player.
window.coldLab = {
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
  'setup.sql': `-- Run this file and the exercise in the same PostgreSQL session.
-- Keep the tables local to the session. Repeat without losing other data.
CREATE TEMP TABLE IF NOT EXISTS trips (
    trip_id text PRIMARY KEY,
    truck_id text NOT NULL,
    sensor_id text NOT NULL,
    start_utc timestamptz NOT NULL,
    end_utc timestamptz NOT NULL CHECK (end_utc > start_utc),
    UNIQUE (trip_id, sensor_id)
);

CREATE TEMP TABLE IF NOT EXISTS readings (
    event_id text PRIMARY KEY,
    trip_id text NOT NULL,
    sensor_id text NOT NULL,
    measured_at timestamptz NOT NULL,
    temp_c numeric(4,1) NOT NULL,
    FOREIGN KEY (trip_id, sensor_id) REFERENCES pg_temp.trips (trip_id, sensor_id)
);

CREATE TEMP TABLE IF NOT EXISTS deliveries (
    delivery_id text PRIMARY KEY,
    trip_id text NOT NULL REFERENCES pg_temp.trips (trip_id)
);

INSERT INTO pg_temp.trips VALUES
    ('T-42', 'TR-07', 'TC-07', '2027-03-17 08:00Z', '2027-03-17 09:00Z')
ON CONFLICT DO NOTHING;

INSERT INTO pg_temp.readings VALUES
    ('m-101', 'T-42', 'TC-07', '2027-03-17T08:00:00Z', 4.1),
    ('m-102', 'T-42', 'TC-07', '2027-03-17T08:01:00Z', 4.4),
    ('m-103', 'T-42', 'TC-07', '2027-03-17T08:02:00Z', 8.2),
    ('m-104', 'T-42', 'TC-07', '2027-03-17T08:03:00Z', 8.6),
    ('m-105', 'T-42', 'TC-07', '2027-03-17T08:04:00Z', 4.7),
    ('m-106', 'T-42', 'TC-07', '2027-03-17T08:05:00Z', 4.6)
ON CONFLICT DO NOTHING;

INSERT INTO pg_temp.deliveries VALUES
    ('D-1', 'T-42'), ('D-2', 'T-42')
ON CONFLICT DO NOTHING;

SELECT event_id, trip_id, sensor_id, measured_at AT TIME ZONE 'UTC' AS measured_utc, temp_c
FROM pg_temp.readings
ORDER BY measured_at;
`,
  'solution.sql': `-- 1. Check every event against the source, including its time and temperature.
-- A full match returns zero rows. Missing or extra IDs also appear here.
WITH expected AS (
    SELECT 'm-' || (100 + i) AS event_id,
           '2027-03-17 08:00Z'::timestamptz + (i - 1) * interval '1 minute' AS measured_at,
           temp_c
    FROM unnest(ARRAY[4.1, 4.4, 8.2, 8.6, 4.7, 4.6])
         WITH ORDINALITY AS sample(temp_c, i)
)
SELECT event_id, e.measured_at AS expected_time, r.measured_at AS actual_time,
       e.temp_c AS expected_temp, r.temp_c AS actual_temp
FROM expected e FULL JOIN readings r USING (event_id)
WHERE (r.trip_id, r.sensor_id, r.measured_at, r.temp_c)
      IS DISTINCT FROM ('T-42', 'TC-07', e.measured_at, e.temp_c);

-- 2. Establish the baseline without joining deliveries: T-42, 6, 2.
SELECT trip_id, COUNT(*) AS reading_count,
       COUNT(*) FILTER (WHERE temp_c > 8.0) AS exceedance_count
FROM readings
GROUP BY trip_id;

-- 3. Intentional error: count reading-delivery pairs instead of readings.
-- Each reading matches two deliveries: T-42, 12, 4.
SELECT r.trip_id, COUNT(*) AS reading_count,
       COUNT(*) FILTER (WHERE temp_c > 8.0) AS exceedance_count
FROM readings r
JOIN deliveries d USING (trip_id)
GROUP BY r.trip_id;

-- 4. Require at least one delivery without copying readings: T-42, 6, 2.
SELECT r.trip_id, COUNT(*) AS reading_count,
       COUNT(*) FILTER (WHERE temp_c > 8.0) AS exceedance_count
FROM readings r
WHERE EXISTS (
    SELECT 1 FROM deliveries d WHERE d.trip_id = r.trip_id
)
GROUP BY r.trip_id;

-- 5. Report both counts for every measured trip: T-42, 6, 2, 2.
-- Uncomment WHERE FALSE to simulate no deliveries: T-42, 6, 2, 0.
WITH m AS (
    SELECT trip_id, COUNT(*) AS reading_count,
           COUNT(*) FILTER (WHERE temp_c > 8.0) AS exceedance_count
    FROM readings
    GROUP BY trip_id
), d AS (
    SELECT trip_id, COUNT(*) AS delivery_count
    FROM deliveries
    -- WHERE FALSE
    GROUP BY trip_id
)
SELECT m.*, COALESCE(d.delivery_count, 0) AS delivery_count
FROM m LEFT JOIN d USING (trip_id);
`
};
