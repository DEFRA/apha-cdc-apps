using System.Security.Claims;
using CDC.Auth.Cidm;
using CDC.Auth.Entra;
using CDC.Auth.Entra.Claims;
using CDC.Web.Features.Account;
using CDC.Web.Models;
using CDC.Web.Tests.Integration;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDC.Web.Tests.Features.Account;

public class InternalUserSessionClaimsRefresherTests
{
    private static readonly Guid SsoUserIdInt = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static ClaimsPrincipal CreatePrincipal(
        string provider = EntraAuthenticationDefaults.AuthenticationScheme,
        string? oid = "22222222-2222-2222-2222-222222222222",
        bool isProfileEditor = true,
        bool isPolicyProfileUser = false,
        Guid? userId = null)
    {
        var claims = new List<Claim>
        {
            new(ExternalUserClaimTypes.AuthenticationProvider, provider),
            new(ExternalUserClaimTypes.InternalUserId, (userId ?? UserId).ToString()),
            new(ExternalUserClaimTypes.FullName, "Jane Internal"),
            new(ExternalUserClaimTypes.IsProfileEditor, isProfileEditor.ToString()),
            new(ExternalUserClaimTypes.IsPolicyProfileUser, isPolicyProfileUser.ToString())
        };

        if (oid is not null)
        {
            claims.Add(new Claim(EntraClaimTypes.ObjectId, oid));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    private static ResolveInternalUserResult Found(Guid id, bool isProfileEditor, bool isPolicyProfileUser, string fullName = "Jane Internal") =>
        new(ResolveInternalUserOutcome.Success, new InternalUserDto
        {
            Id = id,
            FullName = fullName,
            IsProfileEditor = isProfileEditor,
            IsPolicyProfileUser = isPolicyProfileUser
        });

    private static (InternalUserSessionClaimsRefresher Refresher, FakeApiClient Api) Create(Func<Guid, ResolveInternalUserResult> getInternalUser)
    {
        var api = new FakeApiClient { GetInternalUser = getInternalUser };

        return (new InternalUserSessionClaimsRefresher(api, NullLogger<InternalUserSessionClaimsRefresher>.Instance), api);
    }

    private static string? Claim(ClaimsPrincipal principal, string type) => principal.FindFirst(type)?.Value;

    [Fact]
    public async Task RefreshAsync_RevokesTheRoleOfALoadTestingSession_ByTheUserIdItWasSignedInWith()
    {
        var principal = CreateLoadTestingPrincipal(isProfileEditor: true, isPolicyProfileUser: true);
        var api = new FakeApiClient { GetInternalUserById = _ => Found(UserId, isProfileEditor: false, isPolicyProfileUser: true, fullName: string.Empty) };
        var refresher = new InternalUserSessionClaimsRefresher(api, NullLogger<InternalUserSessionClaimsRefresher>.Instance);

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.True(changed);
        Assert.Equal("False", Claim(principal, ExternalUserClaimTypes.IsProfileEditor));
        Assert.Equal("True", Claim(principal, ExternalUserClaimTypes.IsPolicyProfileUser));
        Assert.Equal("Jane Internal", Claim(principal, ExternalUserClaimTypes.FullName));
        Assert.Equal(UserId, Assert.Single(api.InternalUserByIdLookups));
        Assert.Empty(api.InternalUserLookups);
    }

    [Fact]
    public async Task RefreshAsync_GrantsTheRoleToALoadTestingSession()
    {
        var principal = CreateLoadTestingPrincipal(isProfileEditor: false, isPolicyProfileUser: false);
        var api = new FakeApiClient { GetInternalUserById = _ => Found(UserId, isProfileEditor: true, isPolicyProfileUser: false, fullName: string.Empty) };
        var refresher = new InternalUserSessionClaimsRefresher(api, NullLogger<InternalUserSessionClaimsRefresher>.Instance);

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.True(changed);
        Assert.Equal("True", Claim(principal, ExternalUserClaimTypes.IsProfileEditor));
    }

    [Fact]
    public async Task RefreshAsync_DowngradesALoadTestingSessionToLimitedAccess_WhenTheRowHasBeenDeleted_AndThenStopsLookingIt_Up()
    {
        var principal = CreateLoadTestingPrincipal(isProfileEditor: true, isPolicyProfileUser: false);
        var api = new FakeApiClient { GetInternalUserById = _ => Found(Guid.Empty, isProfileEditor: false, isPolicyProfileUser: false, fullName: string.Empty) };
        var refresher = new InternalUserSessionClaimsRefresher(api, NullLogger<InternalUserSessionClaimsRefresher>.Instance);

        Assert.True(await refresher.RefreshAsync(principal, CancellationToken.None));
        Assert.Equal(Guid.Empty.ToString(), Claim(principal, ExternalUserClaimTypes.InternalUserId));
        Assert.Equal("False", Claim(principal, ExternalUserClaimTypes.IsProfileEditor));

        // The empty id names nobody, so there is nothing more to look up.
        Assert.False(await refresher.RefreshAsync(principal, CancellationToken.None));
        Assert.Single(api.InternalUserByIdLookups);
    }

    [Fact]
    public async Task RefreshAsync_LeavesALoadTestingSessionAlone_WhenTheApiCannotBeRead()
    {
        var principal = CreateLoadTestingPrincipal(isProfileEditor: true, isPolicyProfileUser: false);
        var api = new FakeApiClient();
        var refresher = new InternalUserSessionClaimsRefresher(api, NullLogger<InternalUserSessionClaimsRefresher>.Instance);

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.False(changed);
        Assert.Equal("True", Claim(principal, ExternalUserClaimTypes.IsProfileEditor));
    }

    // Only a session LoadTesting created may be looked up by user id: a real Entra ID session without an object id is left alone.
    [Fact]
    public async Task RefreshAsync_DoesNotLookUpByUserId_WhenTheSessionIsNotALoadTestingOne()
    {
        var principal = CreatePrincipal(oid: null, isProfileEditor: true);
        var api = new FakeApiClient();
        var refresher = new InternalUserSessionClaimsRefresher(api, NullLogger<InternalUserSessionClaimsRefresher>.Instance);

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.False(changed);
        Assert.Empty(api.InternalUserByIdLookups);
        Assert.Empty(api.InternalUserLookups);
    }

    private static ClaimsPrincipal CreateLoadTestingPrincipal(bool isProfileEditor, bool isPolicyProfileUser)
    {
        var principal = CreatePrincipal(oid: null, isProfileEditor: isProfileEditor, isPolicyProfileUser: isPolicyProfileUser);
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim("loadTestSession", bool.TrueString));

        return principal;
    }

    [Fact]
    public async Task RefreshAsync_RevokesTheRole_WhenTheRowNoLongerGrantsIt()
    {
        var principal = CreatePrincipal(isProfileEditor: true);
        var (refresher, api) = Create(_ => Found(UserId, isProfileEditor: false, isPolicyProfileUser: false));

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.True(changed);
        Assert.Equal("False", Claim(principal, ExternalUserClaimTypes.IsProfileEditor));
        Assert.Equal(SsoUserIdInt, Assert.Single(api.InternalUserLookups));
    }

    [Fact]
    public async Task RefreshAsync_GrantsTheRole_WhenTheRowNowGrantsIt()
    {
        var principal = CreatePrincipal(isProfileEditor: false, isPolicyProfileUser: false);
        var (refresher, _) = Create(_ => Found(UserId, isProfileEditor: false, isPolicyProfileUser: true));

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.True(changed);
        Assert.Equal("True", Claim(principal, ExternalUserClaimTypes.IsPolicyProfileUser));
        Assert.Single(principal.FindAll(ExternalUserClaimTypes.IsPolicyProfileUser));
    }

    [Fact]
    public async Task RefreshAsync_DowngradesToLimitedAccess_WhenTheRowHasBeenDeleted()
    {
        var principal = CreatePrincipal(isProfileEditor: true);
        var (refresher, _) = Create(_ => Found(Guid.Empty, isProfileEditor: false, isPolicyProfileUser: false, fullName: string.Empty));

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.True(changed);
        Assert.Equal(Guid.Empty.ToString(), Claim(principal, ExternalUserClaimTypes.InternalUserId));
        Assert.Equal("False", Claim(principal, ExternalUserClaimTypes.IsProfileEditor));
        Assert.Equal("Jane Internal", Claim(principal, ExternalUserClaimTypes.FullName));
    }

    [Fact]
    public async Task RefreshAsync_RelinksTheUser_WhenALimitedAccessUserIsGivenARow()
    {
        var principal = CreatePrincipal(isProfileEditor: false, userId: Guid.Empty);
        var (refresher, _) = Create(_ => Found(UserId, isProfileEditor: true, isPolicyProfileUser: false, fullName: "Jane From Database"));

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.True(changed);
        Assert.Equal(UserId.ToString(), Claim(principal, ExternalUserClaimTypes.InternalUserId));
        Assert.Equal("True", Claim(principal, ExternalUserClaimTypes.IsProfileEditor));
        Assert.Equal("Jane From Database", Claim(principal, ExternalUserClaimTypes.FullName));
    }

    [Fact]
    public async Task RefreshAsync_ReportsNoChange_WhenNothingDiffers()
    {
        var principal = CreatePrincipal(isProfileEditor: true, isPolicyProfileUser: false);
        var (refresher, _) = Create(_ => Found(UserId, isProfileEditor: true, isPolicyProfileUser: false));

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.False(changed);
    }

    [Fact]
    public async Task RefreshAsync_LeavesTheSessionAlone_WhenTheApiCannotBeRead()
    {
        var principal = CreatePrincipal(isProfileEditor: true);
        var (refresher, _) = Create(_ => new ResolveInternalUserResult(ResolveInternalUserOutcome.Error, null));

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.False(changed);
        Assert.Equal("True", Claim(principal, ExternalUserClaimTypes.IsProfileEditor));
    }

    [Fact]
    public async Task RefreshAsync_LeavesTheSessionAlone_WhenTheApiCallThrows()
    {
        var principal = CreatePrincipal(isProfileEditor: true);
        var (refresher, _) = Create(_ => throw new HttpRequestException("down"));

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.False(changed);
        Assert.Equal("True", Claim(principal, ExternalUserClaimTypes.IsProfileEditor));
    }

    [Fact]
    public async Task RefreshAsync_DoesNotLookUp_ForAnExternalUser()
    {
        var principal = CreatePrincipal(provider: CidmAuthenticationDefaults.AuthenticationScheme);
        var (refresher, api) = Create(_ => Found(UserId, isProfileEditor: false, isPolicyProfileUser: false));

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.False(changed);
        Assert.Empty(api.InternalUserLookups);
    }

    [Fact]
    public async Task RefreshAsync_DoesNotLookUp_WhenTheSessionHasNoObjectId()
    {
        var principal = CreatePrincipal(oid: null);
        var (refresher, api) = Create(_ => Found(Guid.Empty, isProfileEditor: false, isPolicyProfileUser: false));

        var changed = await refresher.RefreshAsync(principal, CancellationToken.None);

        Assert.False(changed);
        Assert.Empty(api.InternalUserLookups);
        Assert.Equal("True", Claim(principal, ExternalUserClaimTypes.IsProfileEditor));
    }

    [Fact]
    public async Task RefreshAsync_DoesNotLookUp_ForAnUnauthenticatedPrincipal()
    {
        var (refresher, api) = Create(_ => Found(UserId, isProfileEditor: false, isPolicyProfileUser: false));

        var changed = await refresher.RefreshAsync(new ClaimsPrincipal(new ClaimsIdentity()), CancellationToken.None);

        Assert.False(changed);
        Assert.Empty(api.InternalUserLookups);
    }
}
