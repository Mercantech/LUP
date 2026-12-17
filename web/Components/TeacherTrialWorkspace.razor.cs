using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Learning;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Components;

public partial class TeacherTrialWorkspace
{
    [Parameter] public QuestView? Quest { get; set; }
    [Parameter] public EventCallback OnReset { get; set; }
    private TeacherTrial Session = null!;
    private static readonly (string Key, string Label, string Icon)[] Tabs =
    [
        ("project", "Projekt", "folder"), ("log", "Logbog", "book"), ("submit", "Aflevering", "file"),
        ("quests", "Mine quests", "target"), ("quiz", "Videnstjek", "test"), ("poll", "Afstemning", "chart")
    ];
    private string _name = "", _generated = "", _template = "", _tab = "project";
    private string _description = "", _readme = "", _log = "";
    private readonly Dictionary<string, string> _logDrafts = new();
    private int _size = 2;
    private string? _message, _cover;
    private bool _dismissed, _reset;
    private bool NeedsGroup => _tab is "project" or "log" || _tab == "submit" && Session.SubmissionMode == "group";

    protected override void OnInitialized()
    {
        Session = new(Quest);
        _tab = Session.Goals.FirstOrDefault(g => g.Key == Session.Focus)?.Tab ?? "project";
        Shuffle();
    }

    private void Shuffle() => _name = _generated = ProjectNames.Suggest(Guid.NewGuid(), [_name]);
    private void Create()
    {
        Session.Create(_name, _size == 2, _template);
        if (Session.Group == null) return;
        _message = "Testprojektet er klar. Du kan nu gemme filer og tekst i prøven.";
    }

    private void Open(string tab)
    {
        _tab = tab;
        _message = null;
        _reset = false;
    }

    private void Switch(ChangeEventArgs args)
    {
        _logDrafts[Session.Member] = _log;
        Session.Switch(args.Value?.ToString() ?? "");
        _log = _logDrafts.GetValueOrDefault(Session.Member, "");
        _message = null;
        _dismissed = false;
    }

    private void ImageSaved(string url) { _cover = url; Completed("image"); }
    private void VideoSaved(string url) => Completed("video");
    private void Approved(bool group) => Completed("assignment", asGroup: group);
    private void SaveText(string key, string text)
    {
        _message = key switch
        {
            "description" => "Projektbeskrivelsen er gemt i prøven.",
            "readme" => "README er gemt i testprojektet.",
            _ => $"Logbogen er gemt for {Session.Member}."
        };
        Completed(key, text);
    }

    private void Completed(string key, string? text = null, bool asGroup = false)
    {
        if (Session.Complete(key, text, asGroup)) _dismissed = false;
    }

    private void Claim(TeacherTrial.Goal reward)
    {
        if (Session.Claim(reward))
            _message = $"{Session.Member} har indløst {reward.Gold} guld og {reward.Xp} XP i prøven.";
    }
}
