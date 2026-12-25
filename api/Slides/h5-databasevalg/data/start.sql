SET TIME ZONE 'UTC';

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
  ('m-106', 'TC-07', '2027-03-17T08:05:00Z', 4.6);
