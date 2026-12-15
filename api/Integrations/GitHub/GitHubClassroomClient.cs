using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;

namespace Mercantec.Tech.Api.Integrations.GitHub;

public sealed partial class GitHubClassroomClient(HttpClient http, IDataProtectionProvider protection, IConfiguration? configuration = null)
{
    private static readonly JsonSerializerOptions GitHubJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private sealed record Account(long Id, string Login);
    private sealed record Membership(string State, string Role, Account Organization, Account User);
    private sealed record RepoPermissions(bool Admin);
    private sealed record Repository(long Id, string Name, string FullName, Account Owner, string? Description,
        bool? Private, bool IsTemplate, DateTimeOffset CreatedAt, string? Visibility, RepoPermissions? Permissions, string? DefaultBranch = null, string? NodeId = null);
    private sealed record Team(long Id, string Slug, string? Description);

    public async Task<ClassroomGitHubOrganization> BindOrganizationAsync(string organization, string token,
        long teacherGitHubId, Guid teacherSub, CancellationToken ct)
    {
        organization = Segment(organization.Trim());
        token = token.Trim();
        if (teacherSub == Guid.Empty || teacherGitHubId <= 0 || token.Length is 0 or > 1024 ||
            token.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            throw new ClassroomGitHubException(400, "Angiv din GitHub-konto og dit personlige adgangstoken.");

        var account = await VerifyMembershipAsync(organization, token, teacherGitHubId, ct);
        var protector = CredentialProtector(teacherSub, teacherGitHubId, account.Id);
        return new(account.Id, account.Login, teacherGitHubId, teacherSub, protector.Protect(token));
    }

    private IDataProtector CredentialProtector(Guid subject, long teacherId, long orgId) =>
        protection.CreateProtector("LUP.GitHubClassroom.PAT.v1", subject.ToString("N"), Number(teacherId), Number(orgId));

    private async Task<string> GetTokenAsync(ClassroomGitHubOrganization org, CancellationToken ct)
    {
        string token;
        if (org.TeacherSub == Guid.Empty)
        {
            if (!IsManagedCredential(org))
                throw new ClassroomGitHubException(409, "Genopret serverens forbindelse til Mercantec-GHC.");
            token = configuration!["ProjectGit:Token"]!.Trim();
        }
        else try { token = CredentialProtector(org.TeacherSub, org.TeacherGitHubId, org.OrganizationId).Unprotect(org.ProtectedToken); }
        catch (CryptographicException)
        {
            throw new ClassroomGitHubException(409, "GitHub-forbindelsen skal fornyes af underviseren.");
        }

        var account = await VerifyMembershipAsync(Segment(org.Login), token, org.TeacherGitHubId, ct);
        if (account.Id != org.OrganizationId)
            throw new ClassroomGitHubException(403, "GitHub-organisationen svarer ikke til den gemte forbindelse.");
        return token;
    }

    private async Task<Account> VerifyMembershipAsync(string organization, string token, long teacherId, CancellationToken ct)
    {
        var membership = await GetAsync<Membership>($"user/memberships/orgs/{organization}", token, ct);
        if (membership.User?.Id != teacherId || membership.Role is not ("admin" or "member") || membership.State != "active" ||
            membership.Organization is not { Id: > 0 } org || !Same(org.Login, organization))
            throw new ClassroomGitHubException(403, "Dit token skal tilhøre den tilknyttede GitHub-konto, og du skal være aktivt medlem af organisationen.");
        return org;
    }

    public async Task<IReadOnlyList<string>> ListTemplatesAsync(ClassroomGitHubOrganization org, CancellationToken ct, bool publicOnly = false)
    {
        var token = await GetTokenAsync(org, ct);
        var names = new List<string>();
        for (var page = 1; ; page++)
        {
            var path = $"orgs/{org.Login}/repos?type=all&sort=full_name&direction=asc&per_page=100&page={page}";
            using var response = await SendAsync(HttpMethod.Get, path, token, null, ct);
            var repositories = await ReadAsync<List<Repository>>(response, ct);
            names.AddRange(repositories.Where(r => r.Owner?.Id == org.OrganizationId && r.IsTemplate &&
                (!publicOnly || MatchesVisibility(r, true))).Select(r => r.FullName));
            if (!HasNext(response)) return names;
        }
    }

    public async Task ValidateTemplateAsync(ClassroomGitHubOrganization org, string fullName, CancellationToken ct, bool isPrivate = true)
    {
        var token = await GetTokenAsync(org, ct);
        await ReadTemplateAsync(org, fullName, token, isPrivate, ct);
    }

    private async Task<Repository> ReadTemplateAsync(ClassroomGitHubOrganization org, string fullName, string token, bool privateDestination, CancellationToken ct)
    {
        if (org.TeacherSub == Guid.Empty && !ManagedTemplates.Contains(fullName, StringComparer.OrdinalIgnoreCase))
            throw new ClassroomGitHubException(403, "Skabelonen er ikke tilgængelig via den fælles GitHub-forbindelse.");
        var path = RepositoryPath(fullName);
        var repo = await GetAsync<Repository>(path, token, ct);
        if (!Same(repo.FullName, fullName) || !repo.IsTemplate || repo.Owner is not { Id: > 0 } || repo.Private is null)
            throw new ClassroomGitHubException(400, "Vælg et GitHub-repository, der er markeret som skabelon.");
        if (!privateDestination && !MatchesVisibility(repo, true))
            throw new ClassroomGitHubException(400, "Kun offentlige skabeloner kan bruges til offentlige repoer. Vælg en offentlig skabelon eller et standardrepo.");
        if (repo.Private == true || Same(repo.Visibility, "internal"))
        {
            if (repo.Owner.Id != org.OrganizationId && repo.Permissions?.Admin != true)
                throw new ClassroomGitHubException(403, "Brug af en privat skabelon fra en anden organisation kræver administratoradgang til kilderepositoriet.");
        }
        return repo;
    }

    public async Task<ClassroomGitHubRepository> ProvisionRepositoryAsync(ClassroomGitHubOrganization org,
        string repositoryName, string? templateFullName, bool isPrivate, Guid provisionKey, long? expectedRepositoryId,
        CancellationToken ct)
    {
        repositoryName = Segment(repositoryName);
        if (provisionKey == Guid.Empty) throw new ArgumentException("Der mangler et workspace-id.", nameof(provisionKey));
        var token = await GetTokenAsync(org, ct);
        if (expectedRepositoryId is { } storedId)
        {
            var stored = await OwnedRepositoryAsync(org, storedId, token, ct);
            if (!MatchesVisibility(stored, !isPrivate))
            {
                // A manual change on GitHub must never trigger a visibility write or a new repo.
                var becamePrivate = !isPrivate && stored.Private == true;
                throw new ClassroomGitHubException(409, becamePrivate
                    ? "Repoet er nu privat på GitHub og er fjernet fra den offentlige projektoversigt. Synkronisér igen for at fortsætte privat."
                    : "Repoets synlighed på GitHub svarer ikke til indstillingerne i LUP.")
                { RepositoryBecamePrivate = becamePrivate };
            }
            return Result(stored);
        }

        var repoPath = RepositoryPath($"{org.Login}/{repositoryName}");
        var marker = MarkerProtector(org, "repository", repositoryName);
        var repo = await FindAsync<Repository>(repoPath, token, ct);
        if (repo is null)
        {
            var description = MakeMarker(marker, provisionKey);
            var path = $"orgs/{org.Login}/repos";
            object body = new { name = repositoryName, description, @private = isPrivate, auto_init = false };
            if (!string.IsNullOrWhiteSpace(templateFullName))
            {
                var template = await ReadTemplateAsync(org, templateFullName, token, isPrivate, ct);
                path = RepositoryPath(template.FullName) + "/generate";
                body = new { owner = org.Login, name = repositoryName, description, @private = isPrivate, include_all_branches = false };
            }
            repo = await CreateOrRecoverAsync<Repository>(path, body, repoPath, token, ct);
        }
        if (repo.Owner?.Id != org.OrganizationId || !Same(repo.Name, repositoryName) || !MatchesVisibility(repo, !isPrivate) ||
            !MatchesMarker(marker, repo.Description, provisionKey))
            throw new ClassroomGitHubException(409, "Der findes allerede et andet repository med det navn. Vælg et andet navn.");
        return Result(repo);
    }

    public async Task AddCollaboratorAsync(ClassroomGitHubOrganization org, long repositoryId, long studentGitHubId, CancellationToken ct)
    {
        var token = await GetTokenAsync(org, ct);
        var repo = await OwnedRepositoryAsync(org, repositoryId, token, ct);
        var user = await GitHubLoginAsync(studentGitHubId, token, ct);
        using var response = await SendAsync(HttpMethod.Put, $"{RepositoryPath(repo.FullName)}/collaborators/{user}",
            token, new { permission = "push" }, ct);
    }

    public async Task<long> EnsureTeamAsync(ClassroomGitHubOrganization org, string teamName, Guid workspaceId, CancellationToken ct)
    {
        var slug = Regex.Replace(Segment(teamName).ToLowerInvariant(), "[._-]+", "-").Trim('-');
        if (slug.Length == 0 || workspaceId == Guid.Empty) throw new ClassroomGitHubException(400, "Gruppen mangler et gyldigt navn.");
        var token = await GetTokenAsync(org, ct);
        var marker = MarkerProtector(org, "team", slug);
        var teamPath = $"orgs/{org.Login}/teams/{slug}";
        var existing = await FindAsync<Team>(teamPath, token, ct);
        var team = existing ?? await CreateOrRecoverAsync<Team>($"orgs/{org.Login}/teams",
            new { name = slug, description = MakeMarker(marker, workspaceId), privacy = "closed" }, teamPath, token, ct);
        if (team.Id <= 0 || !Same(team.Slug, slug) || !MatchesMarker(marker, team.Description, workspaceId))
            throw new ClassroomGitHubException(409, "GitHub-teamets navn er allerede i brug af en anden gruppe.");
        return team.Id;
    }

    public async Task GrantTeamAccessAsync(ClassroomGitHubOrganization org, long teamId, long repositoryId,
        long studentGitHubId, bool maintainer, CancellationToken ct)
    {
        var token = await GetTokenAsync(org, ct);
        var repo = await OwnedRepositoryAsync(org, repositoryId, token, ct);
        var teamPath = $"organizations/{Number(org.OrganizationId)}/team/{Number(teamId)}";
        var team = await GetAsync<Team>(teamPath, token, ct);
        if (team.Id != teamId || teamId <= 0) throw new ClassroomGitHubException(409, "GitHub-teamet kunne ikke bekræftes.");
        var user = await GitHubLoginAsync(studentGitHubId, token, ct);
        using var repoAccess = await SendAsync(HttpMethod.Put, $"{teamPath}/{RepositoryPath(repo.FullName)}", token, new { permission = "push" }, ct);
        using var membership = await SendAsync(HttpMethod.Put, $"{teamPath}/memberships/{user}", token, new { role = maintainer ? "maintainer" : "member" }, ct);
    }

    private async Task<string> GitHubLoginAsync(long id, string token, CancellationToken ct)
    {
        var user = await GetAsync<Account>($"user/{Number(id)}", token, ct);
        if (user.Id != id || id <= 0) throw new ClassroomGitHubException(409, "Elevens GitHub-konto kunne ikke bekræftes.");
        return Segment(user.Login);
    }

    public async Task<string> GetLoginAsync(ClassroomGitHubOrganization org, long githubId, CancellationToken ct)
    {
        var token = await GetTokenAsync(org, ct);
        return await GitHubLoginAsync(githubId, token, ct);
    }

    private async Task<Repository> OwnedRepositoryAsync(ClassroomGitHubOrganization org, long id, string token, CancellationToken ct)
    {
        var repo = await GetAsync<Repository>($"repositories/{Number(id)}", token, ct);
        if (repo.Id != id || id <= 0 || repo.Owner?.Id != org.OrganizationId || !Same(repo.Owner.Login, org.Login))
            throw new ClassroomGitHubException(409, "Det tilknyttede repository tilhører ikke længere klasseværelsets organisation.");
        return repo;
    }

    private static bool MatchesVisibility(Repository repo, bool isPublic) =>
        repo.Private == !isPublic && (repo.Visibility == null || Same(repo.Visibility, isPublic ? "public" : "private"));

    private static ClassroomGitHubRepository Result(Repository repo)
    {
        RepositoryPath(repo.FullName);
        return new(repo.Id, repo.FullName, $"https://github.com/{repo.FullName}");
    }

    private IDataProtector MarkerProtector(ClassroomGitHubOrganization org, string kind, string name) =>
        protection.CreateProtector("LUP.GitHubClassroom.Workspace.v1", Number(org.OrganizationId), kind, name.ToLowerInvariant());

    private const string MarkerPrefix = "LUP · ";
    private static string MakeMarker(IDataProtector protector, Guid id) => MarkerPrefix + protector.Protect(id.ToString("N"));

    private static bool MatchesMarker(IDataProtector protector, string? description, Guid expected)
    {
        if (description?.StartsWith(MarkerPrefix, StringComparison.Ordinal) != true) return false;
        try { return protector.Unprotect(description[MarkerPrefix.Length..]) == expected.ToString("N"); }
        catch (CryptographicException) { return false; }
    }

    private async Task<T> CreateOrRecoverAsync<T>(string path, object body, string lookup, string token, CancellationToken ct) where T : class
    {
        using var response = await SendAsync(HttpMethod.Post, path, token, body, ct, allow: HttpStatusCode.UnprocessableEntity);
        if (response.IsSuccessStatusCode) return await ReadAsync<T>(response, ct);
        return await FindAsync<T>(lookup, token, ct) ?? throw Failure(response);
    }

    private async Task<T?> FindAsync<T>(string path, string token, CancellationToken ct) where T : class
    {
        using var response = await SendAsync(HttpMethod.Get, path, token, null, ct, allow: HttpStatusCode.NotFound);
        return response.StatusCode == HttpStatusCode.NotFound ? null : await ReadAsync<T>(response, ct);
    }

    private async Task<T> GetAsync<T>(string path, string? token, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Get, path, token, null, ct);
        return await ReadAsync<T>(response, ct);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        try { return await response.Content.ReadFromJsonAsync<T>(GitHubJson, ct) ?? throw new JsonException(); }
        catch (JsonException) { throw new ClassroomGitHubException(502, "GitHub returnerede et uventet svar."); }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? token, object? body,
        CancellationToken ct, HttpStatusCode? allow = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        HttpResponseMessage response;
        try { response = await http.SendAsync(request, ct); }
        catch (HttpRequestException) { throw new ClassroomGitHubException(503, "Der kunne ikke oprettes forbindelse til GitHub. Prøv igen."); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { throw new ClassroomGitHubException(503, "GitHub svarede ikke i tide. Prøv igen."); }
        if (response.IsSuccessStatusCode || response.StatusCode == allow) return response;
        using (response) throw Failure(response);
    }

    private static ClassroomGitHubException Failure(HttpResponseMessage response) => response.StatusCode switch
    {
        HttpStatusCode.Unauthorized => new(403, "GitHub afviste underviserens token. Forny forbindelsen til organisationen."),
        HttpStatusCode.Forbidden when response.Headers.RetryAfter != null ||
            response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) && remaining.Contains("0")
            => new(429, "GitHubs grænse for forespørgsler er nået. Prøv igen senere."),
        HttpStatusCode.Forbidden => new(403, "GitHub gav ikke adgang. Kontrollér tokenets rettigheder og organisationens adgangspolitik."),
        HttpStatusCode.NotFound => new(404, "GitHub kunne ikke finde ressourcen med den angivne adgang."),
        HttpStatusCode.UnprocessableEntity or HttpStatusCode.Conflict => new(409, "GitHub kunne ikke gennemføre handlingen. Kontrollér navn og rettigheder."),
        HttpStatusCode.TooManyRequests => new(429, "GitHub modtog for mange forespørgsler. Prøv igen senere."),
        _ => new(502, "GitHub kunne ikke gennemføre handlingen. Prøv igen.")
    };

    private static bool HasNext(HttpResponseMessage response) => response.Headers.TryGetValues("Link", out var links)
        && links.Any(link => link.Contains("rel=\"next\"", StringComparison.OrdinalIgnoreCase));
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    private static string Segment(string? value) => value is { Length: > 0 and <= 100 } && value is not "." and not ".."
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_') ? value :
        throw new ClassroomGitHubException(400, "Navnet er ikke et gyldigt GitHub-navn.");
    private static string RepositoryPath(string fullName)
    {
        var parts = fullName.Split('/');
        return parts.Length == 2 ? $"repos/{Segment(parts[0])}/{Segment(parts[1])}" :
            throw new ClassroomGitHubException(400, "Angiv repository som ejer/navn.");
    }
}
