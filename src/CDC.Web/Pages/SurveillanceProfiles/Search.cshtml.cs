using System.Globalization;
using CDC.Web.Authorization.Constants;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;

namespace CDC.Web.Pages;

/// <summary>
/// Razor Page for searching disease surveillance profiles with comprehensive filtering options.
/// </summary>
[Authorize(Policy = AuthorizationPolicies.CanViewProfileSearch)]
public class SurveillanceProfilesSearchModel : PageModel
{
    private static readonly Action<ILogger, Exception?> LogFailedToLoadSpeciesFilterValuesMessage =
        LoggerMessage.Define(
            LogLevel.Error,
            new EventId(1, nameof(LogFailedToLoadSpeciesFilterValuesMessage)),
            "Failed to load species filter values");
    private static readonly Action<ILogger, Exception?> LogFailedToRetrieveProfileSearchResultsMessage =
        LoggerMessage.Define(
            LogLevel.Error,
            new EventId(2, nameof(LogFailedToRetrieveProfileSearchResultsMessage)),
            "Failed to retrieve profile search results");
    private static readonly Action<ILogger, Exception?> LogUnexpectedErrorWhileSearchingProfilesMessage =
        LoggerMessage.Define(
            LogLevel.Error,
            new EventId(3, nameof(LogUnexpectedErrorWhileSearchingProfilesMessage)),
            "An unexpected error occurred while searching profiles");
    private static readonly Action<ILogger, Exception?> LogSearchCompletedWithNoResultsMessage =
        LoggerMessage.Define(
            LogLevel.Information,
            new EventId(4, nameof(LogSearchCompletedWithNoResultsMessage)),
            "Profile search completed with 0 results after applying filter selections");
    private static readonly Action<ILogger, int, Exception?> LogSearchCompletedMessage =
        LoggerMessage.Define<int>(
            LogLevel.Information,
            new EventId(5, nameof(LogSearchCompletedMessage)),
            "Profile search completed with {ResultCount} results");
    private static readonly Action<ILogger, Exception?> LogFailedToDetermineMyProfilesFilterAvailabilityMessage =
        LoggerMessage.Define(
            LogLevel.Warning,
            new EventId(6, nameof(LogFailedToDetermineMyProfilesFilterAvailabilityMessage)),
            "Failed to determine whether the user may filter the search to their own profiles");

    private const string PublishedLabel = "Published";
    private const string DraftLabel = "Draft";

    private readonly IApiClient apiClient;
    private readonly ISpeciesApiService speciesApiService;
    private readonly ILogger<SurveillanceProfilesSearchModel> logger;
    private readonly TimeProvider clock;

    public SurveillanceProfilesSearchModel(
        IApiClient apiClient,
        ISpeciesApiService speciesApiService,
        ILogger<SurveillanceProfilesSearchModel> logger,
        TimeProvider? timeProvider = null)
    {
        this.apiClient = apiClient;
        this.speciesApiService = speciesApiService;
        this.logger = logger;
        clock = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Gets or sets the search text filter.</summary>
    [BindProperty(SupportsGet = true)]
    public string? SearchText { get; set; }

    /// <summary>Gets or sets whether to display published versions.</summary>
    [BindProperty(SupportsGet = true)]
    public bool DisplayPublished { get; set; } = true;

    /// <summary>Gets or sets whether to display draft versions.</summary>
    [BindProperty(SupportsGet = true)]
    public bool DisplayDraft { get; set; }

    /// <summary>Gets or sets whether to display scenario versions.</summary>
    [BindProperty(SupportsGet = true)]
    public bool DisplayScenarios { get; set; }

    /// <summary>Gets or sets whether to list only the profiles the signed-in user is a contributor or a reviewer of, as the legacy
    /// "Display my own profiles only" checkbox did. It has no effect for a user who is neither.</summary>
    [BindProperty(SupportsGet = true)]
    public bool DisplayMyProfiles { get; set; }

    /// <summary>Gets a value indicating whether to offer the "Display my own profiles only" checkbox: as in legacy, only to a user
    /// who is a contributor or a reviewer of at least one profile.</summary>
    public bool CanDisplayMyProfiles { get; private set; }

    /// <summary>Gets or sets the selected letter filter.</summary>
    [BindProperty(SupportsGet = true)]
    public string SelectedLetter { get; set; } = "All";

    /// <summary>Gets or sets the selected species identifiers from the shared tree picker. The
    /// Search page allows multiple species to be selected.</summary>
    [BindProperty(SupportsGet = true)]
    public List<string> SelectedSpecies { get; set; } = [];

    /// <summary>Gets or sets which part of a profile the search text is matched against.</summary>
    [BindProperty(SupportsGet = true)]
    public string AppearsIn { get; set; } = AppearsInOptions[0].Value;

    /// <summary>Gets or sets whether the search text is matched as one exact word or phrase.</summary>
    [BindProperty(SupportsGet = true)]
    public bool SearchForExactPhrase { get; set; } = true;

    /// <summary>Gets or sets whether the search text is matched as all of its individual words.</summary>
    [BindProperty(SupportsGet = true)]
    public bool SearchForAllWords { get; set; }

    /// <summary>Gets or sets the selected "Search for" radio value ("exact" or "all"); setting it updates both mode flags.</summary>
    [BindProperty(SupportsGet = true)]
    public string SearchFor
    {
        get => SearchForType == SearchForType.AllWords ? "all" : "exact";
        set
        {
            var all = string.Equals(value, "all", StringComparison.OrdinalIgnoreCase);
            SearchForAllWords = all;
            SearchForExactPhrase = !all;
        }
    }

    /// <summary>Gets the single search mode the two mutually exclusive "Search for" checkboxes
    /// resolve to. The legacy page used a radio group, so exactly one mode was always active and
    /// "this exact word or phrase" took precedence; this mirrors that for any querystring that
    /// arrives with both or neither flag set.</summary>
    public SearchForType SearchForType =>
        SearchForAllWords && !SearchForExactPhrase ? SearchForType.AllWords : SearchForType.ExactWordOrPhrase;

    /// <summary>Gets or sets how the results list is ordered.</summary>
    [BindProperty(SupportsGet = true)]
    public string SortBy { get; set; } = SortByOptions[0].Value;

    /// <summary>Gets or sets the number of results shown per page, or "All" for no paging.</summary>
    [BindProperty(SupportsGet = true)]
    public string PageSize { get; set; } = PageSizeOptions[0];

    /// <summary>Gets or sets the current 1-based results page.</summary>
    [BindProperty(SupportsGet = true)]
    public int PageNumber { get; set; } = 1;

    /// <summary>Gets the static, hardcoded options for the <see cref="AppearsIn"/> dropdown.</summary>
    public static IReadOnlyList<AppearsInOption> AppearsInOptions { get; } =
    [
        new AppearsInOption("ProfileTitles", "Profile titles"),
        new AppearsInOption("All", "All"),
        new AppearsInOption("ProfileAnswers", "Profile answers"),
        new AppearsInOption("References", "References"),
        new AppearsInOption("FurtherInformation", "Further information")
    ];

    /// <summary>Gets the static, hardcoded options for the <see cref="SortBy"/> dropdown.</summary>
    public static IReadOnlyList<SortByOption> SortByOptions { get; } =
    [
        new SortByOption("Az", "A-Z"),
        new SortByOption("Za", "Z-A"),
        new SortByOption("MostRecentlyUpdated", "Most recently updated"),
        new SortByOption("LeastRecentlyUpdated", "Least recently updated")
    ];

    /// <summary>Gets the static, hardcoded options for the <see cref="PageSize"/> dropdown.</summary>
    public static IReadOnlyList<string> PageSizeOptions { get; } = ["10", "15", "20", "30", "All"];

    /// <summary>Gets every result matching the current filters, before paging is applied.</summary>
    public IReadOnlyList<ProfileSearchResultDto> SearchResults { get; private set; } = [];

    /// <summary>Gets the single page of results to render.</summary>
    public IReadOnlyList<ProfileSearchResultDto> PagedResults { get; private set; } = [];

    /// <summary>Gets the total number of results matching the current filters.</summary>
    public int TotalResultCount { get; private set; }

    /// <summary>Gets the total number of result pages.</summary>
    public int TotalPages { get; private set; } = 1;

    /// <summary>Gets the species filter tree.</summary>
    public TreeViewViewModel SpeciesTree { get; private set; } = EmptyTree();

    /// <summary>Gets the display label for the currently selected species filter.</summary>
    public string SelectedSpeciesLabel { get; private set; } = AnySpeciesLabel;

    /// <summary>Gets or sets the error message if a search or species lookup fails.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Gets or sets a value indicating whether the search has been performed.</summary>
    public bool IsSearchPerformed { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        ApplyRememberedFilters();

        // The search filters (Display checkboxes, sort, page size/number, species tree) are
        // resubmitted via a background fetch rather than a full page reload; that request sends
        // this header so only the results fragment is rendered back, not the whole page.
        var resultsOnly = string.Equals(Request.Headers.XRequestedWith, "XMLHttpRequest", StringComparison.Ordinal);

        await LoadSpeciesTreeAndSearchAsync(resultsOnly, cancellationToken);

        if (resultsOnly)
        {
            return Partial("_SearchResults", this);
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await LoadSpeciesTreeAndSearchAsync(resultsOnly: false, cancellationToken);
        return Page();
    }

    /// <summary>Builds the querystring URL for an alphabet quick-filter link, preserving every
    /// other filter, including the (possibly multi-valued) species selection.</summary>
    public string? BuildLetterUrl(string letter) => BuildSearchUrl(new
    {
        SearchText,
        DisplayPublished,
        DisplayDraft,
        DisplayScenarios,
        DisplayMyProfiles,
        AppearsIn,
        SearchForExactPhrase,
        SearchForAllWords,
        SortBy,
        PageSize,
        SelectedLetter = letter
    });

    /// <summary>Builds the querystring URL for a results page link, preserving every other filter.</summary>
    public string? BuildPageUrl(int page) => BuildSearchUrl(new
    {
        SearchText,
        DisplayPublished,
        DisplayDraft,
        DisplayScenarios,
        DisplayMyProfiles,
        AppearsIn,
        SearchForExactPhrase,
        SearchForAllWords,
        SortBy,
        PageSize,
        SelectedLetter,
        PageNumber = page
    });

    /// <summary>Gets the most relevant version to summarise for a version lineage (a profile's own
    /// current-situation history, or one of its "what-if" scenarios): the latest published
    /// version, falling back to the latest draft.</summary>
    public static ProfileHistoryItemDto? GetCurrentVersion(
        IReadOnlyList<ProfileHistoryItemDto> publishedVersions,
        IReadOnlyList<ProfileHistoryItemDto> draftVersions) =>
        publishedVersions.MaxBy(SortKey)
        ?? draftVersions.MaxBy(SortKey);

    /// <summary>Gets the most relevant version for one "what-if" scenario's own, independent history.</summary>
    public static ProfileHistoryItemDto? GetCurrentVersion(ProfileScenarioDto scenario) =>
        GetCurrentVersion(scenario.PublishedVersions, scenario.DraftVersions);

    /// <summary>Orders a lineage the way the legacy query does: <c>VersionMajor</c> then <c>VersionMinor</c>.</summary>
    private static (int Major, int Minor) SortKey(ProfileHistoryItemDto version) =>
        (version.VersionNumber, version.VersionMinor);

    /// <summary>Gets the label to show alongside <see cref="GetCurrentVersion(IReadOnlyList{ProfileHistoryItemDto},IReadOnlyList{ProfileHistoryItemDto})"/>'s result.</summary>
    public static string GetCurrentVersionLabel(
        IReadOnlyList<ProfileHistoryItemDto> publishedVersions,
        IReadOnlyList<ProfileHistoryItemDto> draftVersions) => (publishedVersions.Count, draftVersions.Count) switch
        {
            ( > 0, _) => "Published current version",
            (_, > 0) => "Draft current version",
            _ => "Version"
        };

    /// <summary>Gets the label to show alongside <see cref="GetCurrentVersion(ProfileScenarioDto)"/>'s result.</summary>
    public static string GetCurrentVersionLabel(ProfileScenarioDto scenario) =>
        GetCurrentVersionLabel(scenario.PublishedVersions, scenario.DraftVersions);

    /// <summary>Gets every version other than the one <see cref="GetCurrentVersion(IReadOnlyList{ProfileHistoryItemDto},IReadOnlyList{ProfileHistoryItemDto})"/>
    /// returns, newest first, for the "Show previous versions" toggle.</summary>
    public static IReadOnlyList<VersionHistoryRow> GetPreviousVersions(
        IReadOnlyList<ProfileHistoryItemDto> publishedVersions,
        IReadOnlyList<ProfileHistoryItemDto> draftVersions)
    {
        var current = GetCurrentVersion(publishedVersions, draftVersions);

        IEnumerable<VersionHistoryRow> Labelled(IReadOnlyList<ProfileHistoryItemDto> versions, string status) =>
            versions.Select(version => new VersionHistoryRow(version, status));

        return
        [
            .. Labelled(publishedVersions, "Published")
                .Concat(Labelled(draftVersions, "Draft"))
                .Where(row => row.Version.VersionId != current?.VersionId)
                .OrderByDescending(row => SortKey(row.Version))
        ];
    }

    /// <summary>Gets every version other than the one <see cref="GetCurrentVersion(ProfileScenarioDto)"/>
    /// returns, for that scenario's own "Show previous versions" toggle.</summary>
    public static IReadOnlyList<VersionHistoryRow> GetPreviousVersions(ProfileScenarioDto scenario) =>
        GetPreviousVersions(scenario.PublishedVersions, scenario.DraftVersions);

    /// <summary>Gets every version-lineage card to render for a profile's own (current-situation)
    /// lineage: an independent Published card and an independent Draft card - each gated by its own
    /// display filter and shown even when the profile has no version of that type (with a placeholder
    /// message).</summary>
    public static IReadOnlyList<ProfileVersionGroupViewModel> GetVersionGroups(
        ProfileSearchResultDto profile,
        bool displayPublished,
        bool displayDraft,
        DateTime now) =>
        BuildGroups(
            new Lineage(profile.Id, profile.ProfileStatusName, profile.NextReviewDate, profile.ReviewIncomplete, profile.PublishedVersions, profile.DraftVersions),
            displayPublished,
            displayDraft,
            now);

    /// <summary>Gets what to list under a profile: its own (current-situation) lineage and, when
    /// <paramref name="displayScenarios"/> is set, each of its "what-if" scenarios after it - every
    /// one with its own independent Published and Draft cards, as the legacy page's scenario
    /// repeater did.</summary>
    public static IReadOnlyList<ProfileScenarioSectionViewModel> GetScenarioSections(
        ProfileSearchResultDto profile,
        bool displayPublished,
        bool displayDraft,
        bool displayScenarios,
        DateTime now)
    {
        var sections = new List<ProfileScenarioSectionViewModel>
        {
            new()
            {
                ScenarioId = profile.Id,
                Title = profile.ScenarioTitle,
                Groups = GetVersionGroups(profile, displayPublished, displayDraft, now)
            }
        };

        if (displayScenarios)
        {
            sections.AddRange(profile.WhatIfScenarios.Select(scenario => new ProfileScenarioSectionViewModel
            {
                ScenarioId = scenario.ScenarioId,
                Title = scenario.ScenarioTitle,
                Groups = BuildGroups(
                    new Lineage(scenario.ScenarioId, scenario.ProfileStatusName, scenario.NextReviewDate, scenario.ReviewIncomplete, scenario.PublishedVersions, scenario.DraftVersions),
                    displayPublished,
                    displayDraft,
                    now)
            }));
        }

        return sections;
    }

    /// <summary>Gets what to list under a profile for the current filters, with reviews checked against the current time.</summary>
    public IReadOnlyList<ProfileScenarioSectionViewModel> GetScenarioSections(ProfileSearchResultDto profile) =>
        GetScenarioSections(profile, DisplayPublished, DisplayDraft, DisplayScenarios, clock.GetLocalNow().DateTime);

    /// <summary>Describes where a scenario's current draft version stands in its review, as the legacy
    /// page did: "Review incomplete" or "Review complete" when no next review date is set, otherwise
    /// "Review overdue" once that date has passed, or "Next review" before it.</summary>
    public static string GetReviewStatus(DateTime? nextReviewDate, bool reviewIncomplete, DateTime now)
    {
        if (nextReviewDate is not { } dueDate)
        {
            return reviewIncomplete ? "Review incomplete" : "Review complete";
        }

        var formattedDate = dueDate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

        return dueDate < now ? $"Review overdue: {formattedDate}" : $"Next review: {formattedDate}";
    }

    private static List<ProfileVersionGroupViewModel> BuildGroups(Lineage lineage, bool displayPublished, bool displayDraft, DateTime now)
    {
        var groups = new List<ProfileVersionGroupViewModel>();

        if (displayPublished)
        {
            var publishedCard = BuildLineageCard(lineage.Id, lineage.PublishedVersions, PublishedLabel, "No current published version");

            // Legacy shows the published version's own status, so only a current published version has one.
            groups.Add(publishedCard with { ProfileStatus = publishedCard.CurrentVersion is null ? null : PublishedLabel });
        }

        if (displayDraft)
        {
            var draftCard = BuildLineageCard(lineage.Id, lineage.DraftVersions, DraftLabel, "No current draft version");

            // Legacy shows the scenario's profile status and review on its Draft card even when it has no current draft version.
            groups.Add(draftCard with
            {
                ProfileStatus = string.IsNullOrEmpty(lineage.ProfileStatusName) ? "None" : lineage.ProfileStatusName,
                ReviewStatus = GetReviewStatus(lineage.NextReviewDate, lineage.ReviewIncomplete, now)
            });
        }

        return groups;
    }

    /// <summary>Builds the Published or Draft card for a lineage: real content when it has a
    /// version of that type, otherwise a placeholder - the card is never merged with the other
    /// type's versions or with any other scenario's.</summary>
    private static ProfileVersionGroupViewModel BuildLineageCard(
        Guid lineageId,
        IReadOnlyList<ProfileHistoryItemDto> versions,
        string typeLabel,
        string noVersionMessage)
    {
        // As in legacy, the current version is the one with no end date. A draft that has been published is closed,
        // so a profile published from its draft has no current draft version.
        var current = versions.Where(version => version.EffectiveToUtc is null).MaxBy(SortKey);
        var isDraftCard = typeLabel == DraftLabel;

        return new ProfileVersionGroupViewModel
        {
            SectionId = $"{typeLabel.ToLowerInvariant()}-{lineageId}",
            HeadingLabel = $"{typeLabel} current version",
            VersionType = typeLabel,
            CurrentVersion = current,
            CurrentVersionLabel = $"{typeLabel} current version",
            // The legacy repeater binds the whole lineage, so the current version appears in the
            // history list as well as in the card summary above it.
            VersionHistory =
            [
                .. versions
                    .Select(version => new VersionHistoryRow(version, typeLabel))
                    .OrderByDescending(row => SortKey(row.Version))
            ],
            ProfileId = lineageId,
            NoVersionMessage = current is null ? $"({noVersionMessage})" : null,
            // "View reports" links to a published version's report; the Draft card has none.
            ShowViewReportsLink = !isDraftCard,
            // Legacy still offered the earlier drafts on a Draft card with no current draft version.
            ShowPreviousVersions = current is not null || (isDraftCard && versions.Count > 0)
        };
    }

    /// <summary>One version lineage the page lists - a profile's own, or a "what-if" scenario - and what its cards show.</summary>
    private readonly record struct Lineage(
        Guid Id,
        string ProfileStatusName,
        DateTime? NextReviewDate,
        bool ReviewIncomplete,
        IReadOnlyList<ProfileHistoryItemDto> PublishedVersions,
        IReadOnlyList<ProfileHistoryItemDto> DraftVersions);

    private string? BuildSearchUrl(object routeValues)
    {
        var url = Url.Page("/SurveillanceProfiles/Search", routeValues);

        if (url is null)
        {
            return null;
        }

        return SelectedSpecies.Aggregate(url, (current, speciesId) => QueryHelpers.AddQueryString(current, nameof(SelectedSpecies), speciesId));
    }

    // As in legacy, where the Display checkboxes and the letter lived in the session, they are as the user left them on
    // coming back from another page. A value in the address is the latest choice, so it wins and is remembered; the
    // session only fills in what the address leaves out, which is all of it for a link back to the page.
    private void ApplyRememberedFilters()
    {
        var query = Request.Query;
        var chosenPublished = query.ContainsKey(nameof(DisplayPublished));
        var chosenDraft = query.ContainsKey(nameof(DisplayDraft));
        var chosenScenarios = query.ContainsKey(nameof(DisplayScenarios));
        var chosenMyProfiles = query.ContainsKey(nameof(DisplayMyProfiles));
        var chosenLetter = query.ContainsKey(nameof(SelectedLetter));
        var session = HttpContext.Session;

        if (RememberedSearchFilters.Read(session) is { } remembered)
        {
            DisplayPublished = chosenPublished ? DisplayPublished : remembered.DisplayPublished;
            DisplayDraft = chosenDraft ? DisplayDraft : remembered.DisplayDraft;
            DisplayScenarios = chosenScenarios ? DisplayScenarios : remembered.DisplayScenarios;
            DisplayMyProfiles = chosenMyProfiles ? DisplayMyProfiles : remembered.DisplayMyProfiles;
            SelectedLetter = chosenLetter ? SelectedLetter : remembered.SelectedLetter;
        }

        if (chosenPublished || chosenDraft || chosenScenarios || chosenMyProfiles || chosenLetter)
        {
            new RememberedSearchFilters(DisplayPublished, DisplayDraft, DisplayScenarios, DisplayMyProfiles, SelectedLetter).Write(session);
        }
    }

    private const string AnySpeciesLabel = "Any species";
    private const string SpeciesParameter = "species";

    private async Task LoadSpeciesTreeAsync(CancellationToken cancellationToken)
    {
        try
        {
            var species = await speciesApiService.GetAllSpeciesAsync(cancellationToken);

            SpeciesTree = new TreeViewViewModel
            {
                IdPrefix = "species-filter",
                FieldName = nameof(SelectedSpecies),
                ItemNameSingular = SpeciesParameter,
                ItemNamePlural = SpeciesParameter,
                Nodes = SpeciesTreeBuilder.Build(species, expandAll: true),
                EmptySelectionLabel = AnySpeciesLabel,
                AllowMultipleSelection = true,
                SelectedValues = SelectedSpecies.ToHashSet(StringComparer.OrdinalIgnoreCase)
            };
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            LogFailedToLoadSpeciesFilterValuesMessage(logger, exception);
            SpeciesTree = EmptyTree();
        }

        var labels = SelectedSpecies
            .Select(value => FindSpeciesNode(SpeciesTree.Nodes, value)?.Label)
            .Where(label => label is not null)
            .ToList();

        SelectedSpeciesLabel = labels.Count > 0 ? string.Join(", ", labels) : AnySpeciesLabel;
    }

    /// <summary>Recursively searches the tree for the node whose value matches <paramref name="value"/>.</summary>
    private static TreeNodeViewModel? FindSpeciesNode(IReadOnlyList<TreeNodeViewModel> nodes, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        foreach (var node in nodes)
        {
            if (string.Equals(node.Value, value, StringComparison.OrdinalIgnoreCase))
            {
                return node;
            }

            var childMatch = FindSpeciesNode(node.Children, value);
            if (childMatch is not null)
            {
                return childMatch;
            }
        }

        return null;
    }

    /// <summary>Expands the selected species to every id the tree picker's "whole branch" checkbox
    /// semantics imply: checking a parent species node selects it and every descendant, the same
    /// as the legacy tree selector's <c>GetSelectedSpecies(includeDescendents:=True)</c>. A
    /// selected value with no matching tree node (e.g. stale querystring) still matches itself.</summary>
    private HashSet<string> ExpandSelectedSpeciesWithDescendants()
    {
        var expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var value in SelectedSpecies)
        {
            var node = FindSpeciesNode(SpeciesTree.Nodes, value);

            if (node is null)
            {
                expanded.Add(value);
                continue;
            }

            AddNodeAndDescendants(node, expanded);
        }

        return expanded;
    }

    private static void AddNodeAndDescendants(TreeNodeViewModel node, HashSet<string> values)
    {
        values.Add(node.Value);

        foreach (var child in node.Children)
        {
            AddNodeAndDescendants(child, values);
        }
    }

    /// <summary>Loads the species filter tree and searches the profiles. The CDC.Api calls do not depend on each other, so the search is
    /// started first and the tree - and whether to offer the "Display my own profiles only" checkbox - is read while it runs; only the
    /// filtering that follows the search needs the tree.</summary>
    /// <param name="resultsOnly">Whether only the results are being refreshed, which has no use for the checkbox, so it is not asked about.</param>
    private async Task LoadSpeciesTreeAndSearchAsync(bool resultsOnly, CancellationToken cancellationToken)
    {
        // As in legacy, displaying scenarios never makes a profile match on its own, so nothing is searched for without published or draft versions.
        var pendingSearch = DisplayPublished || DisplayDraft
            ? apiClient.SearchProfilesAsync(SearchText, DisplayPublished, DisplayDraft, DisplayScenarios, DisplayMyProfiles, SearchForType, cancellationToken)
            : null;
        var pendingAvailability = resultsOnly ? Task.CompletedTask : LoadMyProfilesAvailabilityAsync(cancellationToken);

        await LoadSpeciesTreeAsync(cancellationToken);
        await PerformSearchAsync(pendingSearch);
        await pendingAvailability;
    }

    /// <summary>Finds out whether to offer the "Display my own profiles only" checkbox. When that cannot be found out the checkbox is left
    /// out, rather than the page failing for want of an option.</summary>
    private async Task LoadMyProfilesAvailabilityAsync(CancellationToken cancellationToken)
    {
        try
        {
            CanDisplayMyProfiles = await apiClient.CanFilterToMyProfilesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            LogFailedToDetermineMyProfilesFilterAvailabilityMessage(logger, exception);
            CanDisplayMyProfiles = false;
        }
    }

    /// <summary>Applies the letter filter, species filter, sort order and paging - none of which the API endpoint supports itself - to the
    /// result of the profile search against the enriched search endpoint.</summary>
    /// <param name="pendingSearch">The search, already started, or <see langword="null"/> when neither published nor draft versions are displayed.</param>
    private async Task PerformSearchAsync(Task<IReadOnlyList<ProfileSearchResultDto>>? pendingSearch)
    {
        try
        {
            IsSearchPerformed = true;

            // As in legacy, displaying scenarios never makes a profile match on its own.
            if (pendingSearch is null)
            {
                SearchResults = [];
                PagedResults = [];
                TotalResultCount = 0;
                TotalPages = 1;
                LogSearchCompletedWithNoResultsMessage(logger, null);
                return;
            }

            var response = await pendingSearch;
            var profiles = response.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(SelectedLetter) && !string.Equals(SelectedLetter, "All", StringComparison.OrdinalIgnoreCase))
            {
                profiles = profiles.Where(item =>
                    ProfileTitleHtmlFormatter.ToPlainText(item.Title).StartsWith(SelectedLetter, StringComparison.OrdinalIgnoreCase));
            }

            if (SelectedSpecies.Count > 0)
            {
                var selectedSpecies = ExpandSelectedSpeciesWithDescendants();

                // A profile matches if it is affected by any one of the selected species or their
                // descendants - the same "match any" semantics as the legacy search's species filter.
                profiles = profiles.Where(item => item.AffectedSpecies.Any(selectedSpecies.Contains));
            }

            profiles = SortBy switch
            {
                "Za" => profiles.OrderByDescending(item => ProfileTitleHtmlFormatter.ToPlainText(item.Title), StringComparer.OrdinalIgnoreCase),
                "MostRecentlyUpdated" => profiles.OrderByDescending(item => item.ModifiedAtUtc),
                "LeastRecentlyUpdated" => profiles.OrderBy(item => item.ModifiedAtUtc),
                _ => profiles.OrderBy(item => ProfileTitleHtmlFormatter.ToPlainText(item.Title), StringComparer.OrdinalIgnoreCase)
            };

            SearchResults = profiles.ToList();
            TotalResultCount = SearchResults.Count;

            var pageSize = ResolvePageSize(PageSize);

            TotalPages = pageSize > 0 ? Math.Max(1, (int)Math.Ceiling(TotalResultCount / (double)pageSize)) : 1;
            PageNumber = Math.Clamp(PageNumber, 1, TotalPages);

            PagedResults = pageSize > 0
                ? SearchResults.Skip((PageNumber - 1) * pageSize).Take(pageSize).ToList()
                : SearchResults;

            LogSearchCompletedMessage(logger, TotalResultCount, null);
        }
        catch (HttpRequestException ex)
        {
            LogFailedToRetrieveProfileSearchResultsMessage(logger, ex);
            ErrorMessage = "Unable to retrieve profiles. The service may be temporarily unavailable.";
            SearchResults = [];
            PagedResults = [];
        }
        catch (Exception ex)
        {
            LogUnexpectedErrorWhileSearchingProfilesMessage(logger, ex);
            ErrorMessage = "An unexpected error occurred. Please try again.";
            SearchResults = [];
            PagedResults = [];
        }
    }

    /// <summary>Resolves the "Items per page" selection to a page size, where 0 means "All" (no paging).</summary>
    private static int ResolvePageSize(string pageSize)
    {
        if (string.Equals(pageSize, "All", StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        return int.TryParse(pageSize, out var parsedPageSize) ? parsedPageSize : 10;
    }

    private static TreeViewViewModel EmptyTree() => new()
    {
        IdPrefix = "species-filter",
        FieldName = nameof(SelectedSpecies),
        ItemNameSingular = SpeciesParameter,
        ItemNamePlural = SpeciesParameter,
        Nodes = []
    };
}

/// <summary>A previous version row for the "Show previous versions" panel, paired with the
/// bucket (Published/Draft) it came from. Draft rows have no report to view.</summary>
public sealed record VersionHistoryRow(ProfileHistoryItemDto Version, string Status)
{
    public bool ShowViewReportsLink { get; } = Status != "Draft";
}

/// <summary>One version-lineage card to render for a profile scenario: its independent Published
/// card or its independent Draft card.</summary>
public sealed record ProfileVersionGroupViewModel
{
    public required string SectionId { get; init; }
    public required string HeadingLabel { get; init; }
    public ProfileHistoryItemDto? CurrentVersion { get; init; }
    public required string CurrentVersionLabel { get; init; }
    public required IReadOnlyList<VersionHistoryRow> VersionHistory { get; init; }

    /// <summary>Gets the profile this version-lineage card belongs to, so "Browse profile" can
    /// link to <c>EditProfileQuestions</c> for the correct profile.</summary>
    public required Guid ProfileId { get; init; }

    /// <summary>Gets the "Profile Status" to show: "Published" on a Published card with a current
    /// version, or on a Draft card the scenario's profile status ("None" when it has none), shown
    /// even when there is no current draft version.</summary>
    public string? ProfileStatus { get; init; }

    /// <summary>Gets where the scenario's current draft stands in its review, shown only on a Draft card.</summary>
    public string? ReviewStatus { get; init; }

    /// <summary>Set only when this is a Published or Draft card for a profile that has no version
    /// of that type, so a static placeholder is shown instead of a version summary.</summary>
    public string? NoVersionMessage { get; init; }

    /// <summary>Whether the "View reports" link is shown - Draft cards have no report to view.</summary>
    public bool ShowViewReportsLink { get; init; } = true;

    /// <summary>Whether the "Show previous versions" panel is shown.</summary>
    public bool ShowPreviousVersions { get; init; } = true;

    /// <summary>Whether the "Clone profile" and "Clone scenario" links are shown - only to a user who may create a profile.</summary>
    public bool CanClone { get; init; }

    /// <summary>Gets the plain-text name of the profile (or scenario) the card belongs to, which the card's links name
    /// for assistive technology so that the same link text on different cards can be told apart.</summary>
    public string ProfileName { get; init; } = string.Empty;

    /// <summary>Gets "Published" or "Draft".</summary>
    public string VersionType { get; init; } = string.Empty;

    /// <summary>Gets the text that completes a link's visible text for assistive technology, for example
    /// " for African Horse Sickness (AHS), Published version 13.0".</summary>
    public string DescribeLinkTarget(ProfileHistoryItemDto? version) =>
        version is null
            ? $" for {ProfileName}, {VersionType}"
            : $" for {ProfileName}, {VersionType} version {version.VersionNumber}.{version.VersionMinor}";
}

/// <summary>One scenario listed under a profile - its own current situation or a "what-if" - with
/// the cards for its Published and Draft versions.</summary>
public sealed record ProfileScenarioSectionViewModel
{
    /// <summary>Gets the id the scenario's Manage and Contributions links use.</summary>
    public required Guid ScenarioId { get; init; }

    public required string Title { get; init; }

    public required IReadOnlyList<ProfileVersionGroupViewModel> Groups { get; init; }
}
