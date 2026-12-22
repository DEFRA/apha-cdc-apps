using System.Net;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using CDC.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace CDC.Web.Tests.Integration;

// AddCidmAuthentication() requires Cidm config to be present for host startup validation, so this
// uses CdcWebTestFactory (not the plain WebApplicationFactory<Program>) even for routes unrelated to auth.
public class LandingPageSmokeTests : IClassFixture<CdcWebTestFactory>
{
    private readonly CdcWebTestFactory _factory;

    public LandingPageSmokeTests(CdcWebTestFactory factory)
    {
        WebTestEnvironment.EnsureConfigured();
        _factory = factory;
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Landing/Error")]
    public async Task LandingRoutes_ReturnSuccess(string url)
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task QualityStatement_RequiresAuthentication()
    {
        var client = _factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/HelpSupport/QualityStatement");

        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }

    // Program.cs only registers the global exception handler middleware outside Development, so a
    // Development-environment test host (the default for every other test here) never exercises
    // that branch. A dedicated Production-environment host proves the app still starts and serves
    // requests with it registered.
    [Fact]
    public async Task LandingRoutes_ReturnSuccess_InProductionEnvironment()
    {
        await using var productionFactory = _factory.WithWebHostBuilder(builder => builder
            .UseEnvironment("Production")
            .UseSetting("Api:BaseUrl", "http://cdc-api.test"));
        var client = productionFactory.CreateClient();

        var response = await client.GetAsync("/Landing/Error");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The other ManageProfile smoke tests only exercise the error-state view (the real ApiClient
    // has no live CDC.Api to call in tests), so this fakes a successful response to render the
    // page's happy-path markup too.
    [Fact]
    public async Task ManageProfile_WithAProfile_RendersTheHappyPathView()
    {
        var profileId = Guid.NewGuid();
        await using var factory = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<IApiClient>(_ => new CDC.Web.Tests.Features.Landing.FakeApiClient(manageProfile: new ManageProfileViewModel
            {
                ProfileId = profileId,
                ProfileTitle = "Bovine Tuberculosis",
                ScenarioTitle = "Default Scenario",
                LatestPublishedVersionPublic = "Version 5",
                LatestPublishedVersionDefraNetOnly = "Version 7",
                LatestDraftVersion = "Version 8",
                ProfileStatus = "Draft"
            }))));
        var client = factory.CreateClient();
        var signIn = await client.GetAsync(CdcWebTestFactory.TestSignInPath);
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);

        var response = await client.GetAsync($"/SurveillanceProfiles/ManageProfile/{profileId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Bovine Tuberculosis", await response.Content.ReadAsStringAsync());
    }

    // The search filters are resubmitted via a background fetch that only wants the results
    // fragment re-rendered, not a full page reload - signalled by this header.
    [Fact]
    public async Task Search_WithAjaxHeader_ReturnsOnlyTheResultsPartial()
    {
        var client = _factory.CreateClient();
        var signIn = await client.GetAsync(CdcWebTestFactory.TestSignInPath);
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/SurveillanceProfiles/Search");
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

// These pages are business/admin functionality with no anonymous exemption - the app's default
// authorization policy (RequireAuthenticatedUser) must redirect anonymous requests to Entra ID
// (where a request with no session cookie is sent) rather than rendering them.
public class ProtectedPagesSmokeTests : IClassFixture<CdcWebTestFactory>
{
    private readonly CdcWebTestFactory _factory;

    public ProtectedPagesSmokeTests(CdcWebTestFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/Landing/Internal")]
    [InlineData("/SurveillanceProfiles/Search")]
    [InlineData("/DiseaseProfiles/Create")]
    [InlineData("/DiseaseProfiles/CompareVersions")]
    [InlineData("/SurveillanceProfiles/DiseaseReviews")]
    [InlineData("/Reports/General")]
    [InlineData("/SurveillanceProfiles/EditUserGuidance")]
    [InlineData("/Reports/DiseaseRanking")]
    [InlineData("/SpeciesData/Maintain")]
    [InlineData("/ViewSpeciesData")]
    [InlineData("/CrossProfileAdmin/CrossCuttingIssueScores")]
    [InlineData("/CrossProfileAdmin/PrioritisationVariables")]
    [InlineData("/CrossProfileAdmin/ReferenceData")]
    [InlineData("/HelpSupport/StaticReports")]
    [InlineData("/HelpSupport/StaticReports?UserManual=1")]
    [InlineData("/UserAdmin/ExternalUsers")]
    [InlineData("/UserAdmin/GlobalUsers")]
    [InlineData("/SurveillanceProfiles/PublishPublic/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/PublishDefranetOnly/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/ViewContributionsReport/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/CloneNewScenario/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/AllowPublicAccess/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/CreateNewDraftVersion/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/MaintainContributors/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/EditProperties/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/ManageProfile/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/EditProfileTitle/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/ProfileProperties")]
    [InlineData("/SurveillanceProfiles/ProfileProperties/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    public async Task ProtectedRoutes_Anonymous_RedirectToEntraRatherThanRenderingView(string url)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(CdcWebTestFactory.FakeEntraAuthorizationEndpoint, response.Headers.Location!.ToString());
    }

    [Theory]
    [InlineData("/Landing/Internal")]
    [InlineData("/SurveillanceProfiles/Search")]
    [InlineData("/DiseaseProfiles/Create")]
    [InlineData("/DiseaseProfiles/CompareVersions")]
    [InlineData("/SurveillanceProfiles/DiseaseReviews")]
    [InlineData("/Reports/General")]
    [InlineData("/SurveillanceProfiles/EditUserGuidance")]
    [InlineData("/Reports/DiseaseRanking")]
    [InlineData("/SpeciesData/Maintain")]
    [InlineData("/ViewSpeciesData")]
    [InlineData("/CrossProfileAdmin/CrossCuttingIssueScores")]
    [InlineData("/CrossProfileAdmin/PrioritisationVariables")]
    [InlineData("/CrossProfileAdmin/ReferenceData")]
    [InlineData("/HelpSupport/StaticReports")]
    [InlineData("/HelpSupport/StaticReports?UserManual=1")]
    [InlineData("/UserAdmin/ExternalUsers")]
    [InlineData("/UserAdmin/GlobalUsers")]
    [InlineData("/SurveillanceProfiles/PublishPublic/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/PublishDefranetOnly/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/CloneNewScenario/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/AllowPublicAccess/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/CreateNewDraftVersion/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/MaintainContributors/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/EditProperties/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/ManageProfile/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    [InlineData("/SurveillanceProfiles/EditProfileTitle/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f")]
    public async Task ProtectedRoutes_AuthenticatedSession_ReturnSuccess(string url)
    {
        var client = _factory.CreateClient();

        var signIn = await client.GetAsync(CdcWebTestFactory.TestSignInPath);
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Their pagination links reload a region in place (paged-region.js), so each page marks one even before it has rows to page.
    [Theory]
    [InlineData("/Reports/General", "general-reports-region")]
    [InlineData("/HelpSupport/StaticReports", "static-reports-region")]
    [InlineData("/UserAdmin/ExternalUsers", "external-users-region")]
    [InlineData("/UserAdmin/GlobalUsers", "global-users-region")]
    [InlineData("/SurveillanceProfiles/MaintainContributors/6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f", "contributors-region")]
    public async Task PagedPages_MarkTheRegionTheirPaginationReloads(string url, string regionId)
    {
        var client = _factory.CreateClient();

        var signIn = await client.GetAsync(CdcWebTestFactory.TestSignInPath);
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);

        var body = await client.GetStringAsync(url);

        PagedRegionAssert.IsMarked(body, regionId);
    }
}

// LandingController.External() now requires authentication - an anonymous request must be
// redirected to CIDM (the default Cookie scheme forwards the challenge to the "cidm" scheme), not
// rendered directly. Uses CdcWebTestFactory (not the plain WebApplicationFactory<Program> above)
// because AddCidmAuthentication() would otherwise attempt a real network discovery call at startup.
public class LandingExternalAuthSmokeTests : IClassFixture<CdcWebTestFactory>
{
    private readonly CdcWebTestFactory _factory;

    public LandingExternalAuthSmokeTests(CdcWebTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task External_Anonymous_RedirectsToCidmRatherThanRenderingView()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/Landing/External");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(CdcWebTestFactory.FakeAuthorizationEndpoint, response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task External_AuthenticatedSession_RendersSignedInView()
    {
        var client = _factory.CreateClient();

        var signIn = await client.GetAsync(CdcWebTestFactory.TestSignInPath);
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);

        var response = await client.GetAsync("/Landing/External");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The Help link used to sit between the Menu button and the menu it opens, so Tab from the button skipped past the menu (WCAG 2.4.3).
    [Fact]
    public async Task Header_PutsTheMenuStraightAfterTheMenuButton_AheadOfTheHelpLink_AndHasNoLogoTooltip()
    {
        var client = await _factory.SignedInClientAsync();

        var body = await client.GetStringAsync("/Landing/Internal");

        var toggle = body.IndexOf("id=\"app-menu-toggle\"", StringComparison.Ordinal);
        var panel = body.IndexOf("id=\"app-menu-panel\"", StringComparison.Ordinal);
        var help = body.IndexOf("class=\"app-header__help-link\"", StringComparison.Ordinal);
        Assert.True(toggle >= 0 && toggle < panel && panel < help);
        // The menu is in the page and only the button is hidden, so it still works without JavaScript; header-menu.js collapses it.
        Assert.Matches("<button[^>]*id=\"app-menu-toggle\"[^>]*\\shidden>", body);
        Assert.DoesNotMatch("<div id=\"app-menu-panel\"[^>]*\\shidden", body);
        Assert.DoesNotContain("role=\"tooltip\"", body);
        Assert.Contains("href=\"https://defra.sharepoint.com/sites/APHAIntranet\"", body);
        Assert.Contains("alt=\"Animal and Plant Health Agency (APHA Intranet)\"", body);
    }

    [Fact]
    public async Task Header_ShowsTheApahLogoWithoutTheIntranetLink_ToAnExternalUser()
    {
        var client = await _factory.SignedInExternalClientAsync();

        var body = await client.GetStringAsync("/Landing/External");

        Assert.DoesNotContain("APHAIntranet", body);
        Assert.Contains("alt=\"Animal and Plant Health Agency\"", body);
    }

    [Fact]
    public async Task External_ListsThePopularLinksAndHelpUsingD2R2_BelowTheWelcome()
    {
        var client = await _factory.SignedInExternalClientAsync();

        var response = await client.GetAsync("/Landing/External");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("<title>Home - D2R2</title>", body);
        Assert.True(body.IndexOf("Welcome", StringComparison.Ordinal) < body.IndexOf("Popular on D2R2", StringComparison.Ordinal));
        Assert.Contains("href=\"/SurveillanceProfiles/Search\">Search disease profiles</a>", body);
        Assert.Contains("href=\"/ViewSpeciesData\">View species data</a>", body);
        Assert.Contains("href=\"/HelpSupport/StaticReports?UserManual=1\">Help using D2R2</a>", body);
    }

    // Legacy showed every user the disease ranking link, and gave anyone but a profile editor the stored report; the general reports are open to all too.
    [Fact]
    public async Task External_IsOfferedTheDiseaseRankingReportAndTheGeneralReports()
    {
        var client = await _factory.SignedInExternalClientAsync();

        var body = await client.GetStringAsync("/Landing/External");

        Assert.Contains("href=\"/Reports/DiseaseRanking\">Disease ranking report</a>", body);
        Assert.Contains("View Disease ranking report.", body);
        Assert.Contains("General reports", body);
    }

    // Legacy Home.aspx described the General Reports link as "View a list of reports.".
    [Fact]
    public async Task Internal_DescribesTheGeneralReportsAsLegacyDid()
    {
        var client = await _factory.SignedInClientAsync();

        var body = await client.GetStringAsync("/Landing/Internal");

        Assert.Matches(
            new System.Text.RegularExpressions.Regex(
                "href=\"/Reports/General\">General reports</a>\\s*<p class=\"govuk-body govuk-!-margin-bottom-0\">View a list of reports.</p>",
                System.Text.RegularExpressions.RegexOptions.None,
                TimeSpan.FromSeconds(5)),
            body);
    }

    // Legacy Home.aspx intro and disease ranking description, word for word.
    [Fact]
    public async Task Internal_UsesTheLegacyIntroductionAndDiseaseRankingDescription()
    {
        var client = await _factory.SignedInClientAsync();

        var body = await client.GetStringAsync("/Landing/Internal");

        Assert.Contains("risk ranking tool. It is focused on the UK situation. Its standardised approach", body);
        Assert.Contains("View Disease ranking report.", body);
    }

    // Every link on the External page, plus the footer's Help and Support, must open for a CIDM-only session
    // rather than sending the user to the internal (Entra ID) sign-in.
    [Theory]
    [InlineData("/SurveillanceProfiles/Search")]
    [InlineData("/ViewSpeciesData")]
    [InlineData("/HelpSupport/StaticReports?UserManual=1")]
    public async Task ExternalUser_CanOpenThePagesLinkedFromTheExternalPage(string url)
    {
        var client = await _factory.SignedInExternalClientAsync();

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // An external user's session is CIDM's alone, so a page their role does not open refuses them; it does not send them to the internal sign-in.
    [Fact]
    public async Task ExternalUser_IsRefusedNotSentToTheInternalSignIn_ForAPageNotOpenToEveryUser()
    {
        var client = await _factory.SignedInExternalClientAsync();

        var response = await client.GetAsync("/DiseaseProfiles/CompareVersions");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/AccessDenied", response.Headers.Location!.ToString());
        Assert.DoesNotContain(CdcWebTestFactory.FakeEntraAuthorizationEndpoint, response.Headers.Location.ToString());
    }

    // Every page authenticates with the session cookie the request carries, so a page with no policy of its own
    // does not send an external user to Entra ID either; "D2R2 Home" for them is the external landing page.
    [Fact]
    public async Task ExternalUser_IsAuthenticatedWithCidm_OnAPageWithNoPolicyOfItsOwn_AndSentToTheExternalLandingPage()
    {
        var client = await _factory.SignedInExternalClientAsync();

        var response = await client.GetAsync("/Landing/Internal");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Landing/External", response.Headers.Location!.ToString());
    }

    // Choosing to sign in as an internal user while an external session exists is stopped, and the user is shown the session they hold.
    [Fact]
    public async Task ExternalUser_ChoosingToSignInAsAnInternalUser_IsToldToUseADifferentBrowser()
    {
        var client = await _factory.SignedInExternalClientAsync();

        var response = await client.GetAsync("/Account/LoginInternal");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Account/AlreadySignedIn", response.Headers.Location!.OriginalString);

        var page = await client.GetAsync(response.Headers.Location);
        var html = await page.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("You are signed in as an external user", html);
        Assert.Contains("Use a different browser, not a tab", html);
        Assert.Contains("href=\"/Landing/External\"", html);
    }
}

// LandingController.Internal() requires authentication via the app's fallback policy, which accepts
// whichever sign-in cookie the request carries (an Entra ID one for an internal user).
public class LandingInternalAuthSmokeTests : IClassFixture<CdcWebTestFactory>
{
    private readonly CdcWebTestFactory _factory;

    public LandingInternalAuthSmokeTests(CdcWebTestFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Internal_Anonymous_RedirectsToEntraRatherThanRenderingView()
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/Landing/Internal");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(CdcWebTestFactory.FakeEntraAuthorizationEndpoint, response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Internal_AuthenticatedSession_RendersSignedInView()
    {
        var client = _factory.CreateClient();

        var signIn = await client.GetAsync(CdcWebTestFactory.TestSignInPath);
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);

        var response = await client.GetAsync("/Landing/Internal");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Internal_EntraOnlySession_RendersSignedInView()
    {
        var client = await _factory.SignedInInternalClientAsync();

        var response = await client.GetAsync("/Landing/Internal");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // The breadcrumb "D2R2 Home" links on other pages keep their text; only this caption changed.
    [Fact]
    public async Task Internal_ShowsTheRevisedD2R2HomeCaption_AboveTheWelcomeHeading()
    {
        var client = await _factory.SignedInInternalClientAsync();

        var response = await client.GetAsync("/Landing/Internal");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Matches(
            new System.Text.RegularExpressions.Regex(
                "<span class=\"govuk-caption-l\">D2R2 Home \\( Added by BugFix-Agent \\)</span>\\s*<h1 class=\"govuk-heading-l\">",
                System.Text.RegularExpressions.RegexOptions.None,
                TimeSpan.FromSeconds(5)),
            body);
    }

    // The external landing page accepts CIDM alone, so an internal user who opens it is sent to CIDM.
    [Fact]
    public async Task External_EntraOnlySession_IsSentToCidm()
    {
        var client = await _factory.SignedInInternalClientAsync();

        var response = await client.GetAsync("/Landing/External");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith(CdcWebTestFactory.FakeAuthorizationEndpoint, response.Headers.Location!.ToString());
    }

    // Choosing to sign in as an external user while an internal session exists is stopped, and the user is shown the session they hold.
    [Fact]
    public async Task InternalUser_ChoosingToSignInAsAnExternalUser_IsToldToUseADifferentBrowser()
    {
        var client = await _factory.SignedInInternalClientAsync();

        var response = await client.GetAsync("/Account/Login");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Account/AlreadySignedIn", response.Headers.Location!.OriginalString);

        var page = await client.GetAsync(response.Headers.Location);
        var html = await page.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("You are signed in as an internal user", html);
        Assert.Contains("Use a different browser, not a tab", html);
        Assert.Contains("href=\"/Landing/Internal\"", html);
    }
}

