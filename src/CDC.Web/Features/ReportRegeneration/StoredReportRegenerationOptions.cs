namespace CDC.Web.Features.ReportRegeneration;

/// <summary>What the one-time stored report regeneration does when the app starts.</summary>
public enum StoredReportRegenerationMode
{
    /// <summary>Nothing: the app starts and serves requests as usual.</summary>
    Off = 0,

    /// <summary>Lists the stored reports the legacy site generated, without changing any, then stops the app.</summary>
    DryRun = 1,

    /// <summary>Regenerates and stores every stored report the legacy site generated, then stops the app.</summary>
    Regenerate = 2
}

/// <summary>
/// Configuration bound from the <c>StoredReportRegeneration</c> section, for the one-time job that replaces the disease profile reports the
/// legacy site generated and stored, which still hold its old links. Set on a one-off run of the CDC.Web task only, never on the service.
/// </summary>
public sealed class StoredReportRegenerationOptions
{
    /// <summary>The configuration section name this type binds to ("StoredReportRegeneration").</summary>
    public const string SectionName = "StoredReportRegeneration";

    private const string ModeKey = $"{SectionName}:{nameof(Mode)}";

    /// <summary>Gets or sets what the job does; <see cref="StoredReportRegenerationMode.Off"/> unless configured.</summary>
    public StoredReportRegenerationMode Mode { get; set; }

    /// <summary>
    /// Gets or sets the <c>[User].Id</c> of the profile editor the reports are regenerated as. CDC.Api lets only a profile editor store a
    /// published version's reports, and records the change against this user, as it would for the Regenerate link.
    /// </summary>
    public Guid ActingUserId { get; set; }

    /// <summary>Reads the mode, for the startup code that runs before the options are bound.</summary>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The configured mode; <see cref="StoredReportRegenerationMode.Off"/> when it is missing or blank.</returns>
    /// <exception cref="InvalidOperationException">The value is not one of the modes, so a mistyped one-off run fails rather than serving requests.</exception>
    public static StoredReportRegenerationMode ModeIn(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var value = configuration[ModeKey];

        if (string.IsNullOrWhiteSpace(value))
        {
            return StoredReportRegenerationMode.Off;
        }

        if (Enum.TryParse<StoredReportRegenerationMode>(value, ignoreCase: true, out var mode) && Enum.IsDefined(mode))
        {
            return mode;
        }

        throw new InvalidOperationException(
            $"Configuration value '{ModeKey}' ('{value}') must be one of {string.Join(", ", Enum.GetNames<StoredReportRegenerationMode>())}.");
    }
}
