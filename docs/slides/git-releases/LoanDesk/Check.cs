using System.Text.Json;

var failures = 0;
foreach (var activeLoans in new[] { 2, 3 })
{
    var route = $"GET /loans/{activeLoans}";
    var body = File.ReadAllText($"loans-{activeLoans}.json");
    using var response = JsonDocument.Parse(body);
    if (!response.RootElement.TryGetProperty("canBorrow", out var value) ||
        value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
    {
        Console.WriteLine($"FAIL {route} requires a boolean named canBorrow");
        failures++;
        continue;
    }

    var expected = activeLoans < 3;
    if (value.GetBoolean() != expected)
    {
        Console.WriteLine($"FAIL {route} expected {expected}, got {value.GetBoolean()}");
        failures++;
        continue;
    }

    Console.WriteLine($"PASS {route}");
}

return failures == 0 ? 0 : 1;
