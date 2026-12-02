using CDC.Web.Infrastructure;

namespace CDC.Web.Tests.Infrastructure;

public class StoredRichTextHtmlTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sanitize_ReturnsEmpty_ForBlankInput(string? html) =>
        Assert.Equal(string.Empty, StoredRichTextHtml.Sanitize(html));

    [Theory]
    [InlineData("<p>Serological evidence <em>only</em>.</p>")]
    [InlineData("<p>About <em>1,000</em> animals.</p>")]
    [InlineData("<ul><li>One</li><li>Two</li></ul>")]
    [InlineData("<a href=\"https://example.com/\" target=\"_blank\" title=\"t\">link</a>")]
    [InlineData("<table><tbody><tr><td colspan=\"2\">legacy</td></tr></tbody></table>")]
    public void Sanitize_KeepsTheMarkupTheEditorAndLegacyContentUse(string html) =>
        Assert.Equal(html, StoredRichTextHtml.Sanitize(html));

    [Fact]
    public void Sanitize_KeepsPlainText() =>
        Assert.Equal("Animal Health Act 1981.", StoredRichTextHtml.Sanitize("Animal Health Act 1981."));

    [Theory]
    [InlineData("<script>alert(1)</script>ok", "script")]
    [InlineData("<img src=x onerror=alert(1)>", "onerror")]
    [InlineData("<img src=\"https://example.com/x.png\">", "<img")]
    [InlineData("<a href=\"javascript:alert(1)\">x</a>", "javascript")]
    [InlineData("<p style=\"color:red\" onclick=\"x()\">x</p>", "onclick")]
    [InlineData("<p style=\"color:red\">x</p>", "style")]
    [InlineData("<iframe src=\"https://example.com\"></iframe>", "iframe")]
    [InlineData("<form action=\"https://example.com\"><input name=\"a\"></form>", "<form")]
    public void Sanitize_RemovesDangerousMarkup(string html, string forbidden) =>
        Assert.DoesNotContain(forbidden, StoredRichTextHtml.Sanitize(html), StringComparison.OrdinalIgnoreCase);
}
