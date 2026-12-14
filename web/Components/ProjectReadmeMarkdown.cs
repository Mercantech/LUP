using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.AspNetCore.Components;

namespace Mercantec.Tech.Web.Components;

public static class ProjectReadmeMarkdown
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().DisableHtml().Build();

    public static MarkupString Render(string? text)
    {
        var document = Markdown.Parse(text ?? "", Pipeline);
        // README comes from other students or Git. Do not fetch embedded resources or execute raw HTML.
        foreach (var link in document.Descendants<LinkInline>().ToArray())
        {
            if (link.IsImage || !Uri.TryCreate(link.Url, UriKind.Absolute, out var url) ||
                url.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(url.UserInfo))
                link.ReplaceBy(new LiteralInline(link.IsImage ? "[Billede]" : "[Link udeladt]"));
        }
        foreach (var link in document.Descendants<AutolinkInline>().ToArray())
            if (!Uri.TryCreate(link.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
                link.ReplaceBy(new LiteralInline(link.Url));
        return new MarkupString(document.ToHtml(Pipeline));
    }
}
