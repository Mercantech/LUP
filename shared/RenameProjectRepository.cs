namespace Mercantec.Tech.Contracts;

public sealed record RenameProjectRepository(string Name, string ExpectedFullName)
{
    public const string Hint = "Brug 1–100 bogstaver (a–z, A–Z), tal, punktummer, bindestreger eller understregninger. Start med et bogstav eller tal, og undgå punktum eller .git til sidst.";

    public static bool IsValid(string? name) =>
        name is { Length: > 0 and <= 100 } && char.IsAsciiLetterOrDigit(name[0]) &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.') &&
        !name.EndsWith('.') && !name.EndsWith(".git", StringComparison.OrdinalIgnoreCase) &&
        !name.Equals(ProjectGitDefaults.Organization + ".github.io", StringComparison.OrdinalIgnoreCase);
}
