using System.Net;
using System.Text.RegularExpressions;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using CDC.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDC.Web.Tests.Integration;

// A user is signed in and using the app when an administrator changes their access. This follows that user's session through the real
// pipeline (the sign-in cookie, ValidatePrincipal and the session claims refresher, the claims transformation, the policies and Razor)
// to show the header "Menu" follows the change on the very next request, in both directions, and that it stays changed.
public partial class SessionAccessChangeIntegrationTests
{
    private const string StaticPage = "/Landing/Internal";
    private static readonly Guid ObjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly string[] EveryLink =
    [
        "Search disease profiles", "Create profile", "Compare profile versions", "Review Timings",
        "General reports", "Questions and guidance reports", "Disease ranking report",
        "View species data", "Maintain species data"
    ];

    private static readonly string[] LinksOpenToEveryUser =
        ["Search disease profiles", "General reports", "Disease ranking report", "View species data"];

    private static readonly string[] PolicyUserLinks =
        ["Search disease profiles", "General reports", "Disease ranking report", "View species data"];

    [Fact]
    public async Task AProfileEditorWhoLosesTheRole_LosesTheEditorLinks_OnTheNextRequest_AndStaysLimited()
    {
        var access = new CurrentAccess(isProfileEditor: true, isPolicyProfileUser: false);
        using var factory = CreateFactory(access);
        var client = await SignInAsync(factory, isProfileEditor: true, isPolicyProfileUser: false);

        Assert.Equal(EveryLink, await GetLinksAsync(client));

        access.Set(isProfileEditor: false, isPolicyProfileUser: false);

        Assert.Equal(LinksOpenToEveryUser, await GetLinksAsync(client));
        Assert.Equal(LinksOpenToEveryUser, await GetLinksAsync(client));
    }

    [Fact]
    public async Task AUserWhoIsGivenTheRole_GainsTheEditorLinks_OnTheNextRequest()
    {
        var access = new CurrentAccess(isProfileEditor: false, isPolicyProfileUser: false);
        using var factory = CreateFactory(access);
        var client = await SignInAsync(factory, isProfileEditor: false, isPolicyProfileUser: false);

        Assert.Equal(LinksOpenToEveryUser, await GetLinksAsync(client));

        access.Set(isProfileEditor: true, isPolicyProfileUser: false);

        Assert.Equal(EveryLink, await GetLinksAsync(client));
    }

    [Fact]
    public async Task AnAccessChangeIsFollowedRepeatedly_WithoutAnyRoleLeftBehind()
    {
        var access = new CurrentAccess(isProfileEditor: true, isPolicyProfileUser: true);
        using var factory = CreateFactory(access);
        var client = await SignInAsync(factory, isProfileEditor: true, isPolicyProfileUser: true);

        Assert.Equal(EveryLink, await GetLinksAsync(client));

        access.Set(isProfileEditor: false, isPolicyProfileUser: true);
        Assert.Equal(PolicyUserLinks, await GetLinksAsync(client));

        access.Set(isProfileEditor: true, isPolicyProfileUser: false);
        Assert.Equal(EveryLink, await GetLinksAsync(client));

        access.Set(isProfileEditor: false, isPolicyProfileUser: false);
        Assert.Equal(LinksOpenToEveryUser, await GetLinksAsync(client));
    }

    [Fact]
    public async Task ALoadTestingSession_WithNoObjectId_FollowsAnAccessChange_OnTheNextRequest()
    {
        var access = new CurrentAccess(isProfileEditor: false, isPolicyProfileUser: false);
        var api = new FakeApiClient { GetInternalUserById = _ => access.AsResult() };
        using var factory = CreateFactory(api);
        var client = await SignInAsync(factory, isProfileEditor: false, isPolicyProfileUser: false, loadTesting: true);

        Assert.Equal(LinksOpenToEveryUser, await GetLinksAsync(client));

        access.Set(isProfileEditor: true, isPolicyProfileUser: false);
        Assert.Equal(EveryLink, await GetLinksAsync(client));

        access.Set(isProfileEditor: false, isPolicyProfileUser: false);
        Assert.Equal(LinksOpenToEveryUser, await GetLinksAsync(client));

        Assert.All(api.InternalUserByIdLookups, id => Assert.Equal(UserId, id));
        Assert.Empty(api.InternalUserLookups);
    }

    private static WebApplicationFactory<Program> CreateFactory(CurrentAccess access) =>
        CreateFactory(new FakeApiClient { GetInternalUser = _ => access.AsResult() });

    private static WebApplicationFactory<Program> CreateFactory(FakeApiClient api) =>
        new CdcWebTestFactory().WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IApiClient>();
            services.AddSingleton<IApiClient>(api);
        }));

    private static async Task<HttpClient> SignInAsync(
        WebApplicationFactory<Program> factory, bool isProfileEditor, bool isPolicyProfileUser, bool loadTesting = false)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var identity = loadTesting
            ? $"{CdcWebTestFactory.LoadTestUserIdQueryKey}={UserId}"
            : $"{CdcWebTestFactory.ObjectIdQueryKey}={ObjectId}";
        var query = $"{CdcWebTestFactory.InternalOnlyQueryKey}=true&{identity}" +
            $"&{CDC.Web.Features.Account.ExternalUserClaimTypes.IsProfileEditor}={isProfileEditor}" +
            $"&{CDC.Web.Features.Account.ExternalUserClaimTypes.IsPolicyProfileUser}={isPolicyProfileUser}";

        var response = await client.GetAsync($"{CdcWebTestFactory.TestSignInPath}?{query}");
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        return client;
    }

    private static async Task<List<string>> GetLinksAsync(HttpClient client)
    {
        var page = await client.GetStringAsync(StaticPage);

        return LinkRegex().Matches(page).Select(match => WebUtility.HtmlDecode(match.Groups[1].Value)).ToList();
    }

    [GeneratedRegex("""<a class="govuk-link govuk-link--no-visited-state app-menu-panel__link[^"]*"[^>]*>([^<]+)</a>""")]
    private static partial Regex LinkRegex();

    // What the user's database row says now, which an administrator changes while the user is signed in.
    private sealed class CurrentAccess(bool isProfileEditor, bool isPolicyProfileUser)
    {
        private volatile bool _isProfileEditor = isProfileEditor;
        private volatile bool _isPolicyProfileUser = isPolicyProfileUser;

        public void Set(bool isProfileEditor, bool isPolicyProfileUser)
        {
            _isProfileEditor = isProfileEditor;
            _isPolicyProfileUser = isPolicyProfileUser;
        }

        public ResolveInternalUserResult AsResult() =>
            new(ResolveInternalUserOutcome.Success, new InternalUserDto
            {
                Id = UserId,
                FullName = "Jane Internal",
                IsProfileEditor = _isProfileEditor,
                IsPolicyProfileUser = _isPolicyProfileUser
            });
    }
}
