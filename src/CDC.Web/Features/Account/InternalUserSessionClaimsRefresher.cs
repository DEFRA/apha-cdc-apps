using System.Security.Claims;
using CDC.Auth.Entra;
using CDC.Auth.Entra.Claims;
using CDC.Common.Auth;
using CDC.Web.Features.LoadTesting;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using Polly;

namespace CDC.Web.Features.Account;

/// <summary>
/// Keeps an Entra ID-authenticated internal user's session in step with their <c>[dbo].[User]</c> row on every request, so a role
/// granted or revoked - or a user deleted - takes effect on the very next request instead of when the session ends. The role
/// flags, the user id and the display name are the claims <see cref="InternalUserResolver"/> added at sign-in; they are replaced
/// with what CDC.Api reads from the database now. A user whose row is gone is left as a limited-access user: no id, no roles,
/// as a fresh sign-in would give them.
/// </summary>
/// <remarks>
/// A session is left exactly as it is when the principal is not an Entra ID one, carries neither an object id nor (for a LoadTesting
/// session, which no identity provider took part in) a user id, or CDC.Api cannot be reached: CDC.Api reads the user's flags from the
/// database on every call anyway, so this never grants more than it allows.
/// </remarks>
/// <param name="apiClient">Reads the user's current record from CDC.Api.</param>
/// <param name="logger">Logs permission changes and lookup failures.</param>
public sealed partial class InternalUserSessionClaimsRefresher(IApiClient apiClient, ILogger<InternalUserSessionClaimsRefresher> logger) : ISessionClaimsRefresher
{
    /// <inheritdoc />
    public async Task<bool> RefreshAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);

        if (principal.Identity is not ClaimsIdentity { IsAuthenticated: true } identity
            || !identity.HasClaim(ExternalUserClaimTypes.AuthenticationProvider, EntraAuthenticationDefaults.AuthenticationScheme))
        {
            return false;
        }

        // A real Entra ID session is looked up by its object id. A LoadTesting session has none, since no identity provider was
        // involved, so it is looked up by the user id it was signed in with, which is what every call to CDC.Api already names.
        bool byUserId;
        Guid key;
        if (TryReadObjectId(identity, out var ssoUserIdInt))
        {
            byUserId = false;
            key = ssoUserIdInt;
        }
        else if (IsLoadTestingSession(identity) && TryReadUserId(identity, out var userId))
        {
            byUserId = true;
            key = userId;
        }
        else
        {
            return false;
        }

        ResolveInternalUserResult result;
        try
        {
            result = byUserId
                ? await apiClient.GetInternalUserByIdAsync(key, cancellationToken)
                : await apiClient.GetInternalUserAsync(key, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or NotSupportedException or ExecutionRejectedException)
        {
            LogLookupFailed(key, exception);
            return false;
        }

        if (result is not { Outcome: ResolveInternalUserOutcome.Success, User: { } user })
        {
            LogLookupRejected(key, result.Outcome);
            return false;
        }

        var changed = SetClaim(identity, ExternalUserClaimTypes.InternalUserId, user.Id.ToString());
        changed |= SetClaim(identity, ExternalUserClaimTypes.IsProfileEditor, user.IsProfileEditor.ToString());
        changed |= SetClaim(identity, ExternalUserClaimTypes.IsPolicyProfileUser, user.IsPolicyProfileUser.ToString());

        // A limited-access user has no row to take a name from, so they keep the name they signed in with, and a lookup by user id
        // does not read the name at all.
        if (user.Id != Guid.Empty && !string.IsNullOrEmpty(user.FullName))
        {
            changed |= SetClaim(identity, ExternalUserClaimTypes.FullName, user.FullName);
        }

        if (changed)
        {
            LogPermissionsChanged(key, user.Id, user.IsProfileEditor, user.IsPolicyProfileUser);
        }

        return changed;
    }

    private static bool IsLoadTestingSession(ClaimsIdentity identity) =>
        identity.HasClaim(LoadTestingDefaults.SessionClaimType, bool.TrueString);

    // A session already turned into a limited-access one holds the empty id, which names nobody.
    private static bool TryReadUserId(ClaimsIdentity identity, out Guid userId) =>
        Guid.TryParse(identity.FindFirst(ExternalUserClaimTypes.InternalUserId)?.Value, out userId) && userId != Guid.Empty;

    // Only the object id claim counts: the sign-in's name identifier fallback may be the pairwise 'sub', and looking that up would
    // find no row and strip the user's roles.
    private static bool TryReadObjectId(ClaimsIdentity identity, out Guid ssoUserIdInt) =>
        Guid.TryParse(
            identity.FindFirst(EntraClaimTypes.ObjectId)?.Value ?? identity.FindFirst(EntraClaimTypes.ObjectIdLongClaimUri)?.Value,
            out ssoUserIdInt);

    private static bool SetClaim(ClaimsIdentity identity, string claimType, string value)
    {
        var existing = identity.FindAll(claimType).ToList();
        if (existing.Count == 1 && existing[0].Value == value)
        {
            return false;
        }

        foreach (var claim in existing)
        {
            identity.RemoveClaim(claim);
        }

        identity.AddClaim(new Claim(claimType, value));
        return true;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Permissions of internal user (key={UserKey}) changed in the database; session updated: UserId={UserId}, IsProfileEditor={IsProfileEditor}, IsPolicyProfileUser={IsPolicyProfileUser}")]
    private partial void LogPermissionsChanged(Guid userKey, Guid userId, bool isProfileEditor, bool isPolicyProfileUser);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read the current permissions of internal user (key={UserKey}) from CDC.Api; the session is unchanged")]
    private partial void LogLookupFailed(Guid userKey, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "CDC.Api could not return the current permissions of internal user (key={UserKey}), outcome {Outcome}; the session is unchanged")]
    private partial void LogLookupRejected(Guid userKey, ResolveInternalUserOutcome outcome);
}
