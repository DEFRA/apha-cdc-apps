using CDC.Api.Domain.Entities;

namespace CDC.Api.Features.GlobalUsers.Interfaces;

/// <summary>
/// Data access for global users. Backed by the same stored procedures the legacy
/// <c>GlobalUserList</c> CSLA object used.
/// </summary>
public interface IGlobalUsersRepository
{
    /// <summary>
    /// Reads every internal user via <c>spgaInternalUser</c>: linked to an Entra ID identity (<c>SsoUserIdInt</c> set) or flagged as
    /// internal (<c>IsInternal</c> = 1), ordered by full name, including those who hold no global role.
    /// </summary>
    /// <param name="cancellationToken">Cancels the database call.</param>
    /// <returns>Every global user; empty when there are none.</returns>
    Task<IReadOnlyList<GlobalUser>> GetGlobalUsersAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Reads every user holding a global role via <c>spgaGlobalUser</c>, ordered by full name, whether or not they have signed
    /// in through Entra ID.
    /// </summary>
    /// <param name="cancellationToken">Cancels the database call.</param>
    /// <returns>Every user with a global role; empty when there are none.</returns>
    Task<IReadOnlyList<GlobalUser>> GetUsersWithGlobalRoleAsync(CancellationToken cancellationToken);

    /// <summary>Reads one user via <c>spgUser</c>.</summary>
    /// <param name="userId">The user to read.</param>
    /// <param name="cancellationToken">Cancels the database call.</param>
    /// <returns>The user, or <see langword="null"/> when no such user exists.</returns>
    Task<GlobalUser?> GetUserAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Looks a user up by username via <c>spgUserAuthorisation</c>.</summary>
    /// <param name="userName">The username to look up.</param>
    /// <param name="cancellationToken">Cancels the database call.</param>
    /// <returns>The matching user, or <see langword="null"/> when no such username exists.</returns>
    Task<UserVerification?> FindUserByUsernameAsync(string userName, CancellationToken cancellationToken);

    /// <summary>
    /// Reads every user holding an email address via <c>spgUserByEmailAddress</c>. The address is not unique in the database, so
    /// more than one user can come back.
    /// </summary>
    /// <param name="emailAddress">The email address to look for.</param>
    /// <param name="cancellationToken">Cancels the database call.</param>
    /// <returns>The users holding the address; empty when none does.</returns>
    Task<IReadOnlyList<GlobalUser>> FindUsersByEmailAddressAsync(string emailAddress, CancellationToken cancellationToken);

    /// <summary>
    /// Inserts or updates a user's global role and details via <c>spiGlobalUser</c>, recording the user's email address and
    /// directory object id and, when <see cref="GlobalUser.IsInternal"/> is set, marking the user as internal.
    /// </summary>
    /// <param name="user">The user to save. <see cref="GlobalUser.LastUpdated"/> is the row version read earlier.</param>
    /// <param name="cancellationToken">Cancels the database call.</param>
    /// <exception cref="Domain.Exceptions.ConcurrencyException">Thrown when the row version no longer matches.</exception>
    /// <exception cref="Domain.Exceptions.DuplicateUsernameException">Thrown when a new user's username is already in use.</exception>
    /// <exception cref="Domain.Exceptions.DirectoryDetailsInUseException">Thrown when another user already holds the email address or the directory account.</exception>
    Task SaveGlobalUserAsync(GlobalUser user, CancellationToken cancellationToken);

    /// <summary>Revokes a user's global role via <c>spdGlobalUser</c>.</summary>
    /// <param name="userId">The user whose role is revoked.</param>
    /// <param name="lastUpdated">The row version last read for this user.</param>
    /// <param name="cancellationToken">Cancels the database call.</param>
    /// <exception cref="Domain.Exceptions.ConcurrencyException">Thrown when the row version no longer matches.</exception>
    Task DeleteGlobalUserAsync(Guid userId, byte[] lastUpdated, CancellationToken cancellationToken);
}
