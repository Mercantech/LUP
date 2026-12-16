using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Mercantec.Tech.Web.Pages;

public partial class Help
{
    [SupplyParameterFromQuery(Name = "guide")] public string? GuideId { get; set; }
    [SupplyParameterFromQuery(Name = "vis")] public string? Target { get; set; }

    private Audience _audience;
    private Topic[] _topics = [];
    private Topic _topic = null!;
    private Guide[] _visible = [];
    private Guide? _open;
    private ElementReference _searchField;
    private string _query = "";
    private bool _studentGuides, _copied, _unavailable;
    private string? _manualLink;

    private bool Searching => !string.IsNullOrWhiteSpace(_query);
    private bool CanTour => Auth.IsAuthenticated && !ViewAs.IsActive && Guid.TryParse(Auth.Subject, out _);
    private static string Pressed(bool value) => value ? "true" : "false";
    private Audience CurrentAudience => !Auth.IsAuthenticated ? Audience.Guest
        : ViewAs.IsActive ? Audience.Preview
        : Redirect.ShowsTeacherChrome ? Audience.Teacher : Audience.Student;
    private string SearchHint => _audience switch
    {
        Audience.Guest => "Søg fx efter login",
        Audience.Teacher when !_studentGuides => "Søg fx efter nyt hold",
        Audience.Preview => "Søg fx efter kalender",
        _ => "Søg fx efter aflevering"
    };

    protected override void OnInitialized()
    {
        Auth.AuthStateChanged += AccountChanged;
        ViewAs.Changed += AccountChanged;
    }

    protected override void OnParametersSet() => OpenSharedGuide();

    private void AccountChanged() => _ = InvokeAsync(() =>
    {
        if (_audience != CurrentAudience) OpenSharedGuide();
        StateHasChanged();
    });

    private void OpenSharedGuide()
    {
        _audience = CurrentAudience;
        _query = "";
        ChangeAudience(Target == "elev");
        if (string.IsNullOrWhiteSpace(GuideId)) return;
        foreach (var topic in _topics)
        {
            if (topic.Guides.FirstOrDefault(g => g.Id == GuideId) is not { } guide) continue;
            _topic = topic;
            // Put shared answers in view even on a phone with a long list of questions.
            _visible = topic.Guides.OrderByDescending(g => g == guide).ToArray();
            Open(guide);
            return;
        }
        _unavailable = true;
    }

    private void ChangeAudience(bool pupil)
    {
        _studentGuides = _audience == Audience.Teacher && pupil;
        _topics = TopicsFor(_studentGuides ? Audience.Student : _audience);
        _topic = _topics[0];
        ApplySearch();
    }

    private void PickTopic(ChangeEventArgs args)
    {
        if (_topics.FirstOrDefault(t => t.Name == args.Value?.ToString()) is { } topic)
            SelectTopic(topic);
    }

    private void SelectTopic(Topic topic)
    {
        _topic = topic;
        _query = "";
        _visible = _topic.Guides;
        Open(_visible[0]);
    }

    private void Toggle(Guide guide) => Open(_open == guide ? null : guide);

    private void Open(Guide? guide)
    {
        _open = guide;
        _copied = _unavailable = false;
        _manualLink = null;
    }

    private static string Normalize(string value) => value.ToLowerInvariant()
        .Replace("æ", "ae").Replace("ø", "oe").Replace("å", "aa").Replace("é", "e");

    private void Search(ChangeEventArgs args)
    {
        _query = args.Value?.ToString() ?? "";
        ApplySearch();
    }

    private void ApplySearch()
    {
        if (!Searching)
        {
            _visible = _topic.Guides;
        }
        else
        {
            var words = Normalize(_query).Split([' ', '?', ',', '.', '-', '!'], StringSplitOptions.RemoveEmptyEntries);
            var terms = words.Where(word => word is not ("jeg" or "min" or "mit" or "mine" or "man" or "hvordan"
                or "hvor" or "kan" or "ikke" or "er" or "en" or "et" or "i" or "paa" or "til" or "finde" or "finder")).ToArray();
            if (terms.Length == 0) terms = words;
            _visible = _topics.SelectMany(t => t.Guides)
                .Select(g => (Guide: g, Title: Normalize(g.Question), Text: Normalize($"{g.Answer} {g.Link} {g.Keywords}")))
                .Where(g => terms.All(word => g.Title.Contains(word) || g.Text.Contains(word)))
                .OrderByDescending(g => terms.Contains(g.Guide.Id))
                .ThenByDescending(g => terms.Count(word => g.Title.Contains(word)))
                .Select(g => g.Guide).ToArray();
        }
        Open(_visible.FirstOrDefault());
    }

    private Task SearchKey(KeyboardEventArgs args) =>
        args.Key == "Escape" && _query.Length != 0 ? ClearSearch() : Task.CompletedTask;

    private async Task ClearSearch()
    {
        SelectTopic(_topic);
        await _searchField.FocusAsync();
    }

    private async Task CopyLink(Guide guide)
    {
        var pupil = _studentGuides || _audience == Audience.Student;
        var link = Nav.ToAbsoluteUri($"/help?guide={guide.Id}" + (pupil ? "&vis=elev" : "")).AbsoluteUri;
        try
        {
            await Js.InvokeVoidAsync("navigator.clipboard.writeText", link);
            if (_open == guide) { _copied = true; _manualLink = null; }
        }
        catch (JSException)
        {
            if (_open == guide) { _copied = false; _manualLink = link; }
        }
    }

    public void Dispose()
    {
        Auth.AuthStateChanged -= AccountChanged;
        ViewAs.Changed -= AccountChanged;
    }
}
