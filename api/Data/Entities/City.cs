namespace Mercantec.Tech.Api.Data.Entities;

// Public game identifiers must remain independent of Mercantec Auth subjects.
public sealed class CityProfile
{
    public Guid Id { get; set; }
    public Guid UserSub { get; set; }
    public string StateJson { get; set; } = "";
    public int Districts { get; set; }
    public bool ShowCard { get; set; }
    public bool Ranked { get; set; }
}

public sealed class CityReceipt
{
    public Guid CityId { get; set; }
    public Guid OperationId { get; set; }
    public string Fingerprint { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class CityFriendship
{
    public Guid SenderId { get; set; }
    public Guid RecipientId { get; set; }
    public bool Accepted { get; set; }
}

public sealed class CityGift
{
    public Guid SenderId { get; set; }
    public Guid RecipientId { get; set; }
    public int Day { get; set; }
    public int ItemId { get; set; }
    public int Quantity { get; set; }
}

public sealed class CityLot
{
    public Guid Id { get; set; }
    public Guid SellerId { get; set; }
    public Guid? BuyerId { get; set; }
    public int ItemId { get; set; }
    public int Quantity { get; set; }
    public long Price { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    // Closed with no buyer means cancelled.
    public DateTime? ClosedAtUtc { get; set; }
}
