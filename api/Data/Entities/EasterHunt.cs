namespace Mercantec.Tech.Api.Data.Entities;

public sealed class EasterHuntPlayer
{
    public Guid UserSub { get; set; }
    public Guid? ActiveEncounterId { get; set; }
    public long NextSpawnAtUnixSeconds { get; set; }
}

public sealed class EasterHuntEncounter
{
    public Guid Id { get; set; }
    public Guid UserSub { get; set; }
    public string Month { get; set; } = "";
    public string Rarity { get; set; } = "common";
    public int Points { get; set; }
    public long IssuedAtUnixSeconds { get; set; }
    public long ExpiresAtUnixSeconds { get; set; }
    public long? ClaimedAtUnixSeconds { get; set; }
}
