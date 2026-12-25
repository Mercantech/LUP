-- 1. Check every event against the source, including its time and temperature.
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
