using CDC.Web.Features.ReportRegeneration;
using CDC.Web.Infrastructure;
using CDC.Web.Infrastructure.Reports;
using CDC.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDC.Web.Tests.Features.ReportRegeneration;

// Runs the job in the application's own container, so its registrations and settings are the ones a one-off task gets.
public class StoredReportRegenerationWiringTests
{
    [Fact]
    public async Task RunAsync_RegeneratesAStoredLegacyReport_WithTheApplicationsServices()
    {
        var versionId = Guid.NewGuid();
        var reportId = Guid.NewGuid();
        var store = new StoredReportRegenerationJobTests.FakeStoredReports();
        store.AddVersion(versionId, canCreateReports: true, (new() { Id = reportId, ReportName = "SummaryProfileGUID", HasPdfData = true }, StoredReportRegenerationJobTests.LegacyPdf, false));

        using var factory = new CdcWebTestFactory().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("StoredReportRegeneration:ActingUserId", Guid.NewGuid().ToString());
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IApiClient>();
                services.AddSingleton<IApiClient>(StoredReportRegenerationJobTests.SearchReturning(versionId));
                services.RemoveAll<IProfileReportsApiService>();
                services.AddSingleton<IProfileReportsApiService>(store);
                services.RemoveAll<IProfileReportGenerator>();
                services.AddSingleton<IProfileReportGenerator>(new StoredReportRegenerationJobTests.FakeGenerator());
            });
        });

        var exitCode = await StoredReportRegenerationRunner.RunAsync(factory.Services, StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(StoredReportRegenerationRunner.Succeeded, exitCode);
        Assert.Equal(StoredReportRegenerationJobTests.RegeneratedPdf, store.Pdf(versionId, reportId));
    }
}
