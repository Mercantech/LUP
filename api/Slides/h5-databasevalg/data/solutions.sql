SELECT DISTINCT ON (sensor_id)
  sensor_id, measured_at, temp_c
FROM readings
ORDER BY sensor_id, measured_at DESC, event_id DESC;

SELECT MAX(temp_c) AS peak_c
FROM readings
WHERE sensor_id = 'TC-07'
  AND measured_at >= '2027-03-17T08:00:00Z'
  AND measured_at <  '2027-03-17T08:06:00Z';
