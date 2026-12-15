using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mercantec.Tech.Contracts;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient
{
    private sealed record OrgSettings(long Id, bool? MembersCanCreatePublicRepositories, bool? MembersCanCreateRepositories);
    private sealed record Entry(string Name, string Type);
    private sealed record TeamMembership(string State);

    public async Task ValidateDestinationAsync(ClassroomGitHubOrganization org, CancellationToken ct)
    {
        var token = await GetTokenAsync(org, ct);
        var member = await GetAsync<Membership>($"user/memberships/orgs/{org.Login}", token, ct);
        if (member.Role == "admin") return;
        var settings = await GetAsync<OrgSettings>($"orgs/{org.Login}", token, ct);
        if (settings.Id != org.OrganizationId || !(settings.MembersCanCreatePublicRepositories ?? settings.MembersCanCreateRepositories ?? false))
            throw new ClassroomGitHubException(403, "GitHub kunne ikke bekræfte din ret til at oprette offentlige repoer i organisationen.");
    }

    public async Task<ProjectGitTemplate> DescribeTemplateAsync(ClassroomGitHubOrganization org, string fullName, CancellationToken ct)
    {
        var token = await GetTokenAsync(org, ct);
        var repo = await ReadTemplateAsync(org, fullName, token, false, ct);
        var files = await GetAsync<Entry[]>(RepositoryPath(repo.FullName) + "/contents", token, ct);
        if (files.Length == 0) throw new ClassroomGitHubException(400, "Skabelonen er tom.");
        return new(repo.FullName, repo.Description, files.Take(20).Select(x => x.Name + (x.Type == "dir" ? "/" : "")).ToArray());
    }

    public async Task<ProjectGitTemplate> CreateTemplateAsync(ClassroomGitHubOrganization org, CreateProjectTemplate input, CancellationToken ct)
    {
        var name = Segment(input.Name?.Trim());
        if (input.Description is { Length: > 300 } || input.Files is null or { Length: > 20 } || string.IsNullOrWhiteSpace(input.Readme))
            throw new ClassroomGitHubException(400, "Skriv en README og vælg højst 20 startfiler og en beskrivelse på højst 300 tegn.");
        ProjectStartFile[] files = [new("README.md", input.Readme), .. input.Files];
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var size = 0;
        foreach (var file in files)
        {
            if (file is null || string.IsNullOrWhiteSpace(file.Path) || file.Path.Length > 240 || file.Content is null ||
                !paths.Add(file.Path) || file.Path.Split('/').Any(s => s.Length is 0 or > 100 || s is "." or ".." ||
                    s.StartsWith('.') && s != ".gitignore" || s.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.'))) ||
                Regex.IsMatch(file.Path, @"(?i)(^|/)(id_rsa|credentials|secrets)(\.|$)|\.(key|pem|p12|pfx)$"))
                throw new ClassroomGitHubException(400, "Angiv forskellige, gyldige stier uden skjulte filer, nøgler eller ekstra README.md.");
            size += Encoding.UTF8.GetByteCount(file.Content);
            if (size > 256 * 1024 || file.Content.Contains('\0') ||
                Regex.IsMatch(file.Content, @"-----BEGIN [\w ]*PRIVATE KEY-----|github_pat_|gh[pousr]_[A-Za-z0-9]{20,}|AKIA[A-Z0-9]{16}"))
                throw new ClassroomGitHubException(400, "Brug højst 256 KB ren tekst uden adgangsnøgler.");
        }

        // Older clients offered a private template. Require the new public creation form.
        if (!input.PublishPublicly)
            throw new ClassroomGitHubException(409, "Genindlæs siden, og bekræft, at skabelonen skal være offentlig.");
        await ValidateDestinationAsync(org, ct);
        // The signed ownership marker allows safe retries after a partial upload. Never overwrite another template.
        var key = new Guid(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)).AsSpan(0, 16));
        var repository = await ProvisionRepositoryAsync(org, name, null, false, key, null, ct);
        var token = await GetTokenAsync(org, ct);
        var path = RepositoryPath(repository.FullName);
        foreach (var file in files)
        {
            var target = path + "/contents/" + file.Path;
            var existing = await FindAsync<ContentFile>(target, token, ct);
            if (existing != null)
            {
                if (Decode(existing) == file.Content) continue;
                throw new ClassroomGitHubException(409, "En startfil er ændret på GitHub. Den er ikke overskrevet.");
            }
            using var upload = await SendAsync(HttpMethod.Put, target, token, new
            {
                message = $"LUP · Tilføj {file.Path}", content = Convert.ToBase64String(Encoding.UTF8.GetBytes(file.Content))
            }, ct);
        }
        using var publish = await SendAsync(HttpMethod.Patch, path, token, new { is_template = true, description = input.Description ?? "" }, ct);
        return await DescribeTemplateAsync(org, repository.FullName, ct);
    }

    public async Task RevokeProjectGrantAsync(ClassroomGitHubOrganization org, long teamId, long account, CancellationToken ct)
    {
        var token = await GetTokenAsync(org, ct);
        var teamPath = $"organizations/{Number(org.OrganizationId)}/team/{Number(teamId)}";
        var team = await GetAsync<Team>(teamPath, token, ct);
        if (team.Id != teamId || teamId <= 0)
            throw new ClassroomGitHubException(409, "GitHub-teamet kunne ikke bekræftes. Adgangen kontrolleres igen.");
        var login = await GitHubLoginAsync(account, token, ct);
        var path = $"{teamPath}/memberships/{login}";
        using var result = await SendAsync(HttpMethod.Delete, path, token, null, ct, HttpStatusCode.NotFound);
    }

    public async Task<bool> TeamAccessActiveAsync(ClassroomGitHubOrganization org, long teamId, long account, CancellationToken ct)
    {
        var token = await GetTokenAsync(org, ct);
        var login = await GitHubLoginAsync(account, token, ct);
        var path = $"organizations/{Number(org.OrganizationId)}/team/{Number(teamId)}/memberships/{login}";
        return (await FindAsync<TeamMembership>(path, token, ct))?.State == "active";
    }
}
