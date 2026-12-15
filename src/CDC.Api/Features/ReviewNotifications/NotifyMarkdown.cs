using System.Net;
using System.Text.RegularExpressions;

namespace CDC.Api.Features.ReviewNotifications;

/// <summary>Text helpers shared by the emails composed for GOV.UK Notify.</summary>
internal static partial class NotifyMarkdown
{
    /// <summary>Returns whether <paramref name="value"/> is an absolute http or https URL.</summary>
    /// <param name="value">The configured URL.</param>
    /// <param name="uri">The parsed URL when valid.</param>
    internal static bool TryGetWebUri(string value, out Uri uri) =>
        Uri.TryCreate(value, UriKind.Absolute, out uri!) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    // Titles and section names may contain rich-text bullet characters. Strip those leading literal
    // bullets so Notify adds exactly one bullet for each review instead of rendering "bullet • text".
    internal static string Clean(string value)
    {
        var cleaned = WebUtility.HtmlDecode(WebUtility.HtmlDecode(HtmlTag().Replace(value ?? string.Empty, string.Empty)))
            .Replace("\r", " ").Replace("\n", " ")
            .Replace("&bull;", "•", StringComparison.OrdinalIgnoreCase)
            .Replace("&#8226;", "•", StringComparison.OrdinalIgnoreCase)
            .Replace("&#x2022;", "•", StringComparison.OrdinalIgnoreCase)
            .Replace("<", string.Empty).Replace(">", string.Empty)
            .Replace("[", string.Empty).Replace("]", string.Empty)
            .Replace("*", string.Empty).Replace("`", string.Empty)
            .Trim();

        while (cleaned.Length > 0)
        {
            cleaned = cleaned.TrimStart();

            if (cleaned.Length == 0)
            {
                break;
            }

            var marker = cleaned[0];
            if (marker is '•' or '●' or '○' or '◦' or '▪' or '▫' or '■' or '□' or
                '‣' or '∙' or '·' or '\u2043' or '\u2055' or '\uf0b7' or
                '-' or '–' or '—')
            {
                cleaned = cleaned[1..].TrimStart();
                continue;
            }

            break;
        }

        return cleaned;
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex HtmlTag();
}
