using System.Net;
using System.Text.RegularExpressions;

namespace CDC.Api.Application;

/// <summary>
/// Profile titles are stored as HTML (<c>&lt;p&gt;Aujeszky's Disease&lt;/p&gt;</c>, <c>&lt;p&gt;African&amp;nbsp;Swine Fever&lt;/p&gt;</c>), by the
/// legacy editor, and the page's own editor writes them without the wrapping paragraph. Two titles that read the same therefore differ as
/// stored, so anything that compares or searches titles has to compare what a reader sees: markup removed, entities decoded and whitespace
/// collapsed.
/// </summary>
internal static partial class ProfileTitleText
{
    /// <summary>Reduces a stored title or typed text to the text a reader sees.</summary>
    /// <param name="text">The title or search text, possibly HTML.</param>
    /// <returns>The visible text, with tags removed, entities decoded and runs of whitespace (including non-breaking spaces) as one space.</returns>
    public static string ToVisibleText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        // Line breaks and paragraph ends separate words; every other tag (em, i, sub...) sits inside one, so it is removed without a gap.
        var spaced = WordBreakTagRegex().Replace(text, " ");
        var withoutTags = AnyTagRegex().Replace(spaced, string.Empty);

        return WhitespaceRegex().Replace(WebUtility.HtmlDecode(withoutTags), " ").Trim();
    }

    /// <summary>Gets whether two titles read the same, ignoring markup, entities, spacing and case.</summary>
    /// <param name="first">One title.</param>
    /// <param name="second">The other.</param>
    /// <returns><see langword="true"/> when they have the same visible text, which is not empty.</returns>
    public static bool AreSame(string? first, string? second)
    {
        var visible = ToVisibleText(first);

        return visible.Length > 0 && string.Equals(visible, ToVisibleText(second), StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"<br\s*/?>|</p\s*>", RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 2000)]
    private static partial Regex WordBreakTagRegex();

    [GeneratedRegex("<[^>]*>", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex AnyTagRegex();

    // \s covers the non-breaking space that &nbsp; decodes to.
    [GeneratedRegex(@"\s+", RegexOptions.None, matchTimeoutMilliseconds: 2000)]
    private static partial Regex WhitespaceRegex();
}
