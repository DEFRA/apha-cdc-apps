using CDC.Web.Models;

namespace CDC.Web.Tests.Models;

public class SortAnnouncementTests
{
    [Theory]
    [InlineData("ascending", "Sorted ascending, activate to sort descending")]
    [InlineData("descending", "Sorted descending, activate to sort ascending")]
    [InlineData("none", "Sortable, activate to sort ascending")]
    [InlineData(null, "Sortable, activate to sort ascending")]
    public void For_DescribesTheCurrentSortAndTheLinkAction(string? ariaSort, string expected)
    {
        Assert.Equal(expected, SortAnnouncement.For(ariaSort));
    }
}
