// The offline player only bundles scripts, styles and media. Keep these copies in sync with data/.
const coldChain = (() => {
    const files = {
        'readings.jsonl': `{"event_id":"m-101","sensor_id":"TC-07","measured_at":"2027-03-17T08:00:00Z","temp_c":4.1}
{"event_id":"m-102","sensor_id":"TC-07","measured_at":"2027-03-17T08:01:00Z","temp_c":4.4}
{"event_id":"m-103","sensor_id":"TC-07","measured_at":"2027-03-17T08:02:00Z","temp_c":8.2}
{"event_id":"m-104","sensor_id":"TC-07","measured_at":"2027-03-17T08:03:00Z","temp_c":8.6}
{"event_id":"m-105","sensor_id":"TC-07","measured_at":"2027-03-17T08:04:00Z","temp_c":4.7}
{"event_id":"m-106","sensor_id":"TC-07","measured_at":"2027-03-17T08:05:00Z","temp_c":4.6}`,
        'trips.csv': `trip_id,truck_id,sensor_id,start_utc,end_utc
T-42,TR-07,TC-07,2027-03-17T08:00:00Z,2027-03-17T09:00:00Z`,
        'expenses.csv': `expense_id,trip_id,amount_dkk
E-7,T-42,80
E-8,T-42,40`
    };
    const rows = files['readings.jsonl'].split('\n').map(line => JSON.parse(line));
    const [tripId, truck, sensor, start, end] = files['trips.csv'].split('\n')[1].split(',');
    const expenses = files['expenses.csv'].split('\n').slice(1).map(line => line.split(','));
    const cost = expenses.filter(([, id]) => id === tripId).reduce((sum, row) => sum + Number(row[2]), 0);
    const arrivals = [0, 1, 3, 3, 2, 4, 5].map(i => rows[i]);
    const unique = [...new Map(arrivals.map(row => [row.event_id, row])).values()];
    const ordered = unique.filter(row => row.sensor_id === sensor && row.measured_at >= start && row.measured_at < end)
        .sort((a, b) => a.measured_at.localeCompare(b.measured_at));
    const time = row => row.measured_at.slice(11, 16);

    // One alarm per continuous run. Timestamps are aligned to full minutes in the exercise.
    function assess(limit = 8) {
        const hot = ordered.filter(row => row.temp_c > limit);
        const alarms = [];
        let streak = 0, last;
        for (const row of hot) {
            const now = Date.parse(row.measured_at);
            streak = now - last === 60000 ? streak + 1 : 1;
            if (streak === 2) alarms.push(row);
            last = now;
        }
        return { hot, alarms };
    }
    return { files, tripId, truck, sensor, cost, arrivals, unique, ordered, time, assess };
})();
