using Ganss.Xss;

namespace CDC.Web.Infrastructure;

/// <summary>
/// Sanitises stored rich text (Long Text answers and reference notes) at the point it is written to a page unescaped. It is applied on display, not on
/// save, because the stored text may have been migrated from the legacy site or written through the API, and a user can never be trusted to have
/// posted only what the editor produces.
/// </summary>
public static class StoredRichTextHtml
{
    // The same markup ReportRichText allows when this text is printed, so what a page shows matches what the PDF shows.
    private static readonly string[] AllowedTags =
    [
        "a", "b", "br", "em", "i", "li", "ol", "p", "strong", "sub", "sup", "u", "ul",
        "table", "thead", "tbody", "tr", "td", "th", "h1", "h2", "h3", "h4", "h5", "h6", "span"
    ];

    // "target" is kept because the editor's link dialog can open a link in a new window.
    private static readonly string[] AllowedAttributes = ["href", "title", "target", "colspan", "rowspan"];
    private static readonly string[] AllowedSchemes = ["http", "https", "mailto"];

    /// <summary>Removes any markup that is not basic text formatting, a table or a safe link.</summary>
    /// <param name="html">The stored text; plain text and HTML are both accepted.</param>
    /// <returns>HTML safe to write to a page unescaped, or an empty string when <paramref name="html"/> is blank.</returns>
    public static string Sanitize(string? html) =>
        string.IsNullOrWhiteSpace(html) ? string.Empty : CreateSanitizer().Sanitize(html);

    private static HtmlSanitizer CreateSanitizer()
    {
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedTags.Clear();
        sanitizer.AllowedAttributes.Clear();
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedCssProperties.Clear();

        foreach (var tag in AllowedTags)
        {
            sanitizer.AllowedTags.Add(tag);
        }

        foreach (var attribute in AllowedAttributes)
        {
            sanitizer.AllowedAttributes.Add(attribute);
        }

        foreach (var scheme in AllowedSchemes)
        {
            sanitizer.AllowedSchemes.Add(scheme);
        }

        return sanitizer;
    }
}
