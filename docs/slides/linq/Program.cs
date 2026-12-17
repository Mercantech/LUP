using System;
using System.Collections.Generic;
using System.Linq;

List<Jam> jams = [
    new Jam("Blackberry", 5),
    new Jam("Raspberry", 0),
    new Jam("Strawberry", 2),
    new Jam("Blueberry", 8),
    new Jam("Apricot", 1)
];

// 1. Which flavors have at least two jars in stock?
var manual = new List<string>();
foreach (var j in jams)
{
    if (j.Stock >= 2)
    {
        manual.Add(j.Name);
    }
}
Console.WriteLine($"Loop: {string.Join(", ", manual)}");

// Each lambda takes one jam. The first returns a bool, the second a string.
var available = jams
    .Where(j => j.Stock >= 2)
    .Select(j => j.Name)
    .ToList();
Console.WriteLine($"LINQ: {string.Join(", ", available)}");

// 2. Which two qualifying flavors have the most jars?
var names = jams
    .Where(j => j.Stock >= 2)
    .OrderByDescending(j => j.Stock)
    .Take(2)
    .Select(j => j.Name)
    .ToList();
Console.WriteLine($"Top two: {string.Join(", ", names)}");

var firstTwo = jams
    .Where(j => j.Stock >= 2)
    .Take(2)
    .OrderByDescending(j => j.Stock)
    .Select(j => j.Name)
    .ToList();
Console.WriteLine($"First two, then sorted: {string.Join(", ", firstTwo)}");

// 3. Query syntax for the same top two. Take is still a method call.
var ranked = from j in jams
             where j.Stock >= 2
             orderby j.Stock descending
             select j.Name;
Console.WriteLine($"Query syntax: {string.Join(", ", ranked.Take(2))}");

// 4. Ask for a single answer.
Console.WriteLine($"Any sold out? {jams.Any(j => j.Stock == 0)}");
Console.WriteLine($"Flavors with at least two jars: {jams.Count(j => j.Stock >= 2)}");
Console.WriteLine($"Total jars: {jams.Sum(j => j.Stock)}");
var match = jams.FirstOrDefault(j => j.Stock >= 2);
Console.WriteLine($"First match: {match?.Name ?? "none"}");

// 5. Add a flavor after taking a snapshot. Leave the original list alone.
var copy = jams.ToList();
var query = copy.Where(j => j.Stock >= 2);
var snapshot = query.ToList();
Console.WriteLine($"Before: {query.Count()} matches, {snapshot.Count} saved");
copy.Add(new Jam("Cherry", 4));
Console.WriteLine($"After: {query.Count()} matches, {snapshot.Count} saved");

// 6. Your turn: only flavors with one or two jars, lowest stock first.
var lowStock = jams
    // TODO: filter and sort here.
    .Select(j => j.Name)
    .ToList();
Console.WriteLine($"Low stock: {string.Join(", ", lowStock)}");
Exercise.Check(jams, lowStock);

record Jam(string Name, int Stock);
