using System.Text.RegularExpressions;

namespace CDC.Web.Tests.Infrastructure;

// The legacy "Items per page" dropdown is only as wide as its numbers. Without app-page-size-select a select takes the GOV.UK
// minimum width (and 12rem inside the results toolbars), so every page-size select must carry the class (see wwwroot/css/site.css).
public class PageSizeSelectGuardTests
{
    private static readonly Regex PageSizeSelect = new(
        @"<select\b[^>]*\bid\s*=\s*""[A-Za-z]*PageSize""[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline,
        TimeSpan.FromSeconds(5));

    [Fact]
    public void EveryPageSizeSelectUsesTheCompactClass()
    {
        var webRoot = FindWebProject();

        var offenders = Directory.EnumerateFiles(webRoot, "*.cshtml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => PageSizeSelect.Matches(File.ReadAllText(path))
                .Any(match => !match.Value.Contains("app-page-size-select", StringComparison.Ordinal)))
            .Select(path => Path.GetRelativePath(webRoot, path))
            .ToList();

        Assert.True(offenders.Count == 0, $"Page-size selects without the app-page-size-select class: {string.Join(", ", offenders)}");
    }

    private static string FindWebProject()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "src", "CDC.Web");

            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("src/CDC.Web was not found above the test output directory.");
    }
}
