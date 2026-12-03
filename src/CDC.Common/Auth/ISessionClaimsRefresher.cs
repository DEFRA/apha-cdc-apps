using System.Security.Claims;

namespace CDC.Common.Auth;

/// <summary>
/// Brings the permission claims of a signed-in session back in step with the application's own user record. The session cookie
/// carries the claims it was issued with, so without this a change made to a user's permissions - or the user's removal - would
/// only take effect when the session ended. <see cref="TokenRefreshCookieEvents"/> calls it on every request that is not passive.
/// </summary>
public interface ISessionClaimsRefresher
{
    /// <summary>Updates the claims of <paramref name="principal"/> in place when the user's record has changed.</summary>
    /// <param name="principal">The principal read from the session cookie.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    /// <returns>
    /// <see langword="true"/> when claims were changed, so the session cookie must be re-issued; <see langword="false"/> when
    /// nothing changed, the principal is not one this refresher handles, or the record could not be read (the session is kept as it is).
    /// </returns>
    Task<bool> RefreshAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);
}
