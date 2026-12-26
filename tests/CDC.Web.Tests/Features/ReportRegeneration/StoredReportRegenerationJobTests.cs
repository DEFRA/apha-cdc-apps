using CDC.Common.Contracts;
using CDC.Web.Features.ReportRegeneration;
using CDC.Web.Infrastructure;
using CDC.Web.Infrastructure.Pdf;
using CDC.Web.Infrastructure.Reports;
using CDC.Web.Models;
using CDC.Web.Tests.Integration;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDC.Web.Tests.Features.ReportRegeneration;

public class StoredReportRegenerationJobTests
{
    internal static readonly byte[] LegacyPdf = "%PDF-1.4 /Producer (TallPDF.NET 3.0.23.0 Professional)"u8.ToArray();
    internal static readonly byte[] CurrentPdf = "%PDF-1.4 /Producer (Skia/PDF m156)"u8.ToArray();
    internal static readonly byte[] RegeneratedPdf = "%PDF-1.4 regenerated /Producer (Skia/PDF m156)"u8.ToArray();

    private static readonly Guid PublishedVersionId = Guid.NewGuid();
    private static readonly Guid SummaryReportId = Guid.NewGuid();
    private static readonly Guid FullProfileReportId = Guid.NewGuid();
    private static readonly Guid QaReportId = Guid.NewGuid();

    [Fact]
    public void CurrentVersionIds_TakesTheCurrentPublishedAndDraftVersionsOfEachProfileAndScenario_Once()
    {
        var currentPublished = Guid.NewGuid();
        var currentDraft = Guid.NewGuid();
        var scenarioDraft = Guid.NewGuid();
        var superseded = Guid.NewGuid();

        var profiles = new[]
        {
            Profile(
                published: [Version(currentPublished), Version(superseded, effectiveTo: new DateTime(2024, 1, 1))],
                drafts: [Version(currentDraft)],
                scenarios: [Scenario(drafts: [Version(scenarioDraft), Version(currentDraft)])])
        };

        var versionIds = StoredReportRegenerationJob.CurrentVersionIds(profiles);

        Assert.Equal([currentPublished, currentDraft, scenarioDraft], versionIds);
    }

    [Fact]
    public async Task RunAsync_RegeneratesAndStoresEachStoredReportTheLegacySiteGenerated()
    {
        var store = new FakeStoredReports();
        store.AddVersion(PublishedVersionId, canCreateReports: true,
            Stored(SummaryReportId, "SummaryProfileGUID", LegacyPdf),
            Stored(FullProfileReportId, "FullProfileGUID", LegacyPdf, printOnly: true));
        var generator = new FakeGenerator();

        var summary = await CreateJob(store, generator, PublishedVersionId).RunAsync(StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(2, summary.ReportsRegenerated);
        Assert.False(summary.HasFailures);
        Assert.Equal(RegeneratedPdf, store.Pdf(PublishedVersionId, SummaryReportId));
        Assert.Equal(RegeneratedPdf, store.Pdf(PublishedVersionId, FullProfileReportId));
        Assert.Equal(["FullProfileGUID", "SummaryProfileGUID"], generator.Generated);
    }

    [Fact]
    public async Task RunAsync_InDryRun_CountsTheReportsToRegenerate_WithoutGeneratingOrStoringAny()
    {
        var store = new FakeStoredReports();
        store.AddVersion(PublishedVersionId, canCreateReports: true, Stored(SummaryReportId, "SummaryProfileGUID", LegacyPdf));
        var generator = new FakeGenerator();

        var summary = await CreateJob(store, generator, PublishedVersionId).RunAsync(StoredReportRegenerationMode.DryRun, CancellationToken.None);

        Assert.Equal(1, summary.ReportsToRegenerate);
        Assert.Equal(0, summary.ReportsRegenerated);
        Assert.Empty(generator.Generated);
        Assert.Empty(store.Saves);
        Assert.Equal(LegacyPdf, store.Pdf(PublishedVersionId, SummaryReportId));
    }

    [Fact]
    public async Task RunAsync_LeavesAReportThisApplicationGenerated_SoARunCanBeRepeated()
    {
        var store = new FakeStoredReports();
        store.AddVersion(PublishedVersionId, canCreateReports: true, Stored(SummaryReportId, "SummaryProfileGUID", CurrentPdf));
        var generator = new FakeGenerator();

        var summary = await CreateJob(store, generator, PublishedVersionId).RunAsync(StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(1, summary.ReportsUpToDate);
        Assert.Empty(generator.Generated);
        Assert.Empty(store.Saves);
    }

    [Fact]
    public async Task RunAsync_SkipsAReportListedWithoutAStoredPdf()
    {
        var store = new FakeStoredReports();
        store.AddVersion(PublishedVersionId, canCreateReports: true, Stored(SummaryReportId, "SummaryProfileGUID", LegacyPdf, hasPdfData: false));

        var summary = await CreateJob(store, new FakeGenerator(), PublishedVersionId).RunAsync(StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(1, summary.VersionsChecked);
        Assert.Equal(0, summary.ReportsUpToDate + summary.ReportsRegenerated + summary.ReportsFailed);
        Assert.Empty(store.Saves);
    }

    [Fact]
    public async Task RunAsync_CountsAStoredReportThatHasGoneSinceItWasListed_AsUpToDate()
    {
        var store = new FakeStoredReports();
        store.AddVersion(PublishedVersionId, canCreateReports: true, Stored(SummaryReportId, "SummaryProfileGUID", pdf: null));

        var summary = await CreateJob(store, new FakeGenerator(), PublishedVersionId).RunAsync(StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(1, summary.ReportsUpToDate);
        Assert.Empty(store.Saves);
    }

    [Fact]
    public async Task RunAsync_LeavesTheReportsOfAVersionTheActingUserMayNotStoreReportsFor()
    {
        var store = new FakeStoredReports();
        store.AddVersion(PublishedVersionId, canCreateReports: false, Stored(SummaryReportId, "SummaryProfileGUID", LegacyPdf));

        var summary = await CreateJob(store, new FakeGenerator(), PublishedVersionId).RunAsync(StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(1, summary.VersionsNotPermitted);
        Assert.Empty(store.Saves);
        Assert.False(summary.HasFailures);
    }

    [Fact]
    public async Task RunAsync_LeavesAReportTypeWithNoGenerator()
    {
        var store = new FakeStoredReports();
        store.AddVersion(PublishedVersionId, canCreateReports: true, Stored(QaReportId, "RetiredReportGUID", LegacyPdf));

        var summary = await CreateJob(store, new FakeGenerator(), PublishedVersionId).RunAsync(StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(1, summary.ReportsUnsupported);
        Assert.Empty(store.Saves);
    }

    [Theory]
    [InlineData(ProfileReportsOutcome.NotFound)]
    [InlineData(ProfileReportsOutcome.Error)]
    public async Task RunAsync_CountsAVersionWhoseReportsCannotBeRead_AsFailed(ProfileReportsOutcome outcome)
    {
        var store = new FakeStoredReports { OverviewOutcome = outcome };

        var summary = await CreateJob(store, new FakeGenerator(), PublishedVersionId).RunAsync(StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(1, summary.VersionsFailed);
        Assert.True(summary.HasFailures);
    }

    [Fact]
    public async Task RunAsync_CountsAVersionWhoseReportsCannotBeReached_AsFailed_AndGoesOnToTheNext()
    {
        var unreachable = Guid.NewGuid();
        var store = new FakeStoredReports { ThrowOnOverviewOf = unreachable };
        store.AddVersion(PublishedVersionId, canCreateReports: true, Stored(SummaryReportId, "SummaryProfileGUID", LegacyPdf));

        var summary = await CreateJob(store, new FakeGenerator(), unreachable, PublishedVersionId)
            .RunAsync(StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(1, summary.VersionsFailed);
        Assert.Equal(1, summary.ReportsRegenerated);
    }

    [Fact]
    public async Task RunAsync_CountsARefusedStore_AsFailed()
    {
        var store = new FakeStoredReports { SaveOutcome = ProfileReportsOutcome.Forbidden };
        store.AddVersion(PublishedVersionId, canCreateReports: true, Stored(SummaryReportId, "SummaryProfileGUID", LegacyPdf));

        var summary = await CreateJob(store, new FakeGenerator(), PublishedVersionId).RunAsync(StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(1, summary.ReportsFailed);
        Assert.Equal(0, summary.ReportsRegenerated);
        Assert.Equal(LegacyPdf, store.Pdf(PublishedVersionId, SummaryReportId));
    }

    [Fact]
    public async Task RunAsync_CountsAReportThatCannotBeRendered_AsFailed_AndGoesOnToTheNext()
    {
        var store = new FakeStoredReports();
        store.AddVersion(PublishedVersionId, canCreateReports: true,
            Stored(FullProfileReportId, "FullProfileGUID", LegacyPdf, printOnly: true),
            Stored(SummaryReportId, "SummaryProfileGUID", LegacyPdf));
        var generator = new FakeGenerator { FailFor = "FullProfileGUID" };

        var summary = await CreateJob(store, generator, PublishedVersionId).RunAsync(StoredReportRegenerationMode.Regenerate, CancellationToken.None);

        Assert.Equal(1, summary.ReportsFailed);
        Assert.Equal(1, summary.ReportsRegenerated);
        Assert.Equal(RegeneratedPdf, store.Pdf(PublishedVersionId, SummaryReportId));
    }

    [Fact]
    public async Task RunAsync_StopsWhenCancelled()
    {
        using var cancellation = new CancellationTokenSource();
        var store = new FakeStoredReports { CancelOnRead = cancellation };
        store.AddVersion(PublishedVersionId, canCreateReports: true, Stored(SummaryReportId, "SummaryProfileGUID", LegacyPdf));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateJob(store, new FakeGenerator(), PublishedVersionId).RunAsync(StoredReportRegenerationMode.Regenerate, cancellation.Token));
    }

    internal static FakeApiClient SearchReturning(params Guid[] currentVersionIds) =>
        new(searchResults: [Profile(published: [.. currentVersionIds.Select(id => Version(id))])]);

    private static StoredReportRegenerationJob CreateJob(FakeStoredReports store, FakeGenerator generator, params Guid[] currentVersionIds) =>
        new(SearchReturning(currentVersionIds), store, generator, NullLogger<StoredReportRegenerationJob>.Instance);

    private static (ProfileReportListItemDto Report, byte[]? Pdf, bool PrintOnly) Stored(
        Guid id,
        string reportName,
        byte[]? pdf,
        bool printOnly = false,
        bool hasPdfData = true) =>
        (new ProfileReportListItemDto { Id = id, ReportName = reportName, DisplayName = reportName, HasPdfData = hasPdfData }, pdf, printOnly);

    private static ProfileHistoryItemDto Version(Guid id, DateTime? effectiveTo = null) => new()
    {
        VersionId = id,
        VersionNumber = 1,
        Title = "Anthrax",
        CreatedAtUtc = new DateTime(2020, 1, 1),
        EffectiveToUtc = effectiveTo,
        IsScenario = false
    };

    private static ProfileScenarioDto Scenario(IReadOnlyList<ProfileHistoryItemDto> drafts) => new()
    {
        ScenarioId = Guid.NewGuid(),
        PublishedVersions = [],
        DraftVersions = drafts
    };

    private static ProfileSearchResultDto Profile(
        IReadOnlyList<ProfileHistoryItemDto> published,
        IReadOnlyList<ProfileHistoryItemDto>? drafts = null,
        IReadOnlyList<ProfileScenarioDto>? scenarios = null) => new()
        {
            Id = Guid.NewGuid(),
            Title = "Anthrax",
            Status = "Published",
            CreatedAtUtc = new DateTime(2020, 1, 1),
            ModifiedAtUtc = new DateTime(2020, 1, 1),
            IsPublic = false,
            AffectedSpecies = [],
            PublishedVersions = published,
            DraftVersions = drafts ?? [],
            WhatIfScenarios = scenarios ?? []
        };

    /// <summary>Generates a fixed PDF for the four report types this application has builders for.</summary>
    internal sealed class FakeGenerator : IProfileReportGenerator
    {
        private static readonly HashSet<string> Supported = ["FullProfileGUID", "SummaryProfileGUID", "QABriefGUID", "SummaryPrioritisationGUID"];

        public string? FailFor { get; init; }

        public List<string> Generated { get; } = [];

        public bool CanGenerate(string reportName) => Supported.Contains(reportName);

        public Task<byte[]> GenerateAsync(string reportName, Guid profileVersionId, CancellationToken cancellationToken)
        {
            if (reportName == FailFor)
            {
                throw new PdfRenderException("Chromium could not render the report.");
            }

            Generated.Add(reportName);

            return Task.FromResult(RegeneratedPdf);
        }
    }

    /// <summary>Holds each version's reports and their stored PDFs, as CDC.Api would.</summary>
    internal sealed class FakeStoredReports : IProfileReportsApiService
    {
        private readonly Dictionary<Guid, ProfileReportsOverviewDto> overviews = [];
        private readonly Dictionary<(Guid VersionId, Guid ReportId), byte[]> pdfs = [];

        public ProfileReportsOutcome OverviewOutcome { get; init; } = ProfileReportsOutcome.Success;

        public Guid? ThrowOnOverviewOf { get; init; }

        public ProfileReportsOutcome SaveOutcome { get; init; } = ProfileReportsOutcome.Success;

        public CancellationTokenSource? CancelOnRead { get; init; }

        public List<(Guid VersionId, Guid ReportId)> Saves { get; } = [];

        public void AddVersion(Guid versionId, bool canCreateReports, params (ProfileReportListItemDto Report, byte[]? Pdf, bool PrintOnly)[] reports)
        {
            overviews[versionId] = new ProfileReportsOverviewDto
            {
                ProfileVersionId = versionId,
                IsCurrent = true,
                CanCreateReports = canCreateReports,
                Reports = [.. reports.Where(report => !report.PrintOnly).Select(report => report.Report)],
                PrintOnlyReports = [.. reports.Where(report => report.PrintOnly).Select(report => report.Report)]
            };

            foreach (var (report, pdf, _) in reports.Where(report => report.Pdf is not null))
            {
                pdfs[(versionId, report.Id)] = pdf!;
            }
        }

        public byte[]? Pdf(Guid versionId, Guid reportId) => pdfs.GetValueOrDefault((versionId, reportId));

        public Task<ProfileReportsOverviewResult> GetOverviewAsync(Guid profileVersionId, CancellationToken cancellationToken = default)
        {
            if (profileVersionId == ThrowOnOverviewOf)
            {
                throw new HttpRequestException("CDC.Api is not reachable.");
            }

            return Task.FromResult(OverviewOutcome == ProfileReportsOutcome.Success && overviews.TryGetValue(profileVersionId, out var overview)
                ? new ProfileReportsOverviewResult(ProfileReportsOutcome.Success, overview)
                : new ProfileReportsOverviewResult(OverviewOutcome == ProfileReportsOutcome.Success ? ProfileReportsOutcome.NotFound : OverviewOutcome));
        }

        public Task<byte[]?> GetStoredReportAsync(Guid profileVersionId, Guid reportId, CancellationToken cancellationToken = default)
        {
            if (CancelOnRead is not null)
            {
                CancelOnRead.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return Task.FromResult(Pdf(profileVersionId, reportId));
        }

        public Task<ProfileReportsOutcome> SaveReportAsync(Guid profileVersionId, Guid reportId, string reportName, byte[] pdf, CancellationToken cancellationToken = default)
        {
            Saves.Add((profileVersionId, reportId));

            if (SaveOutcome == ProfileReportsOutcome.Success)
            {
                pdfs[(profileVersionId, reportId)] = pdf;
            }

            return Task.FromResult(SaveOutcome);
        }

        public Task<ContributionsReportResult> GetContributionsReportAsync(Guid profileId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<DiseaseReviewsReportResult> GetDiseaseReviewsReportAsync(DateTime fromDate, DateTime toDate, Guid authorId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProfileReportContentResult> GetContentAsync(Guid profileVersionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProfilePrioritisationScoresResult> GetPrioritisationScoresAsync(Guid profileVersionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProfileReportsOutcome> PrioritiseProfileVersionAsync(Guid profileVersionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProfileQuestionGuidanceResult> GetQuestionGuidanceAsync(IReadOnlyList<Guid> questionIds, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
