namespace Mercantec.Tech.Api.Data.Entities;

/// <summary>Elevliste. Præcis ét hold pr. forløb.</summary>
public class Hold
{
    public Guid Id { get; set; }
    public Guid ForloebId { get; set; }
    public Forloeb Forloeb { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? TemplateSlug { get; set; }
    public bool Archived { get; set; }
    /// <summary>Primær Lectio-nøgle (første importerede). Se også <see cref="LectioSources"/>.</summary>
    public string? LectioHoldKey { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }

    public ICollection<Membership> Memberships { get; set; } = new List<Membership>();
    public ICollection<HoldLectioSource> LectioSources { get; set; } = new List<HoldLectioSource>();
}
