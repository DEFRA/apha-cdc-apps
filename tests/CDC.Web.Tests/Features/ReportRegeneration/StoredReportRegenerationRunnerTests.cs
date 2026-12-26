using CDC.Web.Features.Account;
using CDC.Web.Features.ReportRegeneration;
using CDC.Web.Infrastructure;
using CDC.Web.Infrastructure.Reports;
using CDC.Web.Models;
using CDC.Web.Tests.Integration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CDC.Web.Tests.Features.ReportRegeneration;

public class StoredReportRegenerationRunnerTests
{
    private static readonly Guid ActingUserId = Guid.NewGuid();
    private static readonly Guid VersionId = Guid.NewGuid();
    private static readonly Guid ReportId = Guid.NewGuid();

    [Fact]
    public async Task RunAsync_RegeneratesTheReports_AsTheActingUser_AndSucceeds()
    {
        var store = StoreWithOneLegacyReport();
        var generator = new ActingUserRecordingGenerator();
        using var services = Services(store, generator, StoredReportRegenerationJobTests.SearchReturning(VersionId), ActingUserId);

        var exitCode = await StoredReportRegenerationRunner.RunAsync(services, StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(StoredReportRegenerationRunner.Succeeded, exitCode);
        Assert.Equal(ActingUserId.ToString(), generator.ActingUser);
        Assert.Equal(StoredReportRegenerationJobTests.RegeneratedPdf, store.Pdf(VersionId, ReportId));
        Assert.Null(services.GetRequiredService<IHttpContextAccessor>().HttpContext);
    }

    [Fact]
    public async Task RunAsync_Fails_WhenAReportFails()
    {
        var store = new StoredReportRegenerationJobTests.FakeStoredReports { SaveOutcome = ProfileReportsOutcome.Error };
        store.AddVersion(VersionId, canCreateReports: true, (new() { Id = ReportId, ReportName = "SummaryProfileGUID", HasPdfData = true }, StoredReportRegenerationJobTests.LegacyPdf, false));
        using var services = Services(store, new ActingUserRecordingGenerator(), StoredReportRegenerationJobTests.SearchReturning(VersionId), ActingUserId);

        var exitCode = await StoredReportRegenerationRunner.RunAsync(services, StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(StoredReportRegenerationRunner.Failed, exitCode);
    }

    [Fact]
    public async Task RunAsync_Fails_WhenTheProfilesCannotBeListed()
    {
        var search = new FakeApiClient(searchFailure: new HttpRequestException("CDC.Api is not reachable."));
        using var services = Services(StoreWithOneLegacyReport(), new ActingUserRecordingGenerator(), search, ActingUserId);

        var exitCode = await StoredReportRegenerationRunner.RunAsync(services, StoredReportRegenerationMode.DryRun, CancellationToken.None);

        Assert.Equal(StoredReportRegenerationRunner.Failed, exitCode);
    }

    [Fact]
    public async Task RunAsync_DoesNothing_WithoutAnActingUser()
    {
        var store = StoreWithOneLegacyReport();
        var generator = new ActingUserRecordingGenerator();
        using var services = Services(store, generator, StoredReportRegenerationJobTests.SearchReturning(VersionId), actingUserId: null);

        var exitCode = await StoredReportRegenerationRunner.RunAsync(services, StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(StoredReportRegenerationRunner.NotConfigured, exitCode);
        Assert.Null(generator.ActingUser);
        Assert.Empty(store.Saves);
    }

    private static StoredReportRegenerationJobTests.FakeStoredReports StoreWithOneLegacyReport()
    {
        var store = new StoredReportRegenerationJobTests.FakeStoredReports();
        store.AddVersion(VersionId, canCreateReports: true, (new() { Id = ReportId, ReportName = "SummaryProfileGUID", HasPdfData = true }, StoredReportRegenerationJobTests.LegacyPdf, false));

        return store;
    }

    private static ServiceProvider Services(IProfileReportsApiService store, IProfileReportGenerator generator, IApiClient search, Guid? actingUserId)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                [$"{StoredReportRegenerationOptions.SectionName}:{nameof(StoredReportRegenerationOptions.ActingUserId)}"] = actingUserId?.ToString()
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.Configure<StoredReportRegenerationOptions>(configuration.GetSection(StoredReportRegenerationOptions.SectionName));
        services.AddSingleton(store);
        services.AddSingleton(generator);
        services.AddSingleton(search);
        services.AddScoped<StoredReportRegenerationJob>();

        return services.BuildServiceProvider();
    }

    /// <summary>Records which user the run stood in as when the report was generated, as the report views and CDC.Api clients see it.</summary>
    private sealed class ActingUserRecordingGenerator : IProfileReportGenerator
    {
        private readonly StoredReportRegenerationJobTests.FakeGenerator inner = new();

        public string? ActingUser { get; private set; }

        public bool CanGenerate(string reportName) => inner.CanGenerate(reportName);

        public Task<byte[]> GenerateAsync(string reportName, Guid profileVersionId, CancellationToken cancellationToken)
        {
            // HttpContextAccessor holds the request in a static AsyncLocal, so a new one sees what the run stood in.
            ActingUser = new HttpContextAccessor().HttpContext?.User.FindFirst(ExternalUserClaimTypes.InternalUserId)?.Value;

            return inner.GenerateAsync(reportName, profileVersionId, cancellationToken);
        }
    }
}
