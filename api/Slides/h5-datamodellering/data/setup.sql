-- Run this file and the exercise in the same PostgreSQL session.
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
