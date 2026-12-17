using System.Text.RegularExpressions;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using CDC.Web.Tests.Pages;
using CDC.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDC.Web.Tests.Integration;

// The default WebApplicationFactory<Program> has no live CDC.Api, so the search results partial
// only ever renders its empty-results path. This swaps in fakes with real data so the results
// table (and its version-history rendering) actually executes. Uses CdcWebTestFactory (not the
// plain WebApplicationFactory<Program>) since this route requires authentication, and signs in
// via the test-only endpoint before the actual request.
public class SurveillanceProfilesSearchIntegrationTests
{
    private static readonly Guid ProfileId = Guid.Parse("6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f");
    private static readonly Guid VersionId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ScenarioId = Guid.Parse("77777777-7777-7777-7777-777777777777");

    private static readonly IReadOnlyList<ProfileSearchResultDto> SearchResults =
    [
        new ProfileSearchResultDto
        {
            Id = ProfileId,
            Title = "Bovine tuberculosis",
            Status = "Published",
            CreatedAtUtc = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            ModifiedAtUtc = new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc),
            IsPublic = true,
            AffectedSpecies = ["Cattle"],
            PublishedVersions =
            [
                new ProfileHistoryItemDto
                {
                    VersionId = VersionId,
                    VersionNumber = 1,
                    Title = "Bovine tuberculosis",
                    CreatedAtUtc = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    IsScenario = false
                }
            ],
            DraftVersions = [],
            WhatIfScenarios = []
        }
    ];

    [Fact]
    public async Task Search_RendersResultsPartial_ForAjaxRequest()
    {
        using var factory = new CdcWebTestFactory().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IApiClient>();
                services.AddSingleton<IApiClient>(new FakeApiClient(SearchResults));
                services.RemoveAll<ISpeciesApiService>();
                services.AddSingleton<ISpeciesApiService>(new FakeSpeciesApiService([]));
            }));
        var client = factory.CreateClient();
        await client.GetAsync(CdcWebTestFactory.TestSignInPath);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/SurveillanceProfiles/Search");
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode);
        Assert.Contains("Bovine tuberculosis", body);
    }

    // Legacy Search.aspx showed "Edit Title" only when Profile.CanEditProfile(); the page refuses everyone else.
    [Fact]
    public async Task Search_ShowsTheEditTitleLink_ToAProfileEditor()
    {
        var body = await GetResultsPartialAsync(isProfileEditor: true, isPolicyProfileUser: false);

        Assert.Contains($"href=\"/SurveillanceProfiles/EditProfileTitle/{ProfileId}\">Edit Title<span class=\"govuk-visually-hidden\"> for Bovine tuberculosis</span></a>", body);
        Assert.Contains(">Manage<span class=\"govuk-visually-hidden\"> for Bovine tuberculosis</span></a>", body);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Search_HidesTheEditTitleLink_FromAUserWhoMayNotEditAProfile(bool isProfileEditor, bool isPolicyProfileUser)
    {
        var body = await GetResultsPartialAsync(isProfileEditor, isPolicyProfileUser);

        Assert.Contains("Bovine tuberculosis", body);
        Assert.DoesNotContain("Edit Title", body);
        Assert.DoesNotContain("EditProfileTitle", body);
        Assert.DoesNotContain(">Manage<", body);
    }

    // Legacy showed Clone profile and Clone scenario only to a user who may create a profile, on the card and on every version row.
    [Fact]
    public async Task Search_ShowsTheCloneLinks_ToAProfileEditor()
    {
        var body = await GetResultsPartialAsync(isProfileEditor: true, isPolicyProfileUser: false);

        Assert.Equal(2, Regex.Count(body, ">Clone profile<span", RegexOptions.None, TimeSpan.FromSeconds(5)));
        Assert.Equal(2, Regex.Count(body, ">Clone scenario<span", RegexOptions.None, TimeSpan.FromSeconds(5)));
    }

    // The same link text repeats on every card, so each link names the profile and version it acts on for assistive technology (WCAG 2.4.4).
    [Fact]
    public async Task Search_NamesTheProfileAndVersion_InEveryRepeatedLink()
    {
        var body = await GetResultsPartialAsync(isProfileEditor: true, isPolicyProfileUser: false);

        Assert.Contains("Browse profile<span class=\"govuk-visually-hidden\"> for Bovine tuberculosis, Published version", body);
        Assert.Contains("Clone profile<span class=\"govuk-visually-hidden\"> for Bovine tuberculosis, Published version", body);
        Assert.Contains("View reports<span class=\"govuk-visually-hidden\"> for Bovine tuberculosis, Published version", body);
        Assert.DoesNotContain("a11y-for", body);
    }

    // Legacy sent every Clone profile link - the card's and each version row's, on the Published and the Draft card - to
    // ProfileProperties.aspx with the version to clone as CloneProfileVersionId, and no Scenario.
    [Fact]
    public async Task Search_SendsEveryCloneProfileLinkToProfileProperties_NamingTheVersionToClone()
    {
        var (body, clonedVersions) = await GetCloneLinkResultsAsync();

        Assert.Equal(clonedVersions.Select(CloneProfileUrl), LinkTargets(body, "Clone profile"));
    }

    // The same links with Scenario=1, as legacy sent every Clone scenario link.
    [Fact]
    public async Task Search_SendsEveryCloneScenarioLinkToProfileProperties_NamingTheVersionToCloneAndScenarioOne()
    {
        var (body, clonedVersions) = await GetCloneLinkResultsAsync();

        Assert.Equal(clonedVersions.Select(CloneScenarioUrl), LinkTargets(body, "Clone scenario"));
    }

    private static string CloneProfileUrl(Guid versionId) =>
        $"/SurveillanceProfiles/ProfileProperties?cloneProfileVersionId={versionId}";

    private static string CloneScenarioUrl(Guid versionId) =>
        $"/SurveillanceProfiles/ProfileProperties?cloneProfileVersionId={versionId}&amp;scenario=1";

    private static List<string> LinkTargets(string body, string linkText) =>
        [.. Regex.Matches(body, $"href=\"([^\"]+)\">{linkText}<span class=\"govuk-visually-hidden\">[^<]*</span></a>", RegexOptions.None, TimeSpan.FromSeconds(5)).Select(match => match.Groups[1].Value)];

    // A profile with two Published versions and one Draft. Each card names its current version first, then every version of its
    // history, newest first, so the versions the Clone links name run: Published card, its rows, Draft card, its rows.
    private static async Task<(string Body, Guid[] ClonedVersions)> GetCloneLinkResultsAsync()
    {
        var olderVersionId = Guid.NewGuid();
        var draftVersionId = Guid.NewGuid();
        var published = SearchResults[0].PublishedVersions[0];
        var results = new[]
        {
            SearchResults[0] with
            {
                PublishedVersions = [published with { VersionNumber = 2 }, published with { VersionId = olderVersionId }],
                DraftVersions = [published with { VersionId = draftVersionId, VersionNumber = 3 }]
            }
        };
        Guid[] clonedVersions = [VersionId, VersionId, olderVersionId, draftVersionId, draftVersionId];

        return (await GetResultsPartialAsync(results, "?DisplayPublished=true&DisplayDraft=true"), clonedVersions);
    }

    // As legacy ShowPublic and ShowPublicValue did, "(Public)" follows the dates of the current version and of each previous
    // version allowed public access, and of no other.
    [Fact]
    public async Task Search_ShowsPublic_AfterTheDatesOfEachVersionAllowedPublicAccess()
    {
        var published = SearchResults[0].PublishedVersions[0];
        var results = new[]
        {
            SearchResults[0] with
            {
                PublishedVersions =
                [
                    published with { VersionNumber = 3, IsPublic = true, CreatedAtUtc = new DateTime(2025, 3, 1, 0, 0, 0, DateTimeKind.Utc) },
                    published with { VersionId = Guid.NewGuid(), VersionNumber = 2, IsPublic = true, CreatedAtUtc = new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc), EffectiveToUtc = new DateTime(2025, 3, 1, 0, 0, 0, DateTimeKind.Utc) },
                    published with { VersionId = Guid.NewGuid(), VersionNumber = 1, IsPublic = false, EffectiveToUtc = new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc) }
                ]
            }
        };

        var body = await GetResultsPartialAsync(results, "?DisplayPublished=true");

        Assert.Matches("<strong id=\"current-version-[^\"]+\">Published current version: 3\\.0</strong>\\s*<span class=\"govuk-!-margin-left-2\">01/03/2025</span> -\\s*<span>\\(Public\\)</span>", body);
        Assert.Contains("<span class=\"app-profile-card__version-dates\">01/06/2024 - 01/03/2025 (Public)</span>", body);
        Assert.Contains("<span class=\"app-profile-card__version-dates\">01/01/2024 - 01/06/2024</span>", body);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Search_HidesTheCloneLinks_FromAUserWhoMayNotCreateAProfile(bool isProfileEditor, bool isPolicyProfileUser)
    {
        var body = await GetResultsPartialAsync(isProfileEditor, isPolicyProfileUser);

        AssertNoCloneLinksButBrowseProfileRemains(body);
    }

    [Fact]
    public async Task Search_HidesTheCloneLinks_FromAnExternalUser()
    {
        using var factory = CreateFactory(SearchResults);
        var client = await factory.SignedInExternalClientAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/SurveillanceProfiles/Search");
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        var response = await client.SendAsync(request);

        Assert.True(response.IsSuccessStatusCode);
        AssertNoCloneLinksButBrowseProfileRemains(await response.Content.ReadAsStringAsync());
    }

    private static void AssertNoCloneLinksButBrowseProfileRemains(string body)
    {
        Assert.Contains("Bovine tuberculosis", body);
        Assert.DoesNotContain("Clone profile", body);
        Assert.DoesNotContain("Clone scenario", body);
        Assert.Contains(">Browse profile<span", body);
    }

    // Legacy named the version in every "Browse profile" link, and listed every draft to every user: opening one the user holds no
    // role on is what is refused, so the links of the draft cards have to say which draft they mean.
    [Fact]
    public async Task Search_NamesTheVersionInEveryBrowseProfileLink_OnThePublishedAndTheDraftCardOfAnExternalUser()
    {
        var draftVersionId = Guid.NewGuid();
        var draft = new ProfileHistoryItemDto
        {
            VersionId = draftVersionId,
            VersionNumber = 2,
            Title = "Bovine tuberculosis",
            CreatedAtUtc = new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            IsScenario = false
        };
        using var factory = CreateFactory([SearchResults[0] with { DraftVersions = [draft] }]);
        var client = await factory.SignedInExternalClientAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/SurveillanceProfiles/Search?DisplayPublished=true&DisplayDraft=true");
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.IsSuccessStatusCode);
        var browseLinks = Regex.Matches(body, "href=\"([^\"]+)\">Browse profile<span class=\"govuk-visually-hidden\">[^<]*</span></a>", RegexOptions.None, TimeSpan.FromSeconds(5))
            .Select(match => match.Groups[1].Value)
            .ToList();
        var browsePath = $"/SurveillanceProfiles/EditProfileQuestions/{ProfileId}";
        Assert.Equal(4, browseLinks.Count);
        Assert.Equal(2, browseLinks.Count(link => link == $"{browsePath}?profileVersionId={VersionId}"));
        Assert.Equal(2, browseLinks.Count(link => link == $"{browsePath}?profileVersionId={draftVersionId}"));
    }

    // The script submits the form for these links, so the address they carry cannot bring back a keyword cleared since the last search.
    [Fact]
    public async Task Search_MarksEveryLetterLinkAndPageLink_ForTheScriptToSubmitTheFilters()
    {
        var profiles = Enumerable.Range(1, 11)
            .Select(number => SearchResults[0] with { Id = Guid.NewGuid(), Title = $"Profile {number:00}" })
            .ToList();
        using var factory = CreateFactory(profiles);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.Contains("data-app-search-letter=\"All\"", page);
        Assert.All("ABCDEFGHIJKLMNOPQRSTUVWXYZ", letter => Assert.Contains($"data-app-search-letter=\"{letter}\"", page));
        Assert.Contains("<input type=\"hidden\" id=\"PageNumber\" name=\"PageNumber\" value=\"1\" form=\"search-form\" />", page);
        Assert.Contains("aria-label=\"Page 1\" aria-current=\"page\" data-app-page=\"1\"", page);
        Assert.Contains("rel=\"next\" data-app-page=\"2\"", page);
    }

    // The Design System lists the first and last pages and the current page with its neighbours, with an ellipsis for pages left out.
    [Fact]
    public async Task Search_ListsAWindowOfPagesWithEllipses_WhenThereAreManyPages()
    {
        var profiles = Enumerable.Range(1, 1000)
            .Select(number => SearchResults[0] with { Id = Guid.NewGuid(), Title = $"Profile {number:0000}" })
            .ToList();
        using var factory = CreateFactory(profiles);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search?PageNumber=5");

        Assert.Equal(["1", "&ctdot;", "4", "5", "6", "&ctdot;", "100"], PaginationListItems(page));
        Assert.Contains("<nav class=\"govuk-pagination\" aria-label=\"Search results pages\">", page);
        Assert.Contains("govuk-pagination__item govuk-pagination__item--current\">", page);
        Assert.Contains("rel=\"prev\"", page);
        Assert.Contains("rel=\"next\"", page);
        Assert.Contains("Previous<span class=\"govuk-visually-hidden\"> page</span>", page);
        Assert.Contains("Next<span class=\"govuk-visually-hidden\"> page</span>", page);
    }

    // As in the legacy page, "Sort by:" sits beside its dropdown, and "Items per page" is only as wide as its numbers.
    [Fact]
    public async Task Search_PutsSortByBesideItsDropdown_AndKeepsItemsPerPageCompact()
    {
        using var factory = CreateFactory(SearchResults);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search?PageNumber=1");

        Assert.Matches("<div class=\"govuk-form-group govuk-!-margin-bottom-0 app-label-select-inline\">\\s*<label class=\"govuk-label\" for=\"SortBy\">Sort by:</label>", page);
        Assert.Contains("<select class=\"govuk-select app-page-size-select\" id=\"PageSize\" name=\"PageSize\"", page);
    }

    // The Design System shows no previous link on the first page and no next link on the last page.
    [Theory]
    [InlineData(1, "rel=\"prev\"", "rel=\"next\"")]
    [InlineData(2, "rel=\"next\"", "rel=\"prev\"")]
    public async Task Search_OmitsThePreviousLinkOnTheFirstPage_AndTheNextLinkOnTheLast(int pageNumber, string missingLink, string presentLink)
    {
        var profiles = Enumerable.Range(1, 11)
            .Select(number => SearchResults[0] with { Id = Guid.NewGuid(), Title = $"Profile {number:00}" })
            .ToList();
        using var factory = CreateFactory(profiles);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync($"/SurveillanceProfiles/Search?PageNumber={pageNumber}");

        Assert.DoesNotContain(missingLink, page);
        Assert.Contains(presentLink, page);
    }

    [Fact]
    public async Task Search_ShowsNoPagination_WhenThereIsOnlyOnePage()
    {
        using var factory = CreateFactory(SearchResults);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.DoesNotContain("govuk-pagination", page);
    }

    // The legacy page kept the Display checkboxes and the letter in the session, so a link back to the page - the breadcrumb
    // of Browse profile, or the menu - found them as the user had left them.
    [Fact]
    public async Task Search_ShowsTheFiltersLastChosen_OnComingBackToThePageWithNoneInTheAddress()
    {
        using var factory = CreateFactory(SearchResults);
        var client = await factory.SignedInClientAsync();
        await client.GetStringAsync("/SurveillanceProfiles/Search?DisplayPublished=false&DisplayDraft=true&DisplayScenarios=true&SelectedLetter=B");

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.False(IsChecked(page, "DisplayPublished"));
        Assert.True(IsChecked(page, "DisplayDraft"));
        Assert.True(IsChecked(page, "DisplayScenarios"));
        Assert.Contains("<input type=\"hidden\" name=\"SelectedLetter\" value=\"B\" />", page);
    }

    // A change to a checkbox refreshes the results in the background, and that request is what tells the server about it.
    [Fact]
    public async Task Search_ShowsTheFiltersOfTheLastResultsRefresh_OnComingBackToThePage()
    {
        using var factory = CreateFactory(SearchResults);
        var client = await factory.SignedInClientAsync();
        using var refresh = new HttpRequestMessage(
            HttpMethod.Get, "/SurveillanceProfiles/Search?DisplayPublished=true&DisplayDraft=true&DisplayScenarios=false&SelectedLetter=All");
        refresh.Headers.Add("X-Requested-With", "XMLHttpRequest");
        Assert.True((await client.SendAsync(refresh)).IsSuccessStatusCode);

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.True(IsChecked(page, "DisplayPublished"));
        Assert.True(IsChecked(page, "DisplayDraft"));
        Assert.False(IsChecked(page, "DisplayScenarios"));
    }

    [Fact]
    public async Task Search_ShowsTheDefaultFilters_ToAUserWhoHasChosenNone()
    {
        using var factory = CreateFactory(SearchResults);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.True(IsChecked(page, "DisplayPublished"));
        Assert.False(IsChecked(page, "DisplayDraft"));
        Assert.False(IsChecked(page, "DisplayScenarios"));
        Assert.Contains("<input type=\"hidden\" name=\"SelectedLetter\" value=\"All\" />", page);
    }

    // Legacy showed "Display my own profiles only" below the Scenarios checkbox, to a user who is a contributor or a reviewer of a profile.
    [Fact]
    public async Task Search_OffersTheMyProfilesCheckboxBelowTheScenariosCheckbox_ToAUserWhoMayFilterToTheirOwnProfiles()
    {
        using var factory = CreateFactory(new FakeApiClient(SearchResults, canFilterToMyProfiles: true));
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.Contains("id=\"DisplayMyProfiles\" name=\"DisplayMyProfiles\" type=\"checkbox\" value=\"true\" data-app-search-auto-refresh", page);
        Assert.True(Regex.IsMatch(
            page, "<label[^>]* for=\"DisplayMyProfiles\">\\s*Display my own profiles only\\s*</label>", RegexOptions.None, TimeSpan.FromSeconds(5)));
        Assert.Contains("<input type=\"hidden\" name=\"DisplayMyProfiles\" value=\"false\" />", page);
        Assert.False(IsChecked(page, "DisplayMyProfiles"));
        Assert.True(page.IndexOf("id=\"DisplayMyProfiles\"", StringComparison.Ordinal) > page.IndexOf("id=\"DisplayScenarios\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Search_DoesNotOfferTheMyProfilesCheckbox_ToAUserWhoIsNotAContributorOrReviewerOfAnyProfile()
    {
        using var factory = CreateFactory(SearchResults);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.Contains("id=\"DisplayScenarios\"", page);
        Assert.DoesNotContain("Display my own profiles only", page);
        Assert.DoesNotContain("id=\"DisplayMyProfiles\"", page);
        Assert.DoesNotContain("name=\"DisplayMyProfiles\"", page);
    }

    // The checkbox is submitted with the hidden false that follows it, as the other Display checkboxes are, and only a ticked box asks for the user's own profiles.
    [Theory]
    [InlineData("?DisplayMyProfiles=true&DisplayMyProfiles=false", true)]
    [InlineData("?DisplayMyProfiles=false", false)]
    [InlineData("", false)]
    public async Task Search_AsksForOnlyTheUsersOwnProfiles_OnlyWhenTheCheckboxIsTicked(string query, bool expected)
    {
        var apiClient = new FakeApiClient(SearchResults, canFilterToMyProfiles: true);
        using var factory = CreateFactory(apiClient);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync($"/SurveillanceProfiles/Search{query}");

        Assert.Equal(expected, apiClient.LastSearchDisplayMyProfiles);
        Assert.Equal(expected, IsChecked(page, "DisplayMyProfiles"));
    }

    // A change to the checkbox refreshes the results in the background, and that request is what carries the choice to the search.
    [Fact]
    public async Task Search_SendsTheMyProfilesChoiceToTheSearch_WhenTheResultsAreRefreshedInTheBackground()
    {
        var apiClient = new FakeApiClient(SearchResults, canFilterToMyProfiles: true);
        using var factory = CreateFactory(apiClient);
        var client = await factory.SignedInClientAsync();
        using var refresh = new HttpRequestMessage(HttpMethod.Get, "/SurveillanceProfiles/Search?DisplayMyProfiles=true&DisplayMyProfiles=false");
        refresh.Headers.Add("X-Requested-With", "XMLHttpRequest");

        var response = await client.SendAsync(refresh);

        Assert.True(response.IsSuccessStatusCode);
        Assert.True(apiClient.LastSearchDisplayMyProfiles);
        Assert.Contains("Bovine tuberculosis", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Search_ShowsTheMyProfilesChoiceLastMade_OnComingBackToThePageWithNoneInTheAddress()
    {
        using var factory = CreateFactory(new FakeApiClient(SearchResults, canFilterToMyProfiles: true));
        var client = await factory.SignedInClientAsync();
        await client.GetStringAsync("/SurveillanceProfiles/Search?DisplayMyProfiles=true&DisplayMyProfiles=false");

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.True(IsChecked(page, "DisplayMyProfiles"));
    }

    // The filters live in the user's own session, so what one user chose is not what another finds.
    [Fact]
    public async Task Search_DoesNotShowTheFiltersOfOneUser_ToAnother()
    {
        using var factory = CreateFactory(SearchResults);
        var firstUser = await factory.SignedInClientAsync();
        await firstUser.GetStringAsync("/SurveillanceProfiles/Search?DisplayPublished=false&DisplayDraft=true");
        var secondUser = await factory.SignedInClientAsync();

        var page = await secondUser.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.True(IsChecked(page, "DisplayPublished"));
        Assert.False(IsChecked(page, "DisplayDraft"));
    }

    // The legacy species selector opened every branch and offered "Close all"; closing and reopening are the tree script's job.
    [Fact]
    public async Task Search_ShowsTheSpeciesFilterFullyExpanded_WithTheToggleOfferingToCloseAll()
    {
        var animals = Guid.NewGuid();
        var cattle = Guid.NewGuid();
        IReadOnlyList<SpeciesDto> species =
        [
            new SpeciesDto { Id = animals, ParentId = Guid.Empty, Description = "Animals", IsActive = true, IsInUse = true },
            new SpeciesDto { Id = cattle, ParentId = animals, Description = "Cattle", IsActive = true, IsInUse = true },
            new SpeciesDto { Id = Guid.NewGuid(), ParentId = cattle, Description = "Dairy cattle", IsActive = true, IsInUse = true }
        ];
        using var factory = CreateFactory(SearchResults, species);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.Contains("data-app-tree-action=\"toggle-all\" aria-expanded=\"true\"", page);
        Assert.Contains("<span class=\"app-tree__toggle-all-text\">Close all</span>", page);
        Assert.DoesNotContain("Open all", page);
        Assert.Equal(3, Regex.Count(page, "class=\"app-tree__item\" data-app-tree-expanded=\"true\"", RegexOptions.None, TimeSpan.FromSeconds(5)));
        Assert.DoesNotContain("data-app-tree-expanded=\"false\"", page);
    }

    // Native <details> lets the browser announce expanded and collapsed itself, which Narrator did not do for script-driven buttons.
    [Fact]
    public async Task Search_OffersTheSpeciesAndMoreFiltersToggles_AsClosedDetailsWithTheirContentInside()
    {
        using var factory = CreateFactory(SearchResults, []);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync("/SurveillanceProfiles/Search");

        Assert.Contains("<span class=\"app-disclosure__closed\">Show filter by affected species</span>", page);
        Assert.Contains("<span class=\"app-disclosure__open\">Hide filter by affected species</span>", page);
        Assert.Contains("<span class=\"app-disclosure__closed\">More filters</span>", page);
        Assert.Contains("<span class=\"app-disclosure__open\">Hide filters</span>", page);
        Assert.Matches("<details class=\"govuk-form-group[^>]*app-species-filter\">\\s*<summary", page);
        Assert.Matches("<details class=\"app-filters\">\\s*<summary", page);
        Assert.DoesNotContain("<details open", page);
        Assert.DoesNotContain("data-app-filters-toggle-link", page);
        Assert.DoesNotContain("js/filters-toggle.js", page);
    }

    private static bool IsChecked(string page, string checkboxId) =>
        Regex.IsMatch(page, $"<input[^>]* id=\"{checkboxId}\"[^>]* checked", RegexOptions.None, TimeSpan.FromSeconds(5));

    private static List<string> PaginationListItems(string html)
    {
        var list = Regex.Match(html, "<ul class=\"govuk-pagination__list\">(.*?)</ul>", RegexOptions.Singleline).Groups[1].Value;

        return [.. Regex.Matches(list, "<li class=\"govuk-pagination__item[^\"]*\">(.*?)</li>", RegexOptions.Singleline)
            .Select(item => Regex.Replace(item.Groups[1].Value, "<[^>]+>", string.Empty).Trim())];
    }

    // Legacy listed every scenario under its own title with its own Manage link, and moved those links out of the profile header.
    [Fact]
    public async Task Search_WithScenariosDisplayed_ListsEachScenarioUnderItsTitle_WithItsOwnManageLink()
    {
        var body = await GetResultsPartialAsync(
            ResultsWithAScenario(), "?DisplayPublished=true&DisplayDraft=true&DisplayScenarios=true");

        Assert.Contains(">Current situation</h4>", body);
        Assert.Contains(">Wildlife scenario</h4>", body);
        Assert.Contains($"/SurveillanceProfiles/ManageProfile/{ProfileId}\">Manage<span class=\"govuk-visually-hidden\"> Current situation</span></a>", body);
        Assert.Contains($"/SurveillanceProfiles/ManageProfile/{ScenarioId}\">Manage<span class=\"govuk-visually-hidden\"> Wildlife scenario</span></a>", body);
        Assert.DoesNotContain("Manage<span class=\"govuk-visually-hidden\"> for ", body);
        Assert.Contains("EditProfileTitle", body);
    }

    [Fact]
    public async Task Search_WithoutScenariosDisplayed_KeepsManageInTheProfileHeader_AndListsNoScenarios()
    {
        var body = await GetResultsPartialAsync(ResultsWithAScenario(), "?DisplayPublished=true&DisplayDraft=true");

        Assert.Contains($"/SurveillanceProfiles/ManageProfile/{ProfileId}\">Manage<span class=\"govuk-visually-hidden\"> for Bovine tuberculosis</span></a>", body);
        Assert.DoesNotContain("</h4>", body);
        Assert.DoesNotContain("Wildlife scenario", body);
    }

    // The scenarios-only case is refused before the API is called, so no profile is listed.
    [Fact]
    public async Task Search_WithOnlyScenariosDisplayed_ListsNoProfiles()
    {
        var body = await GetResultsPartialAsync(
            ResultsWithAScenario(), "?DisplayPublished=false&DisplayDraft=false&DisplayScenarios=true");

        Assert.DoesNotContain("Bovine tuberculosis", body);
        Assert.DoesNotContain("Wildlife scenario", body);
    }

    // Legacy showed the published version's status on the Published card.
    [Fact]
    public async Task Search_ShowsTheProfileStatus_OnAPublishedCard()
    {
        var body = await GetResultsPartialAsync(SearchResults, "?DisplayPublished=true");

        Assert.Contains("Profile Status: Published</p>", body);
    }

    // Legacy showed the scenario's profile status and review on the Draft card even with no current draft version.
    [Fact]
    public async Task Search_ShowsTheProfileStatusAndReview_OnTheDraftCard_EvenWithoutACurrentDraftVersion()
    {
        var results = new[] { SearchResults[0] with { ProfileStatusName = "Active" } };

        var body = await GetResultsPartialAsync(results, "?DisplayPublished=false&DisplayDraft=true");

        Assert.Contains("Draft current version: (No current draft version)", body);
        Assert.Contains("Profile Status: Active</p>", body);
        Assert.Contains(">Review complete</p>", body);
    }

    [Fact]
    public async Task Search_ShowsNoneAsTheProfileStatus_WhenTheScenarioHasNone()
    {
        var body = await GetResultsPartialAsync(SearchResults, "?DisplayPublished=false&DisplayDraft=true");

        Assert.Contains("Profile Status: None</p>", body);
    }

    [Theory]
    [InlineData(2020, "Review overdue: 15/01/2020")]
    [InlineData(2099, "Next review: 15/01/2099")]
    public async Task Search_ShowsWhetherTheCurrentDraftsReviewIsOverdue(int year, string expected)
    {
        var draft = new ProfileHistoryItemDto
        {
            VersionId = Guid.NewGuid(),
            VersionNumber = 2,
            Title = "Bovine tuberculosis",
            CreatedAtUtc = new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc),
            IsScenario = false
        };
        var results = new[] { SearchResults[0] with { DraftVersions = [draft], NextReviewDate = new DateTime(year, 1, 15) } };

        var body = await GetResultsPartialAsync(results, "?DisplayPublished=false&DisplayDraft=true");

        Assert.Contains($">{expected}</p>", body);
    }

    [Fact]
    public async Task Search_WithScenariosDisplayed_ShowsEachScenariosOwnProfileStatus()
    {
        var results = ResultsWithAScenario();
        var scenario = results[0].WhatIfScenarios[0] with { ProfileStatusName = "Under review", ReviewIncomplete = true };
        results = [results[0] with { ProfileStatusName = "Active", WhatIfScenarios = [scenario] }];

        var body = await GetResultsPartialAsync(results, "?DisplayPublished=true&DisplayDraft=true&DisplayScenarios=true");

        Assert.Contains("Profile Status: Active</p>", body);
        Assert.Contains("Profile Status: Under review</p>", body);
        Assert.Contains(">Review incomplete</p>", body);
    }

    private static IReadOnlyList<ProfileSearchResultDto> ResultsWithAScenario() =>
    [
        SearchResults[0] with
        {
            ScenarioTitle = "Current situation",
            WhatIfScenarios =
            [
                new ProfileScenarioDto
                {
                    ScenarioId = ScenarioId,
                    ScenarioTitle = "Wildlife scenario",
                    PublishedVersions = [],
                    DraftVersions =
                    [
                        new ProfileHistoryItemDto
                        {
                            VersionId = Guid.NewGuid(),
                            VersionNumber = 1,
                            Title = "Bovine tuberculosis",
                            CreatedAtUtc = new DateTime(2024, 3, 1, 0, 0, 0, DateTimeKind.Utc),
                            IsScenario = true
                        }
                    ]
                }
            ]
        }
    ];

    private static async Task<string> GetResultsPartialAsync(IReadOnlyList<ProfileSearchResultDto> searchResults, string query)
    {
        using var factory = CreateFactory(searchResults);
        var client = await factory.SignedInClientWithPermissionsAsync(isProfileEditor: true, isPolicyProfileUser: false);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/SurveillanceProfiles/Search{query}");
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        var response = await client.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode);

        return await response.Content.ReadAsStringAsync();
    }

    private static WebApplicationFactory<Program> CreateFactory(IReadOnlyList<ProfileSearchResultDto> searchResults, IReadOnlyList<SpeciesDto>? species = null) =>
        CreateFactory(new FakeApiClient(searchResults), species);

    private static WebApplicationFactory<Program> CreateFactory(FakeApiClient apiClient, IReadOnlyList<SpeciesDto>? species = null) =>
        new CdcWebTestFactory().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IApiClient>();
                services.AddSingleton<IApiClient>(apiClient);
                services.RemoveAll<ISpeciesApiService>();
                services.AddSingleton<ISpeciesApiService>(new FakeSpeciesApiService(species ?? []));
            }));

    private static async Task<string> GetResultsPartialAsync(bool isProfileEditor, bool isPolicyProfileUser)
    {
        using var factory = CreateFactory(SearchResults);
        var client = await factory.SignedInClientWithPermissionsAsync(isProfileEditor, isPolicyProfileUser);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/SurveillanceProfiles/Search");
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");

        var response = await client.SendAsync(request);
        Assert.True(response.IsSuccessStatusCode);

        return await response.Content.ReadAsStringAsync();
    }
}
