using System.Security.Claims;
using CDC.Auth.Cidm.Events;
using CDC.Auth.Cidm.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace CDC.Auth.Cidm.Tests.Events;

public class CidmOpenIdConnectEventsTests
{
    private static readonly CidmOptions TestCidmOptions = new()
    {
        Address = "https://cidm.test/idphub/b2c",
        Policy = "b2c_1a_test_signupsignin",
        ClientId = "client-id",
        ClientSecret = "client-secret",
        ServiceId = "service-id-value"
    };

    private static Claim MatchingServiceIdClaim() => new("serviceId", TestCidmOptions.ServiceId);

    private static CidmOpenIdConnectEvents CreateEvents() =>
        new(Microsoft.Extensions.Options.Options.Create(TestCidmOptions), NullLogger<CidmOpenIdConnectEvents>.Instance);

    private static AuthenticationScheme CreateScheme() =>
        new("cidm", "cidm", typeof(OpenIdConnectHandler));

    [Fact]
    public async Task RedirectToIdentityProvider_AddsServiceIdParameter()
    {
        var context = new RedirectContext(
            new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), new AuthenticationProperties())
        {
            ProtocolMessage = new OpenIdConnectMessage()
        };

        await CreateEvents().RedirectToIdentityProvider(context);

        Assert.Equal("service-id-value", context.ProtocolMessage.GetParameter("serviceId"));
    }

    [Fact]
    public async Task RedirectToIdentityProvider_ForceReselectionPropertySet_AddsForceReselectionParameter()
    {
        var properties = new AuthenticationProperties();
        properties.Items[CidmAuthenticationDefaults.ForceReselectionProperty] = "true";
        var context = new RedirectContext(new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), properties)
        {
            ProtocolMessage = new OpenIdConnectMessage()
        };

        await CreateEvents().RedirectToIdentityProvider(context);

        Assert.Equal("true", context.ProtocolMessage.GetParameter("forceReselection"));
    }

    [Fact]
    public async Task RedirectToIdentityProvider_RelationshipIdPropertySet_AddsRelationshipIdParameter()
    {
        var properties = new AuthenticationProperties();
        properties.Items[CidmAuthenticationDefaults.RelationshipIdProperty] = "rel-123";
        var context = new RedirectContext(new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), properties)
        {
            ProtocolMessage = new OpenIdConnectMessage()
        };

        await CreateEvents().RedirectToIdentityProvider(context);

        Assert.Equal("rel-123", context.ProtocolMessage.GetParameter("relationshipId"));
    }

    [Fact]
    public async Task RedirectToIdentityProvider_NoOptionalProperties_DoesNotAddOptionalParameters()
    {
        var context = new RedirectContext(new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), new AuthenticationProperties())
        {
            ProtocolMessage = new OpenIdConnectMessage()
        };

        await CreateEvents().RedirectToIdentityProvider(context);

        Assert.Null(context.ProtocolMessage.GetParameter("forceReselection"));
        Assert.Null(context.ProtocolMessage.GetParameter("relationshipId"));
    }

    [Fact]
    public async Task TokenValidated_ParsesRelationshipsAndRolesIntoClaims()
    {
        var identity = new ClaimsIdentity(
        [
            MatchingServiceIdClaim(),
            new Claim("relationships", "23950a2d-c37d-43da-9fcb-0a4ce9aa11ee:bc19305a-f9b6-ea11-a812-000d3ab4653d:ABC Organisation2:0:Employee:0"),
            new Claim("roles", "23950a2d-c37d-43da-9fcb-0a4ce9aa11ee:Certifier:3")
        ]);
        var principal = new ClaimsPrincipal(identity);
        var context = new TokenValidatedContext(new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), principal, new AuthenticationProperties());

        await CreateEvents().TokenValidated(context);

        Assert.Contains(identity.Claims, c => c.Type == ClaimTypes.Role && c.Value == "Certifier");
        Assert.Contains(identity.Claims, c => c.Type == "cidm:relationship");
        Assert.Contains(identity.Claims, c => c.Type == "cidm:role");
    }

    [Fact]
    public async Task TokenValidated_NoRelationshipsOrRoles_AddsNoExtraClaims()
    {
        var identity = new ClaimsIdentity([MatchingServiceIdClaim(), new Claim(ClaimTypes.Name, "test-user")]);
        var principal = new ClaimsPrincipal(identity);
        var context = new TokenValidatedContext(new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), principal, new AuthenticationProperties());

        await CreateEvents().TokenValidated(context);

        Assert.DoesNotContain(identity.Claims, c => c.Type == "cidm:relationship" || c.Type == "cidm:role");
    }

    [Fact]
    public async Task TokenValidated_PrincipalWithoutClaimsIdentity_ReturnsWithoutThrowing()
    {
        var principal = new ClaimsPrincipal();
        var context = new TokenValidatedContext(
            new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), principal, new AuthenticationProperties());

        var exception = await Record.ExceptionAsync(() => CreateEvents().TokenValidated(context));

        Assert.Null(exception);
        Assert.Empty(principal.Claims);
    }

    [Fact]
    public async Task TokenValidated_NoResolverRegistered_LeavesPrincipalUnchanged()
    {
        var identity = new ClaimsIdentity([MatchingServiceIdClaim(), new Claim(ClaimTypes.Name, "test-user")]);
        var principal = new ClaimsPrincipal(identity);
        var httpContext = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        var context = new TokenValidatedContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), principal, new AuthenticationProperties());

        await CreateEvents().TokenValidated(context);

        Assert.False(context.Result?.Handled ?? false);
        Assert.DoesNotContain(identity.Claims, claim => claim.Type == "internalUserId");
    }

    [Fact]
    public async Task TokenValidated_ResolverAllows_AddsReturnedClaims()
    {
        var identity = new ClaimsIdentity([MatchingServiceIdClaim(), new Claim(ClaimTypes.Name, "test-user")]);
        var principal = new ClaimsPrincipal(identity);
        var resolver = new StubResolver(CidmExternalUserResolution.Allow(new Dictionary<string, string>
        {
            ["internalUserId"] = "11111111-1111-1111-1111-111111111111",
            ["fullName"] = "Jane External"
        }));
        var services = new ServiceCollection();
        services.AddSingleton<ICidmExternalUserResolver>(resolver);
        var httpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        var context = new TokenValidatedContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), principal, new AuthenticationProperties());

        await CreateEvents().TokenValidated(context);

        Assert.Contains(identity.Claims, c => c.Type == "internalUserId" && c.Value == "11111111-1111-1111-1111-111111111111");
        Assert.Contains(identity.Claims, c => c.Type == "fullName" && c.Value == "Jane External");
    }

    [Fact]
    public async Task TokenValidated_ResolverDenies_HandlesResponseAndRedirectsToDenialPath()
    {
        var identity = new ClaimsIdentity([MatchingServiceIdClaim(), new Claim(ClaimTypes.Name, "test-user")]);
        var principal = new ClaimsPrincipal(identity);
        var resolver = new StubResolver(CidmExternalUserResolution.Deny("/Account/NotPermitted"));
        var services = new ServiceCollection();
        services.AddSingleton<ICidmExternalUserResolver>(resolver);
        var httpContext = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider(),
            Response = { Body = new MemoryStream() }
        };
        var context = new TokenValidatedContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), principal, new AuthenticationProperties());

        await CreateEvents().TokenValidated(context);

        Assert.True(context.Result?.Handled);
        Assert.Equal(StatusCodes.Status302Found, httpContext.Response.StatusCode);
        Assert.Equal("/Account/NotPermitted", httpContext.Response.Headers.Location);
    }

    [Fact]
    public async Task TokenValidated_ResolverAllows_TrimsBulkyClaims_ButKeepsTheOnesTheAppReadsAndTheResolvedOnes()
    {
        var identity = new ClaimsIdentity(
        [
            MatchingServiceIdClaim(),
            new Claim(ClaimTypes.NameIdentifier, "22222222-2222-2222-2222-222222222222"),
            new Claim(ClaimTypes.Email, "jane@example.com"),
            new Claim("currentRelationshipId", "23950a2d-c37d-43da-9fcb-0a4ce9aa11ee"),
            new Claim("relationships", "23950a2d-c37d-43da-9fcb-0a4ce9aa11ee:bc19305a-f9b6-ea11-a812-000d3ab4653d:ABC Organisation2:0:Employee:0"),
            new Claim("roles", "23950a2d-c37d-43da-9fcb-0a4ce9aa11ee:Certifier:3"),
            new Claim("sessionId", "bulky"),
            new Claim("uniqueReference", "bulky"),
            new Claim("aud", "bulky")
        ]);
        var resolver = new StubResolver(CidmExternalUserResolution.Allow(new Dictionary<string, string>
        {
            ["internalUserId"] = "id",
            ["sessionId"] = "added-by-resolver"
        }));
        var services = new ServiceCollection();
        services.AddSingleton<ICidmExternalUserResolver>(resolver);
        var httpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        var context = new TokenValidatedContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), new ClaimsPrincipal(identity), new AuthenticationProperties());

        await CreateEvents().TokenValidated(context);

        Assert.Contains(identity.Claims, c => c.Type == ClaimTypes.NameIdentifier);
        Assert.Contains(identity.Claims, c => c.Type == ClaimTypes.Email);
        Assert.Contains(identity.Claims, c => c.Type == "currentRelationshipId");
        Assert.Contains(identity.Claims, c => c.Type == ClaimTypes.Role && c.Value == "Certifier");
        Assert.Contains(identity.Claims, c => c.Type == "cidm:relationship");
        Assert.Contains(identity.Claims, c => c.Type == "cidm:role");
        Assert.Contains(identity.Claims, c => c.Type == "internalUserId");
        Assert.Contains(identity.Claims, c => c.Type == "sessionId" && c.Value == "added-by-resolver");
        Assert.DoesNotContain(identity.Claims, c => c.Type == "relationships");
        Assert.DoesNotContain(identity.Claims, c => c.Type == "roles");
        Assert.DoesNotContain(identity.Claims, c => c.Type == "uniqueReference");
        Assert.DoesNotContain(identity.Claims, c => c.Type == "aud");
        Assert.DoesNotContain(identity.Claims, c => c.Type == "serviceId");
        Assert.DoesNotContain(identity.Claims, c => c.Type == "sessionId" && c.Value == "bulky");
    }

    [Fact]
    public async Task TokenValidated_ResolverDenies_LeavesTheClaimsUntouched()
    {
        var identity = new ClaimsIdentity([MatchingServiceIdClaim(), new Claim("sessionId", "bulky"), new Claim(ClaimTypes.Name, "test-user")]);
        var services = new ServiceCollection();
        services.AddSingleton<ICidmExternalUserResolver>(new StubResolver(CidmExternalUserResolution.Deny("/Account/NotPermitted")));
        var httpContext = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider(),
            Response = { Body = new MemoryStream() }
        };
        var context = new TokenValidatedContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), new ClaimsPrincipal(identity), new AuthenticationProperties());

        await CreateEvents().TokenValidated(context);

        Assert.Contains(identity.Claims, c => c.Type == "sessionId");
    }

    [Theory]
    [InlineData("other-service-id")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task TokenValidated_ServiceIdMissingOrNotTheConfiguredOne_DeniesWithoutResolvingOrSigningIn(string? tokenServiceId)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "test-user") };
        if (tokenServiceId is not null)
        {
            claims.Add(new Claim("serviceId", tokenServiceId));
        }

        var identity = new ClaimsIdentity(claims);
        var resolver = new CountingResolver();
        var services = new ServiceCollection();
        services.AddSingleton<ICidmExternalUserResolver>(resolver);
        var httpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        var context = new TokenValidatedContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), new ClaimsPrincipal(identity), new AuthenticationProperties());

        await CreateEvents().TokenValidated(context);

        Assert.True(context.Result?.Handled);
        Assert.Equal(StatusCodes.Status302Found, httpContext.Response.StatusCode);
        Assert.Equal("/Landing/Error", httpContext.Response.Headers.Location);
        Assert.Equal(0, resolver.Calls);
        Assert.DoesNotContain(identity.Claims, c => c.Type == ClaimTypes.Role || c.Type == "cidm:role");
    }

    [Theory]
    [InlineData("SERVICE-ID-VALUE")]
    [InlineData("  service-id-value  ")]
    public async Task TokenValidated_ServiceIdMatchesTheConfiguredOneIgnoringCaseAndPadding_Proceeds(string tokenServiceId)
    {
        var identity = new ClaimsIdentity([new Claim("serviceId", tokenServiceId), new Claim(ClaimTypes.Name, "test-user")]);
        var httpContext = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        var context = new TokenValidatedContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), new ClaimsPrincipal(identity), new AuthenticationProperties());

        await CreateEvents().TokenValidated(context);

        Assert.False(context.Result?.Handled ?? false);
    }

    [Fact]
    public async Task TokenValidated_NoServiceIdConfigured_DeniesEvenATokenWithNoServiceId()
    {
        var options = new CidmOptions { ServiceId = " " };
        var events = new CidmOpenIdConnectEvents(Microsoft.Extensions.Options.Options.Create(options), NullLogger<CidmOpenIdConnectEvents>.Instance);
        var httpContext = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        var context = new TokenValidatedContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), new ClaimsPrincipal(new ClaimsIdentity([new Claim("serviceId", " ")])), new AuthenticationProperties());

        await events.TokenValidated(context);

        Assert.True(context.Result?.Handled);
    }

    [Fact]
    public async Task TokenValidated_PrincipalWithoutClaims_IsDenied()
    {
        var httpContext = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        var context = new TokenValidatedContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), new ClaimsPrincipal(), new AuthenticationProperties());

        await CreateEvents().TokenValidated(context);

        Assert.True(context.Result?.Handled);
    }

    [Fact]
    public async Task TicketReceived_RemovesTheAccessToken_AndKeepsTheOthers()
    {
        var properties = new AuthenticationProperties();
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = "access_token", Value = "access" },
            new AuthenticationToken { Name = "id_token", Value = "id" },
            new AuthenticationToken { Name = "refresh_token", Value = "refresh" },
            new AuthenticationToken { Name = "expires_at", Value = "2026-10-13T15:00:00.0000000+00:00" }
        ]);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity()), properties, "cidm");
        var context = new TicketReceivedContext(new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), ticket);

        await CreateEvents().TicketReceived(context);

        Assert.Null(properties.GetTokenValue("access_token"));
        Assert.Equal("id", properties.GetTokenValue("id_token"));
        Assert.Equal("refresh", properties.GetTokenValue("refresh_token"));
        Assert.Equal("2026-10-13T15:00:00.0000000+00:00", properties.GetTokenValue("expires_at"));
    }

    [Fact]
    public async Task TicketReceived_WithNoTokens_DoesNotThrow()
    {
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity()), new AuthenticationProperties(), "cidm");
        var context = new TicketReceivedContext(new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), ticket);

        var exception = await Record.ExceptionAsync(() => CreateEvents().TicketReceived(context));

        Assert.Null(exception);
    }

    private sealed class CountingResolver : ICidmExternalUserResolver
    {
        public int Calls { get; private set; }

        public Task<CidmExternalUserResolution> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(CidmExternalUserResolution.Allow());
        }
    }

    private sealed class StubResolver(CidmExternalUserResolution resolution) : ICidmExternalUserResolver
    {
        public Task<CidmExternalUserResolution> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) =>
            Task.FromResult(resolution);
    }

    private sealed class FakeStateDataFormat : ISecureDataFormat<AuthenticationProperties>
    {
        public string Protect(AuthenticationProperties data) => "protected-state";

        public string Protect(AuthenticationProperties data, string? purpose) => "protected-state";

        public AuthenticationProperties? Unprotect(string? protectedText) => new();

        public AuthenticationProperties? Unprotect(string? protectedText, string? purpose) => new();
    }

    [Fact]
    public async Task RemoteFailure_HandlesResponseAndRedirectsToGenericErrorPage()
    {
        var httpContext = new DefaultHttpContext();
        var context = new RemoteFailureContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), new InvalidOperationException("boom"));

        await CreateEvents().RemoteFailure(context);

        Assert.True(context.Result.Handled);
        Assert.Equal(StatusCodes.Status302Found, httpContext.Response.StatusCode);
        Assert.Equal("/Landing/Error", httpContext.Response.Headers.Location.ToString());
    }

    [Fact]
    public async Task RedirectToIdentityProviderForSignOut_RendersHtmlFormWithEndSessionEndpoint()
    {
        var httpContext = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        var context = new RedirectContext(
            httpContext, CreateScheme(), new OpenIdConnectOptions { StateDataFormat = new FakeStateDataFormat() }, new AuthenticationProperties())
        {
            ProtocolMessage = new OpenIdConnectMessage
            {
                IssuerAddress = "https://cidm.test/signout",
                IdTokenHint = "id-token",
                PostLogoutRedirectUri = "https://app.test/signout-oidc"
            }
        };

        await CreateEvents().RedirectToIdentityProviderForSignOut(context);

        httpContext.Response.Body.Seek(0, SeekOrigin.Begin);
        var body = new StreamReader(httpContext.Response.Body).ReadToEnd();
        Assert.Contains("action=\"https://cidm.test/signout\"", body);
        Assert.Contains("text/html", httpContext.Response.ContentType);
        Assert.Equal("protected-state", context.ProtocolMessage.State);
    }

    // The Content-Security-Policy refuses an inline script without the response's nonce, so a sign-out page without it is a blank page.
    [Fact]
    public async Task RedirectToIdentityProviderForSignOut_PutsTheResponsesCspNonceOnTheAutoSubmitScript()
    {
        var httpContext = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        httpContext.Items[CDC.Common.Security.ContentSecurityPolicyNonce.ItemKey] = "nonce-from-middleware";
        var context = new RedirectContext(
            httpContext, CreateScheme(), new OpenIdConnectOptions { StateDataFormat = new FakeStateDataFormat() }, new AuthenticationProperties())
        {
            ProtocolMessage = new OpenIdConnectMessage { IssuerAddress = "https://cidm.test/signout" }
        };

        await CreateEvents().RedirectToIdentityProviderForSignOut(context);

        httpContext.Response.Body.Seek(0, SeekOrigin.Begin);
        var body = new StreamReader(httpContext.Response.Body).ReadToEnd();
        Assert.Contains("<script nonce=\"nonce-from-middleware\">", body);
    }

    // form-action is checked at every redirect hop after the post, so CIDM's chain of redirects would otherwise be blocked part-way.
    [Fact]
    public async Task RedirectToIdentityProviderForSignOut_LeavesFormActionOutOfTheResponsesPolicy()
    {
        var httpContext = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        var context = new RedirectContext(
            httpContext, CreateScheme(), new OpenIdConnectOptions { StateDataFormat = new FakeStateDataFormat() }, new AuthenticationProperties())
        {
            ProtocolMessage = new OpenIdConnectMessage { IssuerAddress = "https://cidm.test/signout" }
        };

        await CreateEvents().RedirectToIdentityProviderForSignOut(context);

        Assert.True(CDC.Common.Security.ContentSecurityPolicyFormAction.IsAllowed(httpContext));
    }

    private sealed class CapturingStateDataFormat : ISecureDataFormat<AuthenticationProperties>
    {
        public AuthenticationProperties? Protected { get; private set; }

        public string Protect(AuthenticationProperties data)
        {
            Protected = data;
            return "protected-state";
        }

        public string Protect(AuthenticationProperties data, string? purpose) => Protect(data);

        public AuthenticationProperties? Unprotect(string? protectedText) => new();

        public AuthenticationProperties? Unprotect(string? protectedText, string? purpose) => new();
    }

    [Fact]
    public async Task RedirectToIdentityProviderForSignOut_StateCarriesOnlyTheRedirectTarget_NotTheTokens()
    {
        var stateFormat = new CapturingStateDataFormat();
        var properties = new AuthenticationProperties { RedirectUri = "/Account/SignedOut" };
        properties.StoreTokens([new AuthenticationToken { Name = "id_token", Value = "a-very-long-id-token" }]);
        var httpContext = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        var context = new RedirectContext(httpContext, CreateScheme(), new OpenIdConnectOptions { StateDataFormat = stateFormat }, properties)
        {
            ProtocolMessage = new OpenIdConnectMessage { IssuerAddress = "https://cidm.test/signout", IdTokenHint = "id-token" }
        };

        await CreateEvents().RedirectToIdentityProviderForSignOut(context);

        Assert.Equal("/Account/SignedOut", stateFormat.Protected!.RedirectUri);
        Assert.DoesNotContain(stateFormat.Protected.Items.Keys, key => key.StartsWith(".Token", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RedirectToIdentityProviderForSignOut_NoIssuerAddress_DoesNotWriteResponse()
    {
        var httpContext = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        var context = new RedirectContext(httpContext, CreateScheme(), new OpenIdConnectOptions(), new AuthenticationProperties())
        {
            ProtocolMessage = new OpenIdConnectMessage()
        };

        await CreateEvents().RedirectToIdentityProviderForSignOut(context);

        Assert.Equal(0, httpContext.Response.Body.Length);
    }

    [Fact]
    public async Task SignedOutCallbackRedirect_SetsDefaultRedirectUri_WhenNoneIsEchoedBack()
    {
        var context = new RemoteSignOutContext(new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), new OpenIdConnectMessage())
        {
            Properties = null
        };

        await CreateEvents().SignedOutCallbackRedirect(context);

        Assert.Equal("/Account/SignedOut", context.Properties?.RedirectUri);
    }

    [Fact]
    public async Task SignedOutCallbackRedirect_LeavesRedirectUriUnchanged_WhenCidmEchoedOneBack()
    {
        var context = new RemoteSignOutContext(new DefaultHttpContext(), CreateScheme(), new OpenIdConnectOptions(), new OpenIdConnectMessage())
        {
            Properties = new AuthenticationProperties { RedirectUri = "/custom-redirect" }
        };

        await CreateEvents().SignedOutCallbackRedirect(context);

        Assert.Equal("/custom-redirect", context.Properties?.RedirectUri);
    }
}
