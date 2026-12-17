using System.Text;

namespace Mercantec.Tech.Contracts;

// Teacher trials and submitted attempts must use identical rules for short and multiple answers.
public static class KnowledgeCheckScoring
{
    private static readonly char[] UnsafeLinkCharacters = ['\\', '\r', '\n', '\t'];

    public static bool IsReady(KnowledgeCheckQuestion question)
    {
        if (question.Prompt.Length == 0) return false;
        if (question.Kind == "short") return question.ManualGrading || question.AcceptedAnswers.Length > 0;
        return question.Options.Length >= 2 && question.Options.All(option => option.Length > 0)
            && question.Options.Distinct(StringComparer.OrdinalIgnoreCase).Count() == question.Options.Length
            && (question.Kind == "multiple" ? question.CorrectOptions.Length >= 2 : question.CorrectOptions.Length == 1);
    }

    public static bool? IsCorrect(KnowledgeCheckQuestion question, KnowledgeCheckAnswer answer) =>
        question.Kind switch
        {
            "short" when question.ManualGrading => null,
            "short" => question.AcceptedAnswers.Any(value => NormalizeText(value)
                .Equals(NormalizeText(answer.Text!), StringComparison.OrdinalIgnoreCase)),
            _ => question.CorrectOptions.SequenceEqual(answer.SelectedOptions)
        };

    private static string NormalizeText(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Normalize(NormalizationForm.FormC);

    public static bool IsSafeLink(string url) => url.Length == 0 || url.Length <= 1500
        && !url.Any(char.IsControl) && url.IndexOfAny(UnsafeLinkCharacters) < 0
        && (url[0] == '/' && !url.StartsWith("//", StringComparison.Ordinal)
            || Uri.TryCreate(url, UriKind.Absolute, out var parsed) && parsed.Scheme == Uri.UriSchemeHttps
                && parsed.Host.Length > 0 && parsed.UserInfo.Length == 0);
}
