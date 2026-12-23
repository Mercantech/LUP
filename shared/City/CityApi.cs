namespace Mercantec.Tech.Contracts.City;

public static class CityLimits
{
    public const int GiftQuantity = 3;
    public const int MaxLot = 10_000;
    public const int MaxPrice = 1_000_000;
    public const int MaxListings = 12;
}

// Subject is an account-switch guard. Only the authenticated token determines ownership.
public sealed record CityOpenRequest(Guid OperationId, Guid? Subject = null);
public sealed record CityActionRequest(Guid OperationId, Guid Subject, long Revision, CityAction Action, long? ExpectedCost = null);
public sealed record CitySettingsRequest(Guid OperationId, Guid Subject, long Revision, bool ShowCard, bool Ranked);

// request, accept, decline, remove, gift (item id) or bonus (building id).
public sealed record CitySocialRequest(Guid OperationId, Guid Subject, long Revision, string Kind, Guid CityId, int Id = 0);

// list, buy or cancel. Price is the price for the whole lot. Confirm it on buy.
public sealed record CityMarketRequest(Guid OperationId, Guid Subject, long Revision, string Kind,
    int ItemId = 0, int Quantity = 0, long Price = 0, Guid ListingId = default);

public sealed record CityView(Guid Subject, Guid CityId, string Name, CityState State, bool ShowCard, bool Ranked,
    int BonusesLeft, IReadOnlyList<CityHold> Holds, DateTimeOffset ServerTime, long Earned = 0,
    long Made = 0, long Sold = 0, bool ReachedLimit = false);
public sealed record CityCard(bool ShowCard, long Coins = 0, long Income = 0, int Used = 0, int Capacity = 0,
    string? Message = null);
public sealed record CityHold(Guid Id, string Name);

// Relation is self, none, incoming, outgoing or friend. City IDs are public and separate from account IDs.
public sealed record CityPlayer(Guid CityId, string Name, int Districts, string Relation, bool GiftSent = false);
public sealed record CityVisit(CityPlayer Player, IReadOnlyList<CityBuilding> Buildings,
    IReadOnlyList<CityTile> Tiles, int BonusesLeft);
public sealed record CityListing(Guid Id, Guid CityId, string Seller, int ItemId, int Quantity,
    long Price, bool Mine, DateTimeOffset CreatedAt);
public sealed record CityRankEntry(int Rank, Guid CityId, string Name, long Score, bool IsMe);
public sealed record CityRanking(IReadOnlyList<CityRankEntry> Entries, CityRankEntry? Own);
public sealed record CityError(string Error, string Message);
