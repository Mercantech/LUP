using Mercantec.Tech.Contracts;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Pages;

public partial class DeploymentDashboard
{
    [Parameter, EditorRequired] public DeploymentOverview Data { get; set; } = default!;
    [Parameter, EditorRequired] public EventCallback<string> SelectService { get; set; }

    private sealed record Entry(DeploymentProject Project, DeploymentService Service, DeploymentEvent Event, DateTimeOffset Time)
    {
        public DeploymentAddress? OnlineAddress => Service.Addresses.FirstOrDefault(a => a.State == "online");
        public string? ServiceLabel => string.Equals(Project.Title.Trim(), Service.Name.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null : Service.Name;
        public string? RunTime => Event.StartedAt != null && Event.FinishedAt >= Event.StartedAt
            ? ProjectDeployments.Duration(Event) : null;
        public string? Subtitle => ServiceLabel ?? (RunTime is { } duration ? $"Varighed {duration}" : Project.GroupName);
    }

    private DeploymentOverview? _previous;
    private Entry? _release;
    private Entry[] _attempts = [];
    private DateTimeOffset _now;
    private DateTimeOffset? _watermark, _celebration;

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_previous, Data)) return;
        _now = DateTimeOffset.UtcNow;
        _previous = Data;
        var attempts = new List<Entry>();
        _release = null;
        foreach (var project in Data.Projects)
        foreach (var service in project.Repositories.SelectMany(repo => repo.Services))
        {
            // Older API responses only contain Latest. A new failed attempt must not hide a successful release.
            var recent = service.Recent is { Length: > 0 } items ? items :
                service.Latest is { } latest ? [latest] : Array.Empty<DeploymentEvent>();
            foreach (var item in recent)
                if (item.AttemptTime() is { } at) attempts.Add(new(project, service, item, at));

            var success = service.LastSuccess ?? recent.Where(e => e.Status == "done").MaxBy(e => e.ReleaseTime());
            if (success is { Status: "done" } && success.ReleaseTime() is { } time
                && (_release == null || time > _release.Time))
                _release = new(project, service, success, time);
        }
        _attempts = attempts.OrderByDescending(a => a.Time).ThenByDescending(a => a.Event.StartedAt)
            .ThenBy(a => a.Service.Key, StringComparer.Ordinal).Take(5).ToArray();

        // Start at the first snapshot. An older service discovered during a partial scan is not a new deploy.
        _celebration = null;
        var firstRead = _watermark == null;
        _watermark ??= Data.FetchedAt ?? _now;
        if (_release != null && _release.Time > _watermark)
        {
            _watermark = _release.Time;
            if (!firstRead) _celebration = _release.Time;
        }
    }

    private static string Iso(DateTimeOffset time) => time.ToString("O");
    private static string Icon(string status) => status switch
    {
        "done" => "check", "error" or "cancelled" => "close", "running" => "loop", _ => "commit"
    };

    private string When(DateTimeOffset time)
    {
        var age = _now - time;
        if (age < TimeSpan.FromMinutes(-1)) return ProjectDeployments.Stamp(time);
        if (age.TotalMinutes < 1) return "Lige nu";
        if (age.TotalHours < 1) return $"For {(int)age.TotalMinutes} min. siden";
        if (age.TotalHours < 2) return "For 1 time siden";
        if (age.TotalDays < 1) return $"For {(int)age.TotalHours} timer siden";
        return ProjectDeployments.Stamp(time);
    }
}
