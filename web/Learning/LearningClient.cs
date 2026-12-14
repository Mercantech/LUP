using System.Net.Http.Headers;
using System.Net.Http.Json;
using Mercantec.Tech.Web.Activity;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Components.Forms;

namespace Mercantec.Tech.Web.Learning;

public sealed partial class LearningClient(HttpClient http, ActionCenterChanges? actionChanges = null)
{
    public const long MaxFileBytes = 100 * 1024 * 1024;

    public Task<LearningHold[]> Holds(CancellationToken ct) => Get<LearningHold[]>("quests/holds", ct);
    public Task<LearningMember[]> Members(Guid holdId, CancellationToken ct) => Get<LearningMember[]>($"quests/members?holdId={holdId}", ct);
    public Task<QuestView[]> Quests(Guid holdId, CancellationToken ct, Guid? asUser = null, bool sharedOnly = false) => Get<QuestView[]>($"quests?holdId={holdId}" + (asUser is Guid user ? $"&asUser={user:D}" : sharedOnly ? "&sharedOnly=true" : ""), ct);
    public Task<QuestView> Quest(Guid id, CancellationToken ct) => Get<QuestView>($"quests/{id}", ct);
    public Task<HoldCalendarOverview> CalendarOverview(DateTimeOffset from, DateTimeOffset to, Guid? asUser, CancellationToken ct)
    {
        var url = $"calendar/holds?from={Uri.EscapeDataString(from.ToString("O"))}&to={Uri.EscapeDataString(to.ToString("O"))}";
        if (asUser is Guid user)
            url += $"&asUser={user:D}";
        return Get<HoldCalendarOverview>(url, ct);
    }
    public Task<HoldCalendarEventView[]> Calendar(Guid holdId, CancellationToken ct, Guid? asUser = null, bool sharedOnly = false) => Get<HoldCalendarEventView[]>($"holds/{holdId}/calendar" + (asUser is Guid user ? $"?asUser={user:D}" : sharedOnly ? "?sharedOnly=true" : ""), ct);
    public Task<HoldCalendarEventView> CreateEvent(SaveHoldCalendarEvent body, CancellationToken ct) => Send<HoldCalendarEventView>(HttpMethod.Post, $"holds/{body.HoldId}/calendar", body, ct);
    public Task<HoldCalendarEventView> UpdateEvent(Guid id, SaveHoldCalendarEvent body, CancellationToken ct) => Send<HoldCalendarEventView>(HttpMethod.Put, $"holds/{body.HoldId}/calendar/{id}", body, ct);
    public Task<System.Text.Json.JsonElement> DeleteEvent(Guid holdId, Guid id, int version, CancellationToken ct) => Send<System.Text.Json.JsonElement>(HttpMethod.Delete, $"holds/{holdId}/calendar/{id}?version={version}", new { }, ct);
    public Task<HoldStandardQuestCatalog> StandardQuests(Guid holdId, CancellationToken ct) =>
        Get<HoldStandardQuestCatalog>($"holds/{holdId:D}/standard-quests", ct);
    public Task<AddedStandardQuests> AddStandardQuests(Guid holdId, AddStandardQuests body, CancellationToken ct) =>
        Send<AddedStandardQuests>(HttpMethod.Post, $"holds/{holdId:D}/standard-quests", body, ct);
    public Task<QuestView> CreateQuest(SaveQuest body, CancellationToken ct) => Send<QuestView>(HttpMethod.Post, "quests", body, ct);
    public Task<QuestSeriesView> CreateQuestSeries(CreateQuestSeries body, CancellationToken ct) => Send<QuestSeriesView>(HttpMethod.Post, "quests/series", body, ct);
    public Task<QuestView> UpdateQuest(Guid id, SaveQuest body, CancellationToken ct) => Send<QuestView>(HttpMethod.Put, $"quests/{id}", body, ct);
    public Task<LearningGroupView[]> Groups(Guid holdId, CancellationToken ct) => Get<LearningGroupView[]>($"groups?holdId={holdId}", ct);
    public Task<LearningGroupView> SaveGroup(SaveLearningGroup body, CancellationToken ct) => Send<LearningGroupView>(HttpMethod.Post, "groups", body, ct);
    public Task<LearningGroupView> UpdateGroup(Guid id, SaveLearningGroup body, CancellationToken ct) => Send<LearningGroupView>(HttpMethod.Put, $"groups/{id}", body, ct);
    public Task<SubmissionView[]> Submissions(Guid questId, CancellationToken ct) => Get<SubmissionView[]>($"submissions?questId={questId}", ct);
    public Task<SubmissionView> Submission(Guid id, CancellationToken ct) => Get<SubmissionView>($"submissions/{id}", ct);
    public Task<SubmissionView> Start(StartSubmission body, CancellationToken ct) => Send<SubmissionView>(HttpMethod.Post, "submissions", body, ct);
    public Task<SubmissionView> SaveDraft(Guid id, SaveSubmissionDraft body, CancellationToken ct) => Send<SubmissionView>(HttpMethod.Put, $"submissions/{id}/draft", body, ct);
    public Task<SubmissionView> Submit(Guid id, SubmitSubmission body, CancellationToken ct) => Send<SubmissionView>(HttpMethod.Post, $"submissions/{id}/submit", body, ct);
    public Task<SubmissionView> Review(Guid id, ReviewSubmission body, CancellationToken ct) => Send<SubmissionView>(HttpMethod.Post, $"submissions/{id}/feedback", body, ct);
    public Task<CourseMaterialView[]> Materials(Guid holdId, CancellationToken ct) => Get<CourseMaterialView[]>($"materials?holdId={holdId}", ct);
    public Task<CourseMaterialView> AddMaterial(CreateCourseMaterial body, CancellationToken ct) => Send<CourseMaterialView>(HttpMethod.Post, "materials", body, ct);
    public Task<CourseMaterialView> UpdateMaterial(Guid id, UpdateCourseMaterial body, CancellationToken ct) => Send<CourseMaterialView>(HttpMethod.Put, $"materials/{id}", body, ct);
    public Task<FilePreview> Preview(Guid id, CancellationToken ct) => Get<FilePreview>($"files/{id}/preview", ct);
    public Task<FileTextPreview> Text(Guid id, CancellationToken ct) => Get<FileTextPreview>($"files/{id}/text", ct);
    public Task<FileArchivePreview> Archive(Guid id, CancellationToken ct) => Get<FileArchivePreview>($"files/{id}/archive", ct);
    public Task<FileWebPreview> PrepareWebPreview(Guid id, CancellationToken ct) => Send<FileWebPreview>(HttpMethod.Post, $"files/{id}/web-preview", new { }, ct);

    public string FileUrl(string url) => new Uri(http.BaseAddress!, url).AbsoluteUri;

    public async Task<UploadedFile> Upload(IBrowserFile file, Guid holdId, CancellationToken ct)
    {
        if (file.Size > MaxFileBytes)
            throw new LearningException("Filen er større end den aktuelle grænse på 100 MiB.");
        await using var stream = file.OpenReadStream(MaxFileBytes, ct);
        using var content = new MultipartFormDataContent();
        using var fileContent = new StreamContent(stream);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(fileContent, "file", file.Name);
        content.Add(new StringContent(holdId.ToString()), "holdId");
        using var request = new HttpRequestMessage(HttpMethod.Post, "files") { Content = content };
        using var response = await http.SendAsync(request, ct);
        return await Read<UploadedFile>(response, ct);
    }

    private async Task<T> Get<T>(string url, CancellationToken ct)
    {
        using var response = await http.GetAsync(url, ct);
        return await Read<T>(response, ct);
    }

    private async Task<T> Send<T>(HttpMethod method, string url, object body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        using var response = await http.SendAsync(request, ct);
        var result = await Read<T>(response, ct);
        actionChanges?.Notify();
        return result;
    }

    private static async Task<T> Read<T>(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode)
        {
            ApiError? error = null;
            try { error = await response.Content.ReadFromJsonAsync<ApiError>(ct); }
            catch (System.Text.Json.JsonException) { }
            var message = (int)response.StatusCode switch
            {
                401 => "Log ind igen for at åbne dine materialer og afleveringer.",
                403 => "Din konto har ikke adgang til denne handling.",
                404 => "Indholdet er ikke tilgængeligt for din konto.",
                409 => "Indholdet er ændret. Hent den seneste version, før du fortsætter.",
                413 => "Filen er for stor til serverens uploadgrænse.",
                503 => "Fillageret er ikke tilgængeligt lige nu.",
                _ => "Handlingen kunne ikke gemmes. Kontrollér felterne, og prøv igen."
            };
            message = error?.Error switch
            {
                "calendar_event_changed" => "Aktiviteten er ændret. Hent den seneste version, før du fortsætter.",
                "invalid_calendar_event" => "Kontrollér dato, varighed og eventuel tilknyttet quest, og prøv igen.",
                "empty_submission" => "Skriv en tekst, eller tilføj mindst én fil, før du afleverer.",
                "invalid_submission_mode" => "Vælg den afleveringsform, som opgaven tillader.",
                "invalid_group_set" => "Gruppen kan ikke bruges til denne opgave. Se dine grupper, eller bed underviseren om hjælp.",
                "group_changed" => "Gruppens deltagere er ændret. Gem din tekst et sikkert sted, og opdatér opgaven, før du afleverer igen.",
                "invalid_project_media" => "Kontrollér filtypen. Billeder skal være JPG, PNG eller WebP op til 12 MiB og 20 megapixel. Brug MP4 eller WebM op til 100 MiB til video.",
                "project_rule_changed" => "Questens regler er ændret. Opdatér projektet, og vælg questen igen.",
                "project_upload_changed" => "Uploaden er allerede afsluttet eller ændret. Hent projektet igen for at se resultatet.",
                "incomplete_upload" => "Hele filen blev ikke modtaget. Prøv igen.",
                "invalid_attachment" => "En fil kan ikke knyttes til afleveringen. Kontrollér, at den er uploadet til dette hold.",
                "invalid_quest_audience" => "Vælg elever eller aktive grupper fra det samme hold. Kontrollér også gruppesættet.",
                "invalid_quest_series" => "Vælg mindst én forekomst i en periode på højst 90 dage.",
                "invalid_repeat_time" => "Tidspunktet rammer skift mellem sommer- og vintertid. Vælg et andet klokkeslæt.",
                "quest_series_exists" => "Gentagelsen er allerede oprettet med andre oplysninger. Opdatér listen, før du opretter en ny serie.",
                "submission_mode_in_use" => "Der findes allerede afleveringer. Afleveringsform, gruppesæt og modtagere kan derfor ikke ændres. Kopiér questen til en ny opgave i stedet.",
                "no_web_entrypoint" => "Arkivet indeholder ingen understøttet startside. Upload et komplet web-build med index.html.",
                "web_preview_disabled" or "web_preview_not_configured" => "Spilvisning kræver, at serverens særskilte spildomæne er konfigureret.",
                _ => message
            };
            throw new LearningException(message, error?.Error);
        }
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(ct)
                ?? throw new LearningException("Serveren returnerede et tomt svar.");
        }
        catch (System.Text.Json.JsonException)
        {
            throw new LearningException("Serveren returnerede et uventet svar. Prøv igen.");
        }
    }

    private sealed record ApiError(string? Error);
}

public sealed class LearningException(string message, string? code = null) : Exception(message)
{
    public string? Code { get; } = code;
}
