using System.Net.Http.Json;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Web.Learning;

public sealed partial class LearningClient
{
    public async Task<ProjectLogbook> GetProjectLogbook(Guid projectId, Guid? memberId, DateOnly? date, CancellationToken ct)
    {
        var query = new List<string>();
        if (memberId.HasValue) query.Add($"memberId={memberId:D}");
        if (date.HasValue) query.Add("date=" + date.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        var url = $"group-projects/{projectId:D}/logbook" + (query.Count == 0 ? "" : "?" + string.Join("&", query));
        using var response = await http.GetAsync(url, ct);
        return await ReadLogbook(response, projectId, memberId, date, ct);
    }

    public async Task<ProjectLogbook> SaveProjectLogbook(Guid projectId, SaveProjectLog entry, CancellationToken ct)
    {
        using var response = await http.PutAsJsonAsync($"group-projects/{projectId:D}/logbook", entry, ct);
        var book = await ReadLogbook(response, projectId, entry.MemberId, entry.Date, ct);
        actionChanges?.Notify();
        return book;
    }

    public async Task<ProjectLogbook> SendProjectLogFeedback(Guid projectId, AddProjectLogFeedback feedback, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync($"group-projects/{projectId:D}/logbook/feedback", feedback, ct);
        return await ReadLogbook(response, projectId, feedback.MemberId, feedback.Date, ct);
    }

    private static async Task<ProjectLogbook> ReadLogbook(HttpResponseMessage response, Guid project, Guid? member, DateOnly? date, CancellationToken ct)
    {
        response.EnsureSuccessStatusCode();
        var book = await Read<ProjectLogbook>(response, ct);
        if (book.ProjectId != project || member.HasValue && book.MemberId != member || date.HasValue && book.Date != date
            || book.Members is null || book.WrittenDays is null || book.CompletedDays is null || book.StartsOn > book.EndsOn
            || book.MemberId.HasValue && !book.Members.Any(m => m.Id == book.MemberId))
            throw new LearningException("Logbogen blev ændret. Åbn den igen.");
        return book;
    }
}
