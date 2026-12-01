using System.Text.RegularExpressions;

namespace CDC.Web.Tests.Infrastructure;

// The Content-Security-Policy refuses inline event handlers (script-src has no 'unsafe-inline'), so a control that relies on one
// silently does nothing. Pages declare the behaviour with data attributes instead (see wwwroot/js/form-behaviours.js).
public class InlineEventHandlerGuardTests
{
    private static readonly Regex InlineHandler = new(
        @"<[a-z][^>]*\son[a-z]+\s*=\s*[""']",
        RegexOptions.IgnoreCase | RegexOptions.Singleline,
        TimeSpan.FromSeconds(5));

    [Fact]
    public void NoViewUsesAnInlineEventHandler()
    {
        var webRoot = FindWebProject();

        var offenders = Directory.EnumerateFiles(webRoot, "*.cshtml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}wwwroot{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => InlineHandler.IsMatch(File.ReadAllText(path)))
            .Select(path => Path.GetRelativePath(webRoot, path))
            .ToList();

        Assert.True(offenders.Count == 0, $"Inline event handlers are blocked by the Content-Security-Policy: {string.Join(", ", offenders)}");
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
