using System.Security.Claims;
using System.Text.Json;
using CDC.Web.Features.Account;
using Microsoft.Extensions.Options;

namespace CDC.Web.Features.ReportRegeneration;

/// <summary>
/// Runs <see cref="StoredReportRegenerationJob"/> once, in place of serving requests, when a one-off run of the CDC.Web task sets
/// <c>StoredReportRegeneration__Mode</c>. The report views and the CDC.Api clients work from the current request, so the run stands one
/// in, signed in as the configured profile editor, as if that user had pressed every Regenerate link.
/// </summary>
public static class StoredReportRegenerationRunner
{
    /// <summary>The process exit code when every report was checked and, unless it was a dry run, regenerated.</summary>
    public const int Succeeded = 0;

    /// <summary>The process exit code when a version or report failed; running the job again picks up only what is left.</summary>
    public const int Failed = 1;

    /// <summary>The process exit code when the job is not configured and nothing was done.</summary>
    public const int NotConfigured = 2;

    private const string ActingUserIdSetting = $"{StoredReportRegenerationOptions.SectionName}__{nameof(StoredReportRegenerationOptions.ActingUserId)}";

    /// <summary>Runs the job.</summary>
    /// <param name="services">The application's services.</param>
    /// <param name="mode">Whether to only list the reports to regenerate or to regenerate them.</param>
    /// <param name="cancellationToken">Stops the run between reports.</param>
    /// <returns>The process exit code: <see cref="Succeeded"/>, <see cref="Failed"/> or <see cref="NotConfigured"/>.</returns>
    public static async Task<int> RunAsync(IServiceProvider services, StoredReportRegenerationMode mode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);

        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var options = provider.GetRequiredService<IOptions<StoredReportRegenerationOptions>>().Value;
        var logger = provider.GetRequiredService<ILogger<StoredReportRegenerationJob>>();

        if (options.ActingUserId == Guid.Empty)
        {
            logger.ActingUserMissing(ActingUserIdSetting);

            return NotConfigured;
        }

        var httpContextAccessor = provider.GetRequiredService<IHttpContextAccessor>();
        httpContextAccessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = provider,
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ExternalUserClaimTypes.InternalUserId, options.ActingUserId.ToString())],
                authenticationType: StoredReportRegenerationOptions.SectionName))
        };

        try
        {
            var summary = await provider.GetRequiredService<StoredReportRegenerationJob>().RunAsync(mode, cancellationToken);

            return summary.HasFailures ? Failed : Succeeded;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException
            || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.ProfilesLoadFailed(exception);

            return Failed;
        }
        finally
        {
            httpContextAccessor.HttpContext = null;
        }
    }
}
