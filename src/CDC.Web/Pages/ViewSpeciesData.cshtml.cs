using CDC.Web.Authorization.Constants;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CDC.Web.Pages;

/// <summary>
/// Displays the species and species group hierarchy retrieved from CDC.Api.
/// </summary>
/// <param name="speciesApiService">Typed client for the species endpoints on CDC.Api.</param>
/// <param name="logger">Structured logger.</param>
[Authorize(Policy = AuthorizationPolicies.CanViewSpeciesData)]
public class ViewSpeciesDataModel(ISpeciesApiService speciesApiService, ILogger<ViewSpeciesDataModel> logger)
    : BreadcrumbPageModelBase("View species data")
{
    private const string SpeciesKey = "species";

    /// <summary>The message shown when "View data" is pressed with no species selected, in the legacy page's words.</summary>
    public const string SelectSpeciesMessage = "Please select a species to view";

    /// <summary>Gets or sets the species or species group selected in the tree picker, bound from
    /// the querystring submitted by the "View data" button.</summary>
    [BindProperty(SupportsGet = true)]
    public string? Species { get; set; }

    /// <summary>Gets or sets a value indicating whether the "View data" button was pressed, which tells a submission with nothing
    /// selected apart from the first visit to the page.</summary>
    [BindProperty(SupportsGet = true)]
    public bool ViewRequested { get; set; }

    /// <summary>Gets the message shown beneath the "View data" button when it was pressed with no species selected, otherwise
    /// <see langword="null"/>.</summary>
    public string? SelectionErrorMessage { get; private set; }

    /// <summary>Gets the species hierarchy, built from every active species returned by the API.</summary>
    public TreeViewViewModel SpeciesTree { get; private set; } = EmptyTree();

    /// <summary>Gets a value indicating whether the species API call failed.</summary>
    public bool HasError { get; private set; }

    /// <summary>Gets the message to show the user when <see cref="HasError"/> is <see langword="true"/>.</summary>
    public string? ErrorMessage { get; private set; }

    /// <summary>Loads the species list and builds the tree shown on the page, or - when a species
    /// has just been selected via the "View data" button - redirects to its data page.</summary>
    /// <param name="cancellationToken">Cancels the request if the client disconnects.</param>
    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(Species) && Guid.TryParse(Species, out var speciesId))
        {
            return RedirectToPage("/EditSpecies", new { speciesId });
        }

        if (ViewRequested)
        {
            SelectionErrorMessage = SelectSpeciesMessage;
        }

        try
        {
            var species = await speciesApiService.GetAllSpeciesAsync(cancellationToken);

            SpeciesTree = new TreeViewViewModel
            {
                IdPrefix = SpeciesKey,
                FieldName = SpeciesKey,
                ItemNameSingular = SpeciesKey,
                ItemNamePlural = SpeciesKey,
                Nodes = SpeciesTreeBuilder.Build(species, expandAll: true)
            };
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            // HttpRequestException: network/DNS failure or a non-success status code.
            // TaskCanceledException: the resilience handler's own request timeout expired.
            // NotSupportedException: the response was not valid JSON for SpeciesDto[].
            logger.SpeciesLoadFailed(exception);

            HasError = true;
            ErrorMessage = "We could not load species data. Try again later.";
        }

        return Page();
    }

    private static TreeViewViewModel EmptyTree() => new()
    {
        IdPrefix = SpeciesKey,
        FieldName = SpeciesKey,
        ItemNameSingular = SpeciesKey,
        ItemNamePlural = SpeciesKey,
        Nodes = []
    };
}

/// <summary>Source-generated structured log messages for <see cref="ViewSpeciesDataModel"/>.</summary>
internal static partial class ViewSpeciesDataLog
{
    [LoggerMessage(EventId = 2000, Level = LogLevel.Error, Message = "Failed to load species data from CDC.Api")]
    public static partial void SpeciesLoadFailed(this ILogger logger, Exception exception);
}
