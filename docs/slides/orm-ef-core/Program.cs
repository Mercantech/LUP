using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

var sqlCount = 0;
var options = new DbContextOptionsBuilder<JamDbContext>()
    .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__JamDb")
        ?? throw new InvalidOperationException("Brug Docker Compose som vist i README."))
    .LogTo(_ => sqlCount++, [RelationalEventId.CommandExecuted])
    .Options;
await using var db = new JamDbContext(options);

// 1. Start i en tom øvedatabase. Lad eksisterende tabeller være urørte.
if (!await db.Database.EnsureCreatedAsync())
    throw new InvalidOperationException("Databasen er allerede i brug. Start labbet med en tom database.");

db.Jams.AddRange(
    new Jam { Id = 1, Name = "Brombær", Stock = 5 },
    new Jam { Id = 2, Name = "Hindbær", Stock = 0 },
    new Jam { Id = 3, Name = "Jordbær", Stock = 2 });
await db.SaveChangesAsync();
db.ChangeTracker.Clear();
Console.WriteLine("1. Før køb");
await ShowStock();
Console.WriteLine($"Ordrer: {await db.Orders.CountAsync()}");

// 2. Byg en forespørgsel, se SQL og hent først rækkerne med ToListAsync.
var min = 2;
var query = db.Jams.Where(j => j.Stock >= min)
    .OrderBy(j => j.Id).Select(j => new { j.Name, j.Stock });
Console.WriteLine($"\n2. Mindst {min} glas\n{query.ToQueryString()}");
foreach (var row in await query.ToListAsync())
    Console.WriteLine($"{row.Name} · {row.Stock} glas");

// 3. FindAsync henter og sporer én vare. Ét SaveChanges gemmer lager og ordre.
Console.WriteLine("\n3. Ida køber Brombær");
var jam = await db.Jams.FindAsync(1L) ?? throw new Exception("Varen mangler.");
var oldVersion = jam.Version;
Console.WriteLine($"Efter FindAsync: {db.Entry(jam).State}");
await Buy(42, jam, 2);
db.ChangeTracker.Clear();
var saved = await db.Jams.FindAsync(1L) ?? throw new Exception("Varen mangler.");
Console.WriteLine($"Genlæst: {saved.Stock} glas, ny version: {saved.Version != oldVersion}");
Console.WriteLine($"Ordrer: {await db.Orders.CountAsync()}");

// 4. To flere køb giver en lille ordreliste med en gentagen vare.
Console.WriteLine("\n4. Ida køber et glas Jordbær og et glas Brombær");
var strawberry = await db.Jams.FindAsync(3L) ?? throw new Exception("Varen mangler.");
await Buy(43, strawberry, 1);
await Buy(44, saved, 1);
db.ChangeTracker.Clear();
await ShowStock();

// 5. Hent Idas ordrer på to måder. Tæl udførte SQL-kommandoer.
var customerId = "Ida";
Console.WriteLine("\n5. Et ekstra opslag pr. ordre");
sqlCount = 0;
var orders = db.Orders.Where(o => o.CustomerId == customerId).OrderBy(o => o.Id);
Console.WriteLine(orders.ToQueryString());
var rows = new List<(long Id, string Name, int Quantity)>();
foreach (var o in await orders.ToListAsync())
{
    var jamForOrder = await db.Jams.SingleAsync(j => j.Id == o.JamId);
    rows.Add((o.Id, jamForOrder.Name, o.Quantity));
    Console.WriteLine($"#{o.Id} · {jamForOrder.Name} · {o.Quantity} glas");
}
Console.WriteLine($"N+1: {sqlCount} SQL-kald");

Console.WriteLine("\nSamme liste med én projektion");
db.ChangeTracker.Clear();
sqlCount = 0;
var cards = db.Orders.Where(o => o.CustomerId == customerId).OrderBy(o => o.Id)
    .Select(o => new { o.Id, o.Jam.Name, o.Quantity });
Console.WriteLine(cards.ToQueryString());
var result = await cards.ToListAsync();
foreach (var row in result)
    Console.WriteLine($"#{row.Id} · {row.Name} · {row.Quantity} glas");
Console.WriteLine($"Projektion: {sqlCount} SQL-kald");
if (!rows.SequenceEqual(result.Select(r => (r.Id, r.Name, r.Quantity))))
    throw new Exception("De to lister er forskellige.");

async Task Buy(long id, Jam item, int quantity)
{
    if (quantity <= 0 || item.Stock < quantity) throw new Exception("Ugyldigt antal glas.");
    item.Stock -= quantity;
    item.Version = Guid.NewGuid();
    var order = new Order { Id = id, JamId = item.Id, Quantity = quantity,
        CustomerId = "Ida", RequestId = Guid.NewGuid() };
    db.Orders.Add(order);
    db.ChangeTracker.DetectChanges();
    Console.WriteLine($"Før #{id}: vare {db.Entry(item).State}, ordre {db.Entry(order).State}");
    await db.SaveChangesAsync();
    Console.WriteLine($"Efter #{id}: vare {db.Entry(item).State}, ordre {db.Entry(order).State}");
}

async Task ShowStock()
{
    foreach (var item in await db.Jams.AsNoTracking().OrderBy(j => j.Id).ToListAsync())
        Console.WriteLine($"{item.Id} · {item.Name} · {item.Stock} glas");
}
