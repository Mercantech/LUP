using Microsoft.EntityFrameworkCore;

public sealed class Jam
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public int Stock { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class Order
{
    public long Id { get; set; }
    public long JamId { get; set; }
    public Jam Jam { get; set; } = null!;
    public int Quantity { get; set; }
    public string CustomerId { get; set; } = "";
    public Guid RequestId { get; set; }
}

public sealed class JamDbContext(DbContextOptions<JamDbContext> options)
    : DbContext(options)
{
    public DbSet<Jam> Jams => Set<Jam>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Order>().HasOne(x => x.Jam).WithMany()
            .HasForeignKey(x => x.JamId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Jam>().Property(x => x.Version).IsConcurrencyToken();
        model.Entity<Order>().HasIndex(x => new { x.CustomerId, x.RequestId })
            .IsUnique().HasDatabaseName("UX_Orders_Customer_Request");
    }
}
