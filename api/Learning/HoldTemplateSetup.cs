using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Api.Data.Entities;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Courses;
using Microsoft.EntityFrameworkCore;

namespace Mercantec.Tech.Api.Learning;

internal static class HoldTemplateSetup
{
    // LUP's school plan and the allocation of goals shared across H1–H6.
    // https://maalpinde.lup.dk/js/hovedforlobPlan.js
    // https://maalpinde.lup.dk/js/maalpindForlob.js
    // https://maalpinde.lup.dk/vuf/
    private static readonly Dictionary<string, SubjectPlan[]> Subjects = new(StringComparer.Ordinal)
    {
        ["h1"] = [new("16471"), new("17681", Range(1, 14)), new("16476", Range(1, 9)),
            new("16474", [.. Range(1, 13), 17]), new("17678"), new("16856"), new("16854")],
        ["h2"] = [new("17681", Range(15, 28)), new("16476", Range(10, 19)),
            new("16474", [15, 16, 18, 19, 20]), new("16858"), new("16857"), new("22248"),
            new("16475", Range(1, 10))],
        ["h3"] = [new("16474", [14, 21, 22, 23, 24]), new("16475", Range(11, 17)),
            new("16477", Range(1, 10)), new("16484", Range(1, 5)), new("6295"),
            new("17682", Range(1, 14))],
        ["h4"] = [new("16477", Range(11, 15)), new("16484", Range(6, 15)), new("22973"),
            new("16478"), new("16479"), new("6239"), new("6278")],
        ["h5"] = [new("17682", Range(15, 24)), new("17683"), new("20555"), new("20556"),
            new("16879"), new("16480"), new("16481"), new("6277")],
        ["h6"] = [new("16878"), new("6279")],
        ["deploy-or-die"] = [new("20738"), new("22253")],
        ["game-design"] = [new("15937"), new("15938"), new("17334")],
        ["machine-learning"] = [new("17348"), new("20557")]
    };

    internal static CourseTemplate? Find(string? slug) =>
        CourseTemplateCatalog.Find(slug?.Trim()) is { } template && Subjects.ContainsKey(template.Slug)
            ? template
            : null;

    internal static async Task<bool> StageAsync(AppDbContext db, Hold hold, CourseTemplate? template,
        MaalpindeClient? source, CancellationToken ct)
    {
        if (template is null) return true;
        if (await LoadGoalsAsync(hold.Id, template, source, ct) is not { } goals) return false;

        hold.TemplateSlug = template.Slug;
        db.HoldLearningGoals.AddRange(goals);
        StageDraft(db, hold.Id, template);
        return true;
    }

    internal static async Task StageStandardQuestsAsync(AppDbContext db, Guid holdId, string slug, CancellationToken ct)
    {
        var standard = await db.StandardQuests.AsNoTracking().Where(q => q.Plans.Any(plan => plan.TemplateSlug == slug))
            .OrderBy(q => q.Title).ThenBy(q => q.Id).ToArrayAsync(ct);
        db.LearningQuests.AddRange(standard.Select(q => QuestDefinition.Create(new SaveQuest(holdId, q.Title,
            q.Description, q.SubmissionMode, Published: false, DeadlineUtc: null, Kind: q.Kind, Required: q.Required,
            RewardXp: q.RewardXp, RewardGold: q.RewardGold))));
    }

    internal static async Task<List<HoldLearningGoal>?> LoadGoalsAsync(Guid holdId, CourseTemplate template,
        MaalpindeClient? source, CancellationToken ct) =>
        source is not null && await source.TryGetAsync(ct) is { } catalog
            ? ReadGoals(holdId, template.Slug, catalog)
            : null;

    internal static Task<int> InsertGoalAsync(AppDbContext db, HoldLearningGoal goal, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO hold_learning_goals ("HoldId", "SourceVersion", "EffectiveDate", "SubjectCode", "SubjectName", "Number", "Text")
            VALUES ({goal.HoldId}, {goal.SourceVersion}, {goal.EffectiveDate}, {goal.SubjectCode}, {goal.SubjectName}, {goal.Number}, {goal.Text})
            ON CONFLICT ("HoldId", "SourceVersion", "SubjectCode", "Number") DO NOTHING
            """, ct);

    internal static void StageDraft(AppDbContext db, Guid holdId, CourseTemplate template) =>
        db.TeachingCourses.Add(new TeachingCourse
        {
            Id = Guid.NewGuid(),
            HoldId = holdId,
            Title = template.Title,
            Description = template.Lead + "\n\nProjekt: " + template.Project,
            LearningObjectives = string.Join('\n', template.Goals.Select(goal => "• " + goal))
        });

    private static List<HoldLearningGoal>? ReadGoals(Guid holdId, string slug, MaalpindeCatalog catalog)
    {
        var byCode = catalog.Fag.ToLookup(subject => subject.Kode, StringComparer.Ordinal);
        var imported = new List<HoldLearningGoal>();
        foreach (var plan in Subjects[slug])
        {
            var subjects = byCode[plan.Code].ToArray();
            if (subjects.Length != 1 || string.IsNullOrWhiteSpace(subjects[0].Betegnelse)) return null;

            var subject = subjects[0];
            var goals = subject.Maalpinde.Where(goal => plan.Numbers?.Contains(goal.Nummer) ?? true).ToArray();
            if (goals.Length == 0 || (plan.Numbers is not null && goals.Length != plan.Numbers.Length)
                || goals.DistinctBy(goal => goal.Nummer).Count() != goals.Length
                || goals.Any(goal => goal.Nummer <= 0 || string.IsNullOrWhiteSpace(goal.Tekst)))
                return null;

            imported.AddRange(goals.Select(goal => new HoldLearningGoal
            {
                HoldId = holdId,
                SourceVersion = catalog.RegelgrundlagsId,
                EffectiveDate = catalog.IkraftTraedelsesdato,
                SubjectCode = subject.Kode,
                SubjectName = subject.Betegnelse,
                Number = goal.Nummer,
                Text = goal.Tekst
            }));
        }
        return imported;
    }

    private static int[] Range(int first, int last) => Enumerable.Range(first, last - first + 1).ToArray();

    private sealed record SubjectPlan(string Code, int[]? Numbers = null);
}
