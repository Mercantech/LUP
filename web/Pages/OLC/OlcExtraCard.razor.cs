using System.Globalization;
using Mercantec.Tech.Contracts;
using Mercantec.Tech.Web.Learning;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Pages.OLC;

public partial class OlcExtraCard
{
    [Parameter, EditorRequired] public OlcPanel Panel { get; set; }
    [Parameter, EditorRequired] public OlcBox Box { get; set; } = default!;
    [Parameter, EditorRequired] public OlcExtras Extras { get; set; } = default!;
    [Parameter, EditorRequired] public DateTimeOffset Now { get; set; }
    [Parameter] public OlcDay? Schedule { get; set; }
    [Parameter] public DailyQuoteToday? Quote { get; set; }

    private string PanelClass => Panel switch
    {
        OlcPanel.Next => "olc-next",
        OlcPanel.Timer => "olc-timer",
        OlcPanel.Qr => "olc-qr",
        OlcPanel.Tip => "olc-tip",
        OlcPanel.Quote => "olc-quote",
        _ => ""
    };

    private static readonly (string Topic, string Advice, string Code)[] Tips =
    [
        ("C#", "Brug en standardværdi, hvis navnet er null.", "var navn = input ?? \"Gæst\";"),
        ("Git", "Se hvad du har gjort klar til næste commit.", "git diff --staged"),
        ("SQL", "Find rækker, hvor mailadressen mangler.", "WHERE email IS NULL"),
        ("HTML", "Angiv sidens sprog for skærmlæsere.", "<html lang=\"da\">"),
        ("CSS", "Lad indre afstand tælle med i bredden.", "box-sizing: border-box;"),
        ("C#", "Tjek om listen har mindst ét element.", "bool harData = elever.Any();"),
        ("Git", "Se de fem nyeste commits i kort form.", "git log -5 --oneline"),
        ("SQL", "Sortér med de nyeste datoer først.", "ORDER BY dato DESC"),
        ("JavaScript", "Sammenlign både type og værdi.", "42 === \"42\"  // false"),
        (".NET", "Kør projektets tests fra terminalen.", "dotnet test"),
        ("Python", "Få både indeks og værdi i en løkke.", "for i, x in enumerate(data):"),
        ("CSS", "Giv både rækker og kolonner luft i et grid.", "gap: 1rem;")
    ];

    // Reserve room for wide glyphs and for the gaps left by long words.
    // The card itself scales each range to its available width and height.
    private static string QuoteSize(string text)
    {
        var width = text.Length + text.Count(c => char.IsUpper(c) || c == 'w' || c >= '\u0300')
            + 6 * text.Split(' ').Count(word => word.Length > 12);
        return width switch
        {
            < 44 => "short",
            < 92 => "medium",
            < 154 => "long",
            < 222 => "wide",
            _ => "dense"
        };
    }

    private OlcUpcoming? NextActivity()
    {
        if (Schedule is null) return null;
        var next = Schedule.Later?.Where(a => a.Start > Now).MinBy(a => a.Start);
        foreach (var group in Schedule.Classes)
        foreach (var lesson in Dashboard.Activities(group))
        {
            if (lesson.Start <= Now || (next is not null && next.Start <= lesson.Start)) continue;
            next = new(group.Name, lesson.Title, lesson.Start, lesson.End);
        }
        return next;
    }

    private string StartLabel(DateTimeOffset start)
    {
        var local = HoldTime.Local(start);
        var day = (local.Date - HoldTime.Local(Now).Date).Days switch
        {
            0 => "I dag",
            1 => "I morgen",
            _ => local.ToString("ddd d'/'M", CultureInfo.GetCultureInfo("da-DK"))
        };
        return $"{day} kl. {local:HH.mm}";
    }

    private static string Countdown(TimeSpan until)
    {
        var left = TimeSpan.FromSeconds(Math.Ceiling(until.TotalSeconds));
        if (left.Days > 0) return $"Om {left.Days} d. {left.Hours} t.";
        if (left.Hours > 0) return $"Om {left.Hours} t. {left.Minutes} min.";
        if (left.Minutes > 0) return $"Om {left.Minutes} min. {left.Seconds:00} sek.";
        return $"Om {left.Seconds} sek.";
    }

    private int SecondsLeft(int duration) => Extras.TimerEnd is { } end
        ? (int)Math.Clamp(Math.Ceiling((end - Now).TotalSeconds), 0, duration)
        : Math.Clamp(Extras.PausedSeconds ?? duration, 0, duration);

    private static string Clock(int seconds) => seconds >= 3600
        ? $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}"
        : $"{seconds / 60:00}:{seconds % 60:00}";
}
