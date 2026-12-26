using CDC.Web.Features.ReportRegeneration;
using Microsoft.Extensions.Configuration;

namespace CDC.Web.Tests.Features.ReportRegeneration;

public class StoredReportRegenerationOptionsTests
{
    [Theory]
    [InlineData(null, StoredReportRegenerationMode.Off)]
    [InlineData("", StoredReportRegenerationMode.Off)]
    [InlineData(" ", StoredReportRegenerationMode.Off)]
    [InlineData("Off", StoredReportRegenerationMode.Off)]
    [InlineData("dryrun", StoredReportRegenerationMode.DryRun)]
    [InlineData("Regenerate", StoredReportRegenerationMode.Regenerate)]
    public void ModeIn_ReadsTheMode_OffWhenNotSet(string? value, StoredReportRegenerationMode expected)
    {
        Assert.Equal(expected, StoredReportRegenerationOptions.ModeIn(Configuration(value)));
    }

    [Theory]
    [InlineData("Regenrate")]
    [InlineData("7")]
    public void ModeIn_Throws_ForAValueThatIsNotAMode_SoAMistypedRunDoesNotServeRequests(string value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => StoredReportRegenerationOptions.ModeIn(Configuration(value)));

        Assert.Contains("StoredReportRegeneration:Mode", exception.Message);
    }

    [Fact]
    public void StoredReportOrigin_TellsAChromiumPdfFromALegacyOne()
    {
        Assert.True(StoredReportOrigin.IsGeneratedByThisApplication(StoredReportRegenerationJobTests.CurrentPdf));
        Assert.False(StoredReportOrigin.IsGeneratedByThisApplication(StoredReportRegenerationJobTests.LegacyPdf));
        Assert.False(StoredReportOrigin.IsGeneratedByThisApplication([]));
    }

    private static IConfiguration Configuration(string? mode) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["StoredReportRegeneration:Mode"] = mode })
            .Build();
}
