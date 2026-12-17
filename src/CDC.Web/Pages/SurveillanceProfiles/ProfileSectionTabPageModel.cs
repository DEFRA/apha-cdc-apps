using System.Net;
using CDC.Common.Contracts;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Routing;

namespace CDC.Web.Pages.SurveillanceProfiles;

/// <summary>
/// Shared by every tab of a profile section (Questions, References, Further information, Review comments,
/// All Revision dates, Contributions), each its own Razor Page as in the legacy <c>EditProfile*.aspx</c> pages.
/// Loads what the legacy <c>NestedProfileQuestions</c> master page provided to all of them: the profile title and
/// version, the permission flags, the section list with its validation ticks, and the tab strip.
/// </summary>
/// <param name="apiClient">Typed client for the profile management endpoints on CDC.Api.</param>
/// <param name="profileSectionsApiService">Typed client for the profile sections endpoints on CDC.Api.</param>
/// <param name="logger">Structured logger.</param>
public abstract class ProfileSectionTabPageModel(
    IApiClient apiClient,
    IProfileSectionsApiService profileSectionsApiService,
    ILogger logger) : PageModel
{
    /// <summary>The date and time format used by the Contributions and Review comments tables, as the legacy grids showed them.</summary>
    protected const string DateTimeDisplayFormat = "dd/MM/yy HH:mm:ss";

    /// <summary>The error type the Application error page shows when CDC.Api refuses the user the profile data: the legacy site's exception.</summary>
    public const string AccessRefusedErrorType = "System.Security.SecurityException";

    /// <summary>What the Application error page says when CDC.Api refuses the user the profile data, in the legacy exception's words.</summary>
    public const string AccessRefusedDetails = "You do not have permission to access the profile data for this profile version section";

    /// <summary>Gets or sets the profile being browsed, bound from the page route.</summary>
    [BindProperty(SupportsGet = true)]
    public Guid ProfileId { get; set; }

    /// <summary>Gets or sets the selected section id, bound from the querystring. Defaults to the first section.</summary>
    [BindProperty(SupportsGet = true)]
    public Guid? Section { get; set; }

    /// <summary>Gets or sets the version the user asked to browse, bound from the querystring of a version's "Browse profile" link on
    /// the search page; the profile's current version when it is missing. CDC.Api refuses a draft the user may not read, as the legacy
    /// page did. Every tab, section and print link keeps it, as the legacy links kept <c>ProfileVersionId</c>, so an older version stays
    /// on screen and read-only. Read from the query only, as the forms post a <c>profileVersionId</c> of their own.</summary>
    [FromQuery]
    [BindProperty(SupportsGet = true)]
    public Guid? ProfileVersionId { get; set; }

    /// <summary>Gets the profile's full display title (with its scenario title in brackets, for a "what-if"
    /// scenario), once loaded. Matches the legacy <c>ProfileVersionInfo.FullTitle</c>.</summary>
    public string? ProfileTitle { get; private set; }

    /// <summary>Gets the current version's display summary (for example, "Version 13.0 (Published) Valid from
    /// 11/09/2026"), shown beneath the title. <see langword="null"/> when the profile has no current version.</summary>
    public string? VersionInfo { get; private set; }

    /// <summary>Gets a value indicating whether the "Print full profile" link is shown (legacy <c>CanGetPrintVersion()</c>).</summary>
    public bool CanPrintProfileSection { get; private set; }

    /// <summary>Gets a value indicating whether the summary report links are shown (legacy <c>CanGetSummaryReport()</c>).</summary>
    public bool CanViewProfileReports { get; private set; }

    /// <summary>Gets a value indicating whether the selected section's answers, references and further information are
    /// editable (legacy <c>ProfileVersionSection.CanEditProfileVersionSection()</c>): the current draft, for a profile editor
    /// or an author assigned to this section.</summary>
    public bool CanEditProfileSection { get; private set; }

    /// <summary>Gets a value indicating whether the user can change the author (technical) review's frequency, next date
    /// and status on the All Revision dates tab.</summary>
    public bool CanEditAuthorReviewDates { get; private set; }

    /// <summary>Gets a value indicating whether the user can change the VA review's frequency, next date and status on the
    /// All Revision dates tab.</summary>
    public bool CanEditVaReviewDates { get; private set; }

    /// <summary>Gets a value indicating whether the user can change the policy review's frequency, next date and status on
    /// the All Revision dates tab.</summary>
    public bool CanEditPolicyReviewDates { get; private set; }

    /// <summary>Gets a value indicating whether the user can change any review's dates, which makes the All Revision
    /// dates tab editable.</summary>
    public bool CanEditAnyReviewDates => CanEditAuthorReviewDates || CanEditVaReviewDates || CanEditPolicyReviewDates;

    /// <summary>Gets a value indicating whether the user can add review comments, and edit or delete their own.</summary>
    public bool CanAddReviewComments { get; private set; }

    /// <summary>Gets a value indicating whether the user can read the profile's notes, which decides whether the "Profile
    /// references" link is shown.</summary>
    public bool CanViewNotes { get; private set; }

    /// <summary>Gets a value indicating whether the "Clear" button is shown (legacy <c>CanClearProfileVersionSection()</c>).</summary>
    public bool CanClearProfileSection { get; private set; }

    /// <summary>Gets a value indicating whether the profile is a "what-if" scenario rather than the current situation, which
    /// decides which fields are read-only.</summary>
    public bool IsWhatIfScenario { get; private set; }

    /// <summary>Gets a value indicating whether the "Review comments" tab is shown (legacy <c>CanGetReviewCommentList()</c>).</summary>
    public bool CanViewReviewComments { get; private set; }

    /// <summary>Gets a value indicating whether the "Contributions" tab is shown (legacy <c>CanGetProfileContributionInfoList()</c>).</summary>
    public bool CanViewContributions { get; private set; }

    /// <summary>Gets a value indicating whether the "All Revision dates" tab is shown (legacy <c>CanGetRevisionInformation()</c>).</summary>
    public bool CanViewAllRevisionDates { get; private set; }

    /// <summary>Gets a value indicating whether the "Publish (public)" link is offered on the All Revision dates tab (legacy <c>Profile.CanPublishPublic()</c>).</summary>
    public bool CanPublishPublic { get; private set; }

    /// <summary>Gets a value indicating whether the "Publish (Defranet only)" link is offered on the All Revision dates tab (legacy <c>Profile.CanPublish()</c>).</summary>
    public bool CanPublishDefranetOnly { get; private set; }

    /// <summary>Gets the profile's current version id, posted back by forms. <see cref="Guid.Empty"/> when the
    /// profile has no current version.</summary>
    public Guid CurrentProfileVersionId { get; private set; }

    /// <summary>Gets a value indicating whether the profile failed to load.</summary>
    public bool HasError { get; protected set; }

    /// <summary>Gets a value indicating whether the profile has no version to browse.</summary>
    public bool HasNoVersion { get; private set; }

    /// <summary>Gets the profile reference sections, in section-number order, read from CDC.Api (never hardcoded).</summary>
    public IReadOnlyList<ProfileSectionMetadataDto> Sections { get; private set; } = [];

    /// <summary>Gets the selected section.</summary>
    public ProfileSectionMetadataDto? CurrentSection { get; private set; }

    /// <summary>Gets the section before <see cref="CurrentSection"/>, if any.</summary>
    public ProfileSectionMetadataDto? PreviousSection { get; private set; }

    /// <summary>Gets the section after <see cref="CurrentSection"/>, if any.</summary>
    public ProfileSectionMetadataDto? NextSection { get; private set; }

    /// <summary>Gets each section's validation status (section id to whether it passed validation), used to render
    /// the green tick/red cross against each left-nav entry. Sections absent from it show no icon.</summary>
    public IReadOnlyDictionary<Guid, bool> SectionValidationStatus { get; private set; } = new Dictionary<Guid, bool>();

    private HashSet<Guid> invalidQuestionIds = [];

    private HashSet<Guid> irrelevantQuestionIds = [];

    private HashSet<(Guid QuestionId, Guid SpeciesId)> irrelevantSpecies = [];

    /// <summary>Gets the tab this page implements, used to highlight the active tab and to build pagination links.</summary>
    public abstract ProfileSectionTab ActiveTab { get; }

    /// <summary>Gets a value indicating whether the profile, a version and a section all loaded.</summary>
    public bool IsReady => !HasError && !HasNoVersion && CurrentSection is not null;

    /// <summary>Gets a value indicating whether the page is reporting a validation or save error, which puts "Error: " at
    /// the start of the page title as the GOV.UK Design System requires. A page that has error messages overrides this.</summary>
    public virtual bool HasFormErrors => false;

    /// <summary>Gets the page of a paginated list this page is showing, which goes in the page title as the GOV.UK Design System
    /// asks. A page that paginates a list overrides this; otherwise it is 1.</summary>
    public virtual int ListPageNumber => 1;

    /// <summary>Gets how many pages the list this page shows has. A page that paginates a list overrides this; otherwise it is 1.</summary>
    public virtual int ListTotalPages => 1;

    /// <summary>Gets the paragraph shown under the previous and next section links, or <see langword="null"/> for none. A page whose
    /// legacy tab had one overrides this.</summary>
    public virtual string? PaginationFootnote => null;

    /// <summary>Gets how the section list and the previous and next links move to another section, or <see langword="null"/> to
    /// follow them as plain links. A page whose answers have to be saved first, as the legacy Questions page saved them, overrides this.</summary>
    public virtual SectionNavSubmit? SectionNavigationSubmit => null;

    /// <summary>Gets the typed client for the profile management endpoints.</summary>
    protected internal IApiClient ApiClient => apiClient;

    /// <summary>Gets the typed client for the profile sections endpoints.</summary>
    protected internal IProfileSectionsApiService ProfileSectionsApi => profileSectionsApiService;

    /// <summary>Gets the logger.</summary>
    protected internal ILogger Logger => logger;

    /// <summary>Gets one section's validation status for the left-nav tick/cross icon, or <see langword="null"/>
    /// when it is not known (for example, after a load failure).</summary>
    /// <param name="sectionId">The section.</param>
    /// <returns>Whether the section is valid, or <see langword="null"/> when unknown.</returns>
    public bool? GetSectionValidationStatus(Guid sectionId) =>
        SectionValidationStatus.TryGetValue(sectionId, out var isValid) ? isValid : null;

    /// <summary>Gets whether one question of the selected section passed validation, for the green tick/red cross beside
    /// the question, or <see langword="null"/> when the section's validation status is not known.</summary>
    /// <param name="questionId">The question.</param>
    /// <returns>Whether the question has no validation errors, or <see langword="null"/> when unknown.</returns>
    public bool? GetQuestionValidationStatus(Guid questionId) =>
        CurrentSection is { } section && GetSectionValidationStatus(section.Id) is not null ? !invalidQuestionIds.Contains(questionId) : null;

    /// <summary>Gets whether the answers make one question of the selected section irrelevant, so the page hides it as the
    /// legacy <c>HideAndClearIrrelevantQuestion</c> did. A question is shown when this is not known.</summary>
    /// <param name="questionId">The question.</param>
    /// <returns><see langword="true"/> when the question is irrelevant.</returns>
    public bool IsQuestionIrrelevant(Guid questionId) => irrelevantQuestionIds.Contains(questionId);

    /// <summary>Gets whether the answers make a per-species question of the selected section irrelevant for one species, so the page
    /// leaves the species out of the question's table as the legacy page did (<c>QuestionSpecies.IsRelevant</c>). A species is
    /// shown when this is not known.</summary>
    /// <param name="questionId">The per-species question.</param>
    /// <param name="speciesId">The species.</param>
    /// <returns><see langword="true"/> when the question does not apply to the species.</returns>
    public bool IsSpeciesIrrelevant(Guid questionId, Guid speciesId) => irrelevantSpecies.Contains((questionId, speciesId));

    /// <summary>Builds the URL a left-nav section link opens. Legacy <c>ProfileSectionLinks</c> always opens the
    /// section's Questions tab, whichever tab is showing.</summary>
    /// <param name="sectionId">The section.</param>
    /// <returns>The section's Questions page URL.</returns>
    public string? BuildSectionUrl(Guid sectionId) =>
        Url.Page(ProfileSectionTabs.PagePath(ProfileSectionTab.Questions), BuildRouteValues(sectionId));

    /// <summary>Builds the URL a previous/next pagination link opens. Legacy <c>SectionPagination.TargetUrl</c> keeps
    /// the user on the tab they are on.</summary>
    /// <param name="sectionId">The section.</param>
    /// <returns>The same tab's page URL for that section.</returns>
    public string? BuildPaginationUrl(Guid sectionId) =>
        Url.Page(ProfileSectionTabs.PagePath(ActiveTab), BuildRouteValues(sectionId));

    /// <summary>Builds the URL that downloads the print version of the profile, which the legacy page opened with
    /// <c>window.open('ShowProfilePrintVersion.aspx?...')</c>.</summary>
    /// <param name="sectionId">The one section to print, or <see langword="null"/> to print the full profile.</param>
    /// <returns>The print page URL.</returns>
    public string? BuildPrintUrl(Guid? sectionId = null) =>
        this.BuildPrintVersionUrl(ProfileId, sectionId, ProfileVersionId);

    /// <summary>Builds the URL that downloads one of the summary reports of the profile's current draft, which the legacy page opened
    /// as <c>ShowDraftSummaryProfileReport.aspx</c> or <c>ShowDraftSummaryPrioritisationReport.aspx</c>.</summary>
    /// <param name="report">The report to download.</param>
    /// <returns>The report page URL.</returns>
    public string? BuildSummaryReportUrl(DraftSummaryReport report) =>
        this.BuildSummaryReportUrl(ProfileId, report);

    /// <summary>Builds the tab strip for the selected section.</summary>
    /// <param name="submitHandler">When set, tabs post to this page handler (which receives the tab's name in
    /// <c>tab</c>) instead of being plain links, so the page can save before navigating.</param>
    /// <param name="panelId">The id of the panel holding the active tab's content.</param>
    /// <returns>The visible tabs with the active one marked.</returns>
    public ProfileSectionTabsViewModel BuildTabs(string? submitHandler = null, string? panelId = null)
    {
        var section = CurrentSection ?? throw new InvalidOperationException("The tab strip needs a selected section.");

        var tabs = ProfileSectionTabs.VisibleTabs(CanViewReviewComments, CanViewAllRevisionDates, CanViewContributions)
            .Select(tab => new ProfileSectionTabItem(
                tab,
                tab == ProfileSectionTab.Questions ? ProfileSectionTabs.FormatShortName(section.ShortName) : ProfileSectionTabs.Text(tab),
                Url.Page(ProfileSectionTabs.PagePath(tab), BuildRouteValues(section.Id)),
                tab == ActiveTab))
            .ToList();

        var submitUrl = submitHandler is null
            ? null
            : Url.Page(ProfileSectionTabs.PagePath(ActiveTab), submitHandler, BuildRouteValues(section.Id));

        return new ProfileSectionTabsViewModel(tabs, submitUrl, panelId);
    }

    /// <summary>Builds the route values of a link to a tab or section of this profile, with the version being browsed when the user
    /// asked for one.</summary>
    /// <param name="sectionId">The section, or <see langword="null"/> for none.</param>
    /// <param name="values">Any other route values, or <see langword="null"/>.</param>
    /// <returns>The route values.</returns>
    protected internal RouteValueDictionary BuildRouteValues(Guid? sectionId, object? values = null)
    {
        var routeValues = new RouteValueDictionary { ["profileId"] = ProfileId, ["section"] = sectionId };

        foreach (var (key, value) in new RouteValueDictionary(values))
        {
            routeValues[key] = value;
        }

        if (ProfileVersionId is { } profileVersionId)
        {
            routeValues["profileVersionId"] = profileVersionId;
        }

        return routeValues;
    }

    /// <summary>
    /// Loads what every tab needs: the profile, its flags, the sections, the selected section and every section's
    /// validation status. Sets <see cref="HasError"/> when the profile cannot be loaded and <see cref="HasNoVersion"/>
    /// when it has no version; callers check <see cref="IsReady"/> before loading their own content.
    /// </summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns><see cref="NotFound()"/> when the profile does not exist, a redirect to the Application error page when CDC.Api refuses
    /// the user the profile; otherwise <see langword="null"/>.</returns>
    protected async Task<IActionResult?> LoadProfileContextAsync(CancellationToken cancellationToken)
    {
        try
        {
            var profile = await apiClient.GetManageProfileAsync(ProfileId, ProfileVersionId, cancellationToken);

            if (profile is null)
            {
                return NotFound();
            }

            ApplyProfileFlags(profile);

            var metadata = await profileSectionsApiService.GetProfileQuestionnaireMetadataAsync(cancellationToken);
            Sections = metadata.Sections;

            if (Sections.Count == 0)
            {
                return null;
            }

            CurrentSection = (Section.HasValue ? Sections.FirstOrDefault(s => s.Id == Section.Value) : null) ?? Sections[0];
            CanEditProfileSection = CanEditSection(profile, CurrentSection.Id);
            var currentIndex = Sections.ToList().IndexOf(CurrentSection);
            PreviousSection = currentIndex > 0 ? Sections[currentIndex - 1] : null;
            NextSection = currentIndex < Sections.Count - 1 ? Sections[currentIndex + 1] : null;

            if (profile.CurrentProfileVersionId == Guid.Empty)
            {
                HasNoVersion = true;
                return null;
            }

            CurrentProfileVersionId = profile.CurrentProfileVersionId;
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Forbidden)
        {
            return RedirectToAccessRefusedPage();
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            logger.ProfilePageLoadFailed(exception, ProfileId);
            HasError = true;
            return null;
        }

        await RefreshValidationStatusAsync(cancellationToken);

        return null;
    }

    /// <summary>
    /// Sends the user to the Application error page, as the legacy site did when a <c>SecurityException</c> said they may not read
    /// the profile data. The page is also marked as failed, so a handler that carries on after loading (a POST) shows the load
    /// error rather than a half-empty page.
    /// </summary>
    /// <returns>The redirect to the Application error page.</returns>
    protected IActionResult RedirectToAccessRefusedPage()
    {
        logger.ProfileAccessRefused(ProfileId);
        HasError = true;

        return ApplicationErrorModel.RedirectFrom(this, AccessRefusedErrorType, AccessRefusedDetails);
    }

    private void ApplyProfileFlags(ManageProfileViewModel profile)
    {
        ProfileTitle = profile.FullTitle;
        VersionInfo = profile.CurrentVersionDisplay;
        CanPrintProfileSection = profile.CanPrintProfileSection;
        CanViewProfileReports = profile.CanViewProfileReports;
        CanEditProfileSection = profile.CanEditProfileSection;
        CanEditAuthorReviewDates = profile.CanEditAuthorReviewDates;
        CanEditVaReviewDates = profile.CanEditVaReviewDates;
        CanEditPolicyReviewDates = profile.CanEditPolicyReviewDates;
        CanAddReviewComments = profile.CanAddReviewComments;
        CanViewNotes = profile.CanViewNotes;
        CanClearProfileSection = profile.CanClearProfileSection;
        IsWhatIfScenario = profile.IsWhatIfScenario;
        CanViewReviewComments = profile.CanViewReviewComments;
        CanViewContributions = profile.CanViewContributions;
        CanViewAllRevisionDates = profile.CanViewAllRevisionDates;
        CanPublishPublic = profile.LinkVisibility.CanPublishPublic;
        CanPublishDefranetOnly = profile.LinkVisibility.CanPublishDefranetOnly;
    }

    /// <summary>Whether the user may edit one section. A profile editor may edit every section; an author only the sections
    /// assigned to them, which CDC.Api lists in <see cref="ManageProfileContract.EditableSectionIds"/>. A list that is empty
    /// places no limit on the sections, as for the editor.</summary>
    private static bool CanEditSection(ManageProfileViewModel profile, Guid sectionId) =>
        profile.CanEditProfileSection
        && (profile.CanEditAllSections || profile.EditableSectionIds.Count == 0 || profile.EditableSectionIds.Contains(sectionId));

    /// <summary>Loads every section's validation status, resiliently: a failure degrades to no icons rather than
    /// failing the page. Pages call it again after saving or clearing, so the icons never show a stale result.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    protected async Task RefreshValidationStatusAsync(CancellationToken cancellationToken)
    {
        try
        {
            var validationStatus = await profileSectionsApiService.GetProfileVersionValidationStatusAsync(CurrentProfileVersionId, cancellationToken);
            SectionValidationStatus = validationStatus.Sections.ToDictionary(section => section.ProfileSectionId, section => section.IsValid);
            invalidQuestionIds =
            [
                .. validationStatus.Sections
                    .Where(section => section.ProfileSectionId == CurrentSection?.Id)
                    .SelectMany(section => section.InvalidQuestionIds)
            ];
            irrelevantQuestionIds =
            [
                .. validationStatus.Sections
                    .Where(section => section.ProfileSectionId == CurrentSection?.Id)
                    .SelectMany(section => section.IrrelevantQuestionIds)
            ];
            irrelevantSpecies =
            [
                .. validationStatus.Sections
                    .Where(section => section.ProfileSectionId == CurrentSection?.Id)
                    .SelectMany(section => section.IrrelevantSpecies)
                    .Select(item => (item.QuestionId, item.SpeciesId))
            ];
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or NotSupportedException)
        {
            logger.ProfileSectionValidationStatusLoadFailed(exception, ProfileId);
            SectionValidationStatus = new Dictionary<Guid, bool>();
            invalidQuestionIds = [];
            irrelevantQuestionIds = [];
            irrelevantSpecies = [];
        }
    }
}
