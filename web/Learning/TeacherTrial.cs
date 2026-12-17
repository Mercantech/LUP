using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Web.Learning;

// Intentionally owned by one mounted page. No repository, browser storage, user IDs or live wallet.
public sealed class TeacherTrial
{
    public sealed record Goal(string Key, string Title, int Xp, int Gold, string Tab, bool Shared);
    private readonly HashSet<(string Member, string Goal)> _earned = [];
    private readonly HashSet<(string Member, string Goal)> _claimed = [];
    public IReadOnlyList<Goal> Goals { get; }
    public string[] Members { get; private set; } = ["Maja"];
    public string Member { get; private set; } = "Maja";
    public string? Group { get; private set; }
    public string? Repository { get; private set; }
    public string? Template { get; private set; }
    public Dictionary<string, string> Logs { get; } = [];
    public string SubmissionMode { get; }
    public int ReadmeWords { get; }
    public string? Paused { get; }
    public string? Focus { get; }
    public int Gold => Goals.Where(Claimed).Sum(x => x.Gold);
    public int Xp => Goals.Where(Claimed).Sum(x => x.Xp);
    public bool Earned(Goal goal) => _earned.Contains((Member, goal.Key));
    public bool Claimed(Goal goal) => _claimed.Contains((Member, goal.Key));
    public IEnumerable<Goal> Pending => Goals.Where(g => Earned(g) && !Claimed(g));

    public TeacherTrial(QuestView? source = null)
    {
        Focus = source?.ProjectRequirement ?? (source?.ProjectVideo == true ? "video" : source == null ? null : "assignment");
        Paused = source?.ProjectAutomationPaused == true ? Focus : null;
        SubmissionMode = Focus == "assignment" ? source!.SubmissionMode : "either";
        ReadmeWords = Focus == "readme" && source?.ProjectMinWords is > 0 ? source.ProjectMinWords.Value : new ProjectQuestOptions().ReadmeWords;
        Goal Make(string key, string title, string tab, string kind = "side", bool shared = true)
        {
            var (xp, gold) = QuestRewards.DefaultsFor(kind);
            return source != null && Focus == key
                ? new(key, source.Title, source.RewardXp, source.RewardGold, tab, shared)
                : new(key, title, xp, gold, tab, shared);
        }
        Goals = [
            Make("description", "Præsentér jeres projekt", "project"),
            Make("image", "Giv projektet et billede", "project"),
            Make("video", "Vis jeres projekt i en video", "project"),
            Make("readme", "Dokumentér projektet i README", "project"),
            Make("logbook", "Skriv i dagens logbog", "log", "daily", false),
            Make("assignment", "Forklar jeres løsning", "submit", "main", false)
        ];
    }

    public void Create(string name, bool pair, string template)
    {
        if (Group != null || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(template)) return;
        Group = name.Trim();
        Repository = ProjectNames.Repository("Programmering", Group, Guid.NewGuid());
        Template = template;
        if (pair) Members = ["Maja", "Emil"];
    }

    public void Switch(string name)
    {
        if (Members.Contains(name)) Member = name;
    }

    public bool Complete(string key, string? text = null, bool asGroup = false)
    {
        if (Goals.FirstOrDefault(g => g.Key == key) is not { } goal) return false;
        if (key == "description" && !ProjectQuestWords.HasEnough(text, ProjectQuestOptions.DescriptionWords)
            || key == "readme" && !ProjectQuestWords.HasEnough(text, ReadmeWords)
            || key == "logbook" && !ProjectQuestWords.HasEnough(text, 1)) return false;
        if (key == "assignment" && (asGroup && SubmissionMode == "individual" || !asGroup && SubmissionMode == "group")) return false;
        if ((key != "assignment" || asGroup) && Group == null) return false;
        if (key == "logbook") Logs[Member] = text!;
        if (key == Paused) return false;
        var changed = false;
        foreach (var member in goal.Shared || (key == "assignment" && asGroup) ? Members : new[] { Member })
            changed |= _earned.Add((member, key));
        return changed;
    }

    public bool Claim(Goal goal) => Goals.Contains(goal) && Earned(goal) && _claimed.Add((Member, goal.Key));
}
