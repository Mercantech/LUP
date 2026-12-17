using System;
using System.Collections.Generic;

static class Exercise
{
    public static void Check(List<Jam> jams, List<string> names)
    {
        int previous = 0;
        var remaining = jams.FindAll(j => j.Stock == 1 || j.Stock == 2);
        foreach (var name in names)
        {
            var jam = jams.Find(j => j.Name == name);
            if (jam is null || !remaining.Remove(jam))
            {
                Console.WriteLine($"Check the filter. Should '{name}' be here?");
                return;
            }
            if (jam.Stock < previous)
            {
                Console.WriteLine($"Check the order. Stock {jam.Stock} should come before {previous}.");
                return;
            }
            previous = jam.Stock;
        }

        Console.WriteLine(remaining.Count == 0
            ? "Correct! The flavors and their order match."
            : $"Missing flavor: {remaining[0].Name} ({remaining[0].Stock}).");
    }
}
