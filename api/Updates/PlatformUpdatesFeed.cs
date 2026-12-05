using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Api.Updates.Automation;

namespace Mercantec.Tech.Api.Updates;

public sealed class PlatformUpdatesFeed
{
    private const string NotesPrefix = "platform-updates/notes/";
    private static readonly JsonSerializerOptions NoteJson = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private static readonly Regex Slug = new(@"\A[a-z0-9]+(?:-[a-z0-9]+)*\z", RegexOptions.CultureInvariant);
    private static readonly System.Reflection.Assembly Assembly = typeof(PlatformUpdatesFeed).Assembly;
    private readonly HashSet<string> _imageIds;
    private readonly Dictionary<string, ReviewedCopy> _reviewed;

    public PlatformUpdatesFeed(ILogger<PlatformUpdatesFeed> logger)
    {
        var resources = Assembly.GetManifestResourceNames().ToHashSet(StringComparer.Ordinal);
        using var reviewedSource = Assembly.GetManifestResourceStream("platform-updates/reviewed.json")!;
        _reviewed = JsonSerializer.Deserialize<Dictionary<string, ReviewedCopy>>(reviewedSource, NoteJson)
            ?? throw new InvalidDataException("Missing reviewed platform update text.");
        foreach (var (id, copy) in _reviewed)
        {
            if (id.Length > 80 || !Slug.IsMatch(id) || copy is null || copy.Date == default
                || !IsText(copy.Title, 100) || !IsText(copy.Description, 500)
                || !PlatformUpdatesAutomationValidation.IsLink(copy.Link)
                || !IsValidImage(copy.After, resources) || !IsValidImage(copy.Before, resources)
                || copy.Before is not null && (copy.After is null || copy.Before.Id == copy.After.Id))
                throw new InvalidDataException($"Invalid reviewed platform update: {id}");
        }

        var curated = PlatformUpdatesCatalog.Entries;
        var ids = curated.Select(update => update.Id).ToHashSet(StringComparer.Ordinal);
        var notes = new List<PlatformUpdate>();

        foreach (var resource in resources.Where(name => name.StartsWith(NotesPrefix, StringComparison.Ordinal))
                     .Order(StringComparer.Ordinal))
        {
            var id = resource[NotesPrefix.Length..^".json".Length];
            try
            {
                using var source = Assembly.GetManifestResourceStream(resource)!;
                var note = JsonSerializer.Deserialize<ReleaseNote>(source, NoteJson);
                if (!IsValid(id, note, resources) || !ids.Add(id))
                {
                    logger.LogWarning("Skipping invalid or duplicate LUP release note {Id}", id);
                    continue;
                }

                notes.Add(new PlatformUpdate(id, note!.Date, note.Title, note.Description, note.After)
                {
                    Authors = note.Authors ?? [], Link = note.Link
                });
            }
            catch (JsonException)
            {
                logger.LogWarning("Skipping malformed JSON for LUP release note {Id}", id);
            }
        }

        Entries = Array.AsReadOnly(notes.Concat(curated).OrderByDescending(update => update.Date).ToArray());
        WithImages = Array.AsReadOnly(Entries.Select(ApplyReviewedCopy).Where(update => update.After is not null).ToArray());
        _imageIds = Entries.SelectMany(update => new[] { update.After, update.Before })
            .Concat(_reviewed.Values.SelectMany(copy => new[] { copy.After, copy.Before }))
            .OfType<UpdateImage>().Select(image => image.Id).ToHashSet(StringComparer.Ordinal);
    }

    public IReadOnlyList<PlatformUpdate> Entries { get; }
    public IReadOnlyList<PlatformUpdate> WithImages { get; }

    public PlatformUpdate ApplyReviewedCopy(PlatformUpdate update) =>
        _reviewed.TryGetValue(update.Id, out var copy) && copy.Date == update.Date
            ? update with
            {
                Title = copy.Title, Description = copy.Description, Link = copy.Link,
                After = copy.After ?? update.After, Before = copy.After is null ? update.Before : copy.Before
            }
            : update;

    public Stream? OpenImage(string id) => _imageIds.Contains(id)
        ? Assembly.GetManifestResourceStream(ImageResource(id))
        : null;

    private static string ImageResource(string id) => $"platform-updates/{id}.webp";

    private static bool IsValid(string id, ReleaseNote? note, HashSet<string> resources) =>
        id.Length <= 80 && Slug.IsMatch(id)
        && note is { Date: var date } && date != default
        && IsText(note.Title, 100) && IsText(note.Description, 500)
        && (note.Authors is null || note.Authors.All(author => author is "Mathias" or "Kasper")
            && note.Authors.Distinct(StringComparer.Ordinal).Count() == note.Authors.Length)
        && PlatformUpdatesAutomationValidation.IsLink(note.Link) && IsValidImage(note.After, resources);

    private static bool IsValidImage(UpdateImage? image, HashSet<string> resources) =>
        image is null || IsText(image.Id, 80) && Slug.IsMatch(image.Id)
            && IsText(image.Alt, 200) && resources.Contains(ImageResource(image.Id));

    private static bool IsText(string? text, int limit) => !string.IsNullOrWhiteSpace(text) && text.Length <= limit;

    private sealed record ReleaseNote(DateOnly Date, string Title, string Description, string[]? Authors, UpdateImage? After, PlatformUpdateLink? Link);
    private sealed record ReviewedCopy(DateOnly Date, string Title, string Description, PlatformUpdateLink? Link, UpdateImage? After, UpdateImage? Before);
}
