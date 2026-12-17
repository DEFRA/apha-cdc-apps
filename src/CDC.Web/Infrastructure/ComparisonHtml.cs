using System.Net;
using System.Text;
using CDC.Web.Models;
using Microsoft.AspNetCore.Html;

namespace CDC.Web.Infrastructure;

/// <summary>Renders comparison segments as HTML with every text run encoded.</summary>
public static class ComparisonHtml
{
    /// <summary>Marks removed text with a strike-through and added text bold and underlined, and says so in
    /// words as well - "[Removed: ...]" and "[Added: ...]" - so the change does not rely on colour or
    /// appearance, which assistive technology and a reader who cannot see them would miss.</summary>
    public static IHtmlContent Render(IReadOnlyList<ComparisonSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);

        var html = new StringBuilder();

        foreach (var segment in segments)
        {
            html.Append(segment.Change switch
            {
                ComparisonChange.Removed => Mark("removed", "Removed", segment.Text),
                ComparisonChange.Added => Mark("added", "Added", segment.Text),
                _ => WebUtility.HtmlEncode(segment.Text)
            });
        }

        return new HtmlString(html.ToString());
    }

    // The whitespace around a run stays outside the marker, so "[Removed: old] text" reads naturally.
    private static string Mark(string cssClass, string label, string text)
    {
        var core = text.Trim();

        if (core.Length == 0)
        {
            return WebUtility.HtmlEncode(text);
        }

        var leading = text[..(text.Length - text.TrimStart().Length)];
        var trailing = text[text.TrimEnd().Length..];

        return $"{WebUtility.HtmlEncode(leading)}<span class=\"{cssClass}\">[{label}: {WebUtility.HtmlEncode(core)}]</span>{WebUtility.HtmlEncode(trailing)}";
    }
}
