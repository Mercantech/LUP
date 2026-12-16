using System.Net;
using System.Net.Http.Headers;
using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Components.Forms;

namespace Mercantec.Tech.Web.Learning;

public sealed partial class LearningClient
{
    public Task<ProjectMediaView> ProjectMedia(Guid id, CancellationToken ct) =>
        Get<ProjectMediaView>($"projects/group/{id}/media", ct);
    public Task<ProjectQuestSettings> AutomaticQuests(Guid holdId, CancellationToken ct) =>
        Get<ProjectQuestSettings>($"projects/hold/{holdId}/automatic-quests", ct);
    public Task<ProjectQuestSettings> SaveAutomaticQuests(Guid holdId, ProjectQuestSettings settings, CancellationToken ct) =>
        Send<ProjectQuestSettings>(HttpMethod.Put, $"projects/hold/{holdId}/automatic-quests", settings, ct);
    public Task<ProjectVideoSetting[]> VideoSettings(Guid holdId, CancellationToken ct) =>
        Get<ProjectVideoSetting[]>($"holds/{holdId}/project-video", ct);
    public Task<bool> SetVideoRule(Guid holdId, Guid questId, bool enabled, CancellationToken ct) =>
        Send<bool>(HttpMethod.Put, $"holds/{holdId}/project-video/{questId}", new SetProjectVideo(enabled), ct);
    public Task<bool> RetryUpload(Guid id, Guid uploadId, CancellationToken ct) =>
        Send<bool>(HttpMethod.Post, $"projects/group/{id}/media/{uploadId}/retry", new { }, ct);
    public Task<bool> CancelUpload(Guid id, Guid uploadId, CancellationToken ct) =>
        Send<bool>(HttpMethod.Delete, $"projects/group/{id}/media/{uploadId}", new { }, ct);

    public async Task<ProjectMediaStatus> UploadMedia(Guid id, Guid uploadId, string kind, string title,
        Guid? questId, IBrowserFile file, Action<int> progress, CancellationToken ct)
    {
        if (file.Size == 0 || file.Size > (kind == "image" ? 12 * 1024 * 1024 : MaxFileBytes))
            throw new LearningException("Vælg en fil inden for størrelsesgrænsen.");
        using var form = new MultipartFormDataContent();
        var body = new ProgressContent(file, progress, ct);
        body.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(body, "file", file.Name);
        form.Add(new StringContent(uploadId.ToString()), "uploadId");
        form.Add(new StringContent(kind), "kind");
        form.Add(new StringContent(title), "title");
        if (questId.HasValue) form.Add(new StringContent(questId.Value.ToString()), "questId");
        using var response = await http.PostAsync($"projects/group/{id}/media", form, ct);
        return await Read<ProjectMediaStatus>(response, ct);
    }

    private sealed class ProgressContent(IBrowserFile file, Action<int> progress, CancellationToken ct) : HttpContent
    {
        protected override bool TryComputeLength(out long length)
        {
            length = file.Size;
            return true;
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await using var source = file.OpenReadStream(MaxFileBytes, ct);
            var buffer = new byte[128 * 1024];
            var previous = 0;
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await stream.WriteAsync(buffer.AsMemory(0, read), ct);
                total += read;
                var percent = (int)(total * 100 / file.Size);
                if (percent > previous) progress(previous = percent);
            }
            if (total != file.Size) throw new LearningException("Hele filen kunne ikke læses. Vælg den igen.");
        }
    }
}
