using System.Net.Mail;
using System.Text.Json;
using Mercantec.Tech.Api.Data;
using Mercantec.Tech.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;

namespace Mercantec.Tech.Api.Classroom;

public static class ClassroomRosterRules
{
    public static async Task<bool> BelongsToHoldAsync(AppDbContext db, Guid holdId, Guid? rosterId, CancellationToken ct) =>
        rosterId is null || await db.ClassroomRosters.AnyAsync(r => r.Id == rosterId && r.HoldId == holdId, ct);

    public static async Task<bool> AllowsAsync(AppDbContext db, Guid holdId, Guid? rosterId,
        string? email, string? githubLogin, CancellationToken ct)
    {
        if (rosterId is null) return true;
        var json = await db.ClassroomRosters.Where(r => r.Id == rosterId && r.HoldId == holdId)
            .Select(r => r.MembersJson).SingleOrDefaultAsync(ct);
        return json is not null && Read(json).Any(member =>
            (member.Email is not null && string.Equals(member.Email, email, StringComparison.OrdinalIgnoreCase)) ||
            (member.GitHubLogin is not null && string.Equals(member.GitHubLogin, githubLogin, StringComparison.OrdinalIgnoreCase)));
    }

    public static ClassroomRosterMember[] Read(string json) => JsonSerializer.Deserialize<ClassroomRosterMember[]>(json)!;

    public static ClassroomRosterMember[] Parse(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv) || csv.Length > 100_000)
            throw new FormatException("Angiv en deltagerliste på højst 100.000 tegn.");
        using var parser = new TextFieldParser(new StringReader(csv.TrimStart('\uFEFF'))) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",", ";", "\t");
        var members = new HashSet<ClassroomRosterMember>();
        try
        {
            var first = parser.ReadFields() ?? [];
            var header = first.Select(cell => cell.Trim().ToLowerInvariant()).ToArray();
            var email = Array.FindIndex(header, h => h is "email" or "e-mail" or "mail");
            var github = Array.FindIndex(header, h => h is "github" or "github_login" or "github_username" or "username" or "login");
            var name = Array.FindIndex(header, h => h is "name" or "navn" or "display_name" or "fulde_navn");
            var hasHeader = email >= 0 || github >= 0 || name >= 0;
            if (!hasHeader) Add(first);
            while (!parser.EndOfData) Add(parser.ReadFields() ?? []);

            void Add(string[] cells)
            {
                var line = parser.LineNumber;
                if (hasHeader)
                {
                    members.Add(Member(At(email), At(github), At(name), line));
                    string? At(int index) => index >= 0 && index < cells.Length ? cells[index] : null;
                }
                else
                {
                    foreach (var value in cells.Where(v => !string.IsNullOrWhiteSpace(v)))
                    {
                        var isEmail = value.Trim().IndexOf('@') > 0;
                        members.Add(Member(isEmail ? value : null, isEmail ? null : value, null, line));
                    }
                }
                if (members.Count > 1000) throw new FormatException("En deltagerliste kan indeholde op til 1.000 deltagere.");
            }
        }
        catch (MalformedLineException ex)
        {
            throw new FormatException($"CSV-formatet er ugyldigt ved linje {ex.LineNumber}.");
        }
        if (members.Count == 0) throw new FormatException("Listen mangler deltagere med e-mail eller GitHub-brugernavn.");
        return members.ToArray();
    }

    private static ClassroomRosterMember Member(string? email, string? login, string? name, long nextLine)
    {
        email = Clean(email)?.ToLowerInvariant();
        login = Clean(login)?.TrimStart('@').ToLowerInvariant();
        name = Clean(name);
        if ((email is null && login is null) ||
            (email is not null && (email.Length > 254 || !MailAddress.TryCreate(email, out var address) || address.Address != email || !email.Contains('@'))) ||
            (login is not null && (login.Length is 0 or > 100 || !login.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))) ||
            (name is not null && (name.Length > 200 || name.Any(char.IsControl))))
        {
            var position = nextLine > 1 ? $" ved linje {nextLine - 1}" : " på sidste linje";
            throw new FormatException($"Kontrollér navn, e-mail og GitHub-brugernavn{position}.");
        }
        return new(email, login, name);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
