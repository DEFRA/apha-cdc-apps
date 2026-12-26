using CDC.Common.Contracts;
using CDC.Web.Infrastructure;
using CDC.Web.Infrastructure.Pdf;
using CDC.Web.Infrastructure.Reports;
using CDC.Web.Models;

namespace CDC.Web.Features.ReportRegeneration;

/// <summary>What one run of <see cref="StoredReportRegenerationJob"/> found and did.</summary>
public sealed class StoredReportRegenerationSummary
{
    /// <summary>Gets the current profile versions whose reports were checked.</summary>
    public int VersionsChecked { get; internal set; }

    /// <summary>Gets the versions whose reports could not be read from CDC.Api.</summary>
    public int VersionsFailed { get; internal set; }

    /// <summary>Gets the versions with stored reports that the acting user may not store reports for.</summary>
    public int VersionsNotPermitted { get; internal set; }

    /// <summary>Gets the stored reports this application already generated, which hold the current links.</summary>
    public int ReportsUpToDate { get; internal set; }

    /// <summary>Gets the stored reports of a type this application has no generator for.</summary>
    public int ReportsUnsupported { get; internal set; }

    /// <summary>Gets the stored reports a dry run found the legacy site generated.</summary>
    public int ReportsToRegenerate { get; internal set; }

    /// <summary>Gets the stored reports regenerated and stored again.</summary>
    public int ReportsRegenerated { get; internal set; }

    /// <summary>Gets the stored reports that could not be checked, regenerated or stored.</summary>
    public int ReportsFailed { get; internal set; }

    /// <summary>Gets a value indicating whether anything failed, so the run should be looked at and repeated.</summary>
    public bool HasFailures => VersionsFailed > 0 || ReportsFailed > 0;
}

/// <summary>
/// Replaces the disease profile reports the legacy site generated and stored, which still hold its old links, with ones generated now,
/// exactly as the Regenerate link of the Profile reports page does. Only the current version of each profile and scenario is covered: as
/// in legacy, a superseded version's reports cannot be stored again. A report this application already generated is left alone, so the
/// job can be run again after a failure and only picks up what is left.
/// </summary>
/// <param name="apiClient">Lists every profile and its versions.</param>
/// <param name="reportsApiService">Reads, and stores, each version's reports.</param>
/// <param name="reportGenerator">Generates a report's PDF.</param>
/// <param name="logger">Structured logger.</param>
public sealed class StoredReportRegenerationJob(
    IApiClient apiClient,
    IProfileReportsApiService reportsApiService,
    IProfileReportGenerator reportGenerator,
    ILogger<StoredReportRegenerationJob> logger)
{
    /// <summary>Checks, and unless it is a dry run regenerates, the stored reports of every current profile version.</summary>
    /// <param name="mode">Whether to only list the reports to regenerate or to regenerate them.</param>
    /// <param name="cancellationToken">Stops the run between reports.</param>
    /// <returns>What was found and done.</returns>
    /// <exception cref="HttpRequestException">The profiles could not be listed, so nothing was checked.</exception>
    public async Task<StoredReportRegenerationSummary> RunAsync(StoredReportRegenerationMode mode, CancellationToken cancellationToken)
    {
        var profiles = await apiClient.SearchProfilesAsync(
            searchText: null,
            displayPublished: true,
            displayDraft: true,
            displayScenarios: true,
            displayMyProfiles: false,
            SearchForType.ExactWordOrPhrase,
            cancellationToken);

        var versionIds = CurrentVersionIds(profiles);
        var summary = new StoredReportRegenerationSummary();

        logger.Started(mode, versionIds.Count);

        foreach (var versionId in versionIds)
        {
            await CheckVersionAsync(versionId, mode, summary, cancellationToken);
        }

        logger.Finished(
            mode,
            summary.VersionsChecked,
            summary.VersionsFailed,
            summary.VersionsNotPermitted,
            summary.ReportsUpToDate,
            summary.ReportsUnsupported,
            summary.ReportsToRegenerate,
            summary.ReportsRegenerated,
            summary.ReportsFailed);

        return summary;
    }

    /// <summary>The current (no effective-to date) published and draft versions of every profile and of each of its scenarios.</summary>
    internal static List<Guid> CurrentVersionIds(IEnumerable<ProfileSearchResultDto> profiles) =>
    [
        .. profiles
            .SelectMany(profile => profile.PublishedVersions
                .Concat(profile.DraftVersions)
                .Concat(profile.WhatIfScenarios.SelectMany(scenario => scenario.PublishedVersions.Concat(scenario.DraftVersions))))
            .Where(version => version.EffectiveToUtc is null)
            .Select(version => version.VersionId)
            .Distinct()
    ];

    private async Task CheckVersionAsync(Guid versionId, StoredReportRegenerationMode mode, StoredReportRegenerationSummary summary, CancellationToken cancellationToken)
    {
        summary.VersionsChecked++;

        ProfileReportsOverviewResult result;

        try
        {
            result = await reportsApiService.GetOverviewAsync(versionId, cancellationToken);
        }
        catch (Exception exception) when (IsFailure(exception, cancellationToken))
        {
            summary.VersionsFailed++;
            logger.VersionLoadFailed(exception, versionId, exception.GetType().Name);

            return;
        }

        if (result is not { Outcome: ProfileReportsOutcome.Success, Overview: { } overview })
        {
            summary.VersionsFailed++;
            logger.VersionLoadFailed(null, versionId, result.Outcome.ToString());

            return;
        }

        // The full profile is printed rather than listed, but is stored like the others.
        var storedReports = overview.PrintOnlyReports
            .Concat(overview.Reports)
            .Where(report => report.HasPdfData)
            .DistinctBy(report => report.Id)
            .ToList();

        if (storedReports.Count == 0)
        {
            return;
        }

        if (!overview.CanCreateReports)
        {
            summary.VersionsNotPermitted++;
            logger.VersionNotPermitted(versionId, storedReports.Count);

            return;
        }

        foreach (var report in storedReports)
        {
            await CheckReportAsync(versionId, report, mode, summary, cancellationToken);
        }
    }

    private async Task CheckReportAsync(
        Guid versionId,
        ProfileReportListItemDto report,
        StoredReportRegenerationMode mode,
        StoredReportRegenerationSummary summary,
        CancellationToken cancellationToken)
    {
        if (!reportGenerator.CanGenerate(report.ReportName))
        {
            summary.ReportsUnsupported++;
            logger.ReportUnsupported(report.ReportName, versionId);

            return;
        }

        try
        {
            var stored = await reportsApiService.GetStoredReportAsync(versionId, report.Id, cancellationToken);

            if (stored is null || StoredReportOrigin.IsGeneratedByThisApplication(stored))
            {
                summary.ReportsUpToDate++;

                return;
            }

            if (mode != StoredReportRegenerationMode.Regenerate)
            {
                summary.ReportsToRegenerate++;
                logger.ReportToRegenerate(report.ReportName, report.Id, versionId);

                return;
            }

            var pdf = await reportGenerator.GenerateAsync(report.ReportName, versionId, cancellationToken);
            var outcome = await reportsApiService.SaveReportAsync(versionId, report.Id, report.ReportName, pdf, cancellationToken);

            if (outcome == ProfileReportsOutcome.Success)
            {
                summary.ReportsRegenerated++;
                logger.ReportRegenerated(report.ReportName, report.Id, versionId);

                return;
            }

            summary.ReportsFailed++;
            logger.ReportStoreRefused(report.ReportName, versionId, outcome);
        }
        catch (Exception exception) when (IsFailure(exception, cancellationToken))
        {
            summary.ReportsFailed++;
            logger.ReportRegenerationFailed(exception, report.ReportName, versionId);
        }
    }

    // One report or version failing must not stop the others; only a requested stop ends the run.
    private static bool IsFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is PdfRenderException or HttpRequestException or InvalidOperationException or NotSupportedException
        || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested);
}
