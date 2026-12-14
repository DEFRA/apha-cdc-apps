using CDC.Api.Domain.Common;
using CDC.Api.Domain.Entities;
using CDC.Api.Features.Users.Commands;

namespace CDC.Api.Features.Users.Interfaces;

/// <summary>
/// Resolves the <c>[dbo].[User]</c> row for an authenticated CIDM (external) or Entra ID
/// (internal) user.
/// </summary>
public interface IUserService
{
    /// <summary>
    /// Finds the user by SsoUserIdExt first. If no row has that SsoUserIdExt yet - true for every
    /// user's first CIDM sign-in - falls back to matching by email. A row found by email is only
    /// linked to this SsoUserIdExt if it is already an external user (has a legacy SsoUserId);
    /// otherwise the sign-in is denied. If no row matches either value, a new external user is
    /// provisioned.
    /// </summary>
    /// <param name="command">The CIDM claims to resolve against.</param>
    /// <param name="cancellationToken">Cancels the database calls.</param>
    /// <returns>
    /// The resolved user on success; <see cref="ResultStatus.Forbidden"/> when the email belongs
    /// to an existing non-external user.
    /// </returns>
    Task<Result<ExternalUser>> ResolveExternalUserAsync(ResolveExternalUserCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the user by SsoUserIdInt first. If no row has that SsoUserIdInt yet - true for every
    /// user's first Entra ID sign-in - falls back to matching by user name, backfilling SsoUserIdInt
    /// on that row so every subsequent sign-in matches directly. If no row matches either value, no row is
    /// created: a limited-access user is returned (<see cref="Guid.Empty"/> identifier, <c>IsProfileEditor</c> and
    /// <c>IsPolicyProfileUser</c> both <see langword="false"/>), as legacy did.
    /// </summary>
    /// <param name="command">The Entra ID claims to resolve against.</param>
    /// <param name="cancellationToken">Cancels the database calls.</param>
    /// <returns>The matched user, or a limited-access user when none matches.</returns>
    Task<Result<InternalUser>> ResolveInternalUserAsync(ResolveInternalUserCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the current row of an internal user by SsoUserIdInt alone, so a signed-in session can be kept in step with it. Read-only:
    /// nothing is linked, backfilled or recorded. A user with no row - never added, or deleted since - is returned as a limited-access user.
    /// </summary>
    /// <param name="ssoUserIdInt">The Entra ID 'oid' claim.</param>
    /// <param name="cancellationToken">Cancels the database call.</param>
    /// <returns>The matched user, or a limited-access user when none matches.</returns>
    Task<InternalUser> GetInternalUserAsync(Guid ssoUserIdInt, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the current role flags of an internal user by their <c>[dbo].[User].Id</c>, so the session of a user who signed in without
    /// an Entra ID object id (LoadTesting) can be kept in step with the database. It is the record every request already reads for its
    /// acting user. Read-only. A user with no row - deleted since - is returned as a limited-access user. The name is not read.
    /// </summary>
    /// <param name="userId">The user's <c>[dbo].[User].Id</c>.</param>
    /// <param name="cancellationToken">Cancels the database call.</param>
    /// <returns>The user's current role flags, or a limited-access user when there is no such row.</returns>
    Task<InternalUser> GetInternalUserByIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the one user holding an email address and checks that the user could sign in as the kind of user asked for, so
    /// CDC.Web's LoadTesting can sign that user in without the identity provider. Read-only: nothing is linked, backfilled or created.
    /// </summary>
    /// <param name="command">The email address and the kind of sign-in wanted.</param>
    /// <param name="cancellationToken">Cancels the database call.</param>
    /// <returns>
    /// The user on success; <see cref="ResultStatus.NotFound"/> when no user holds the address; <see cref="ResultStatus.Conflict"/>
    /// when several do; <see cref="ResultStatus.Forbidden"/> when the user could not sign in as that kind of user.
    /// </returns>
    Task<Result<ExternalUser>> LookUpByEmailAsync(LookUpUserByEmailCommand command, CancellationToken cancellationToken);
}
