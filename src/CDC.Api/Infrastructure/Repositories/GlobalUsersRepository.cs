using System.Data;
using System.Data.Common;
using CDC.Api.Domain.Entities;
using CDC.Api.Domain.Exceptions;
using CDC.Api.Features.GlobalUsers;
using CDC.Api.Features.GlobalUsers.Interfaces;
using CDC.Common.Contracts;
using Dapper;

namespace CDC.Api.Infrastructure.Repositories;

/// <summary>
/// Dapper implementation of <see cref="IGlobalUsersRepository"/>. The Global users list is the internal users: those linked to an
/// Entra ID identity (<c>SsoUserIdInt</c> set) or flagged as internal (<c>IsInternal</c>), whether or not they hold a global role.
/// </summary>
/// <param name="connectionFactory">Opens connections to the Surveillance Profiles database.</param>
/// <param name="logger">Structured logger.</param>
public sealed class GlobalUsersRepository(IDbConnectionFactory connectionFactory, ILogger<GlobalUsersRepository> logger)
    : IGlobalUsersRepository
{
    private const string GetInternalUsersProcedure = "spgaInternalUser";
    private const string GetRoleHoldersProcedure = "spgaGlobalUser";
    private const string GetUserProcedure = "spgUser";
    private const string FindByUsernameProcedure = "spgUserAuthorisation";
    private const string SaveProcedure = "spiGlobalUser";
    private const string DeleteProcedure = "spdGlobalUser";

    /// <summary>The message the stored procedures raise when the row version has moved on.</summary>
    private const string ConcurrencyMessageFragment = "edited by another user";

    /// <summary>The message <c>spiGlobalUser</c> raises when a new user's username is already in use.</summary>
    private const string DuplicateUsernameMessageFragment = "already a user with the specified username";

    /// <summary>The message <c>spiGlobalUser</c> raises when another user already holds the email address.</summary>
    private const string DuplicateEmailMessageFragment = "already a user with the specified email address";

    /// <summary>The message <c>spiGlobalUser</c> raises when another user is already linked to the directory account.</summary>
    private const string DirectoryAccountLinkedMessageFragment = "directory account is already linked";

    /// <summary>The unique index on <c>SsoUserIdInt</c>, which reports the same conflict when two saves race past the procedure's check.</summary>
    private const string SsoUserIdIntIndexName = "IX_User_SsoUserIdInt";

    private const int RowVersionLength = 8;
    private const int UserNameMaxLength = 50;
    private const int NameMaxLength = 100;
    private const int EmailMaxLength = 50;

    /// <inheritdoc />
    public Task<IReadOnlyList<GlobalUser>> GetGlobalUsersAsync(CancellationToken cancellationToken) =>
        ReadUsersAsync(GetInternalUsersProcedure, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<GlobalUser>> GetUsersWithGlobalRoleAsync(CancellationToken cancellationToken) =>
        ReadUsersAsync(GetRoleHoldersProcedure, cancellationToken);

    private async Task<IReadOnlyList<GlobalUser>> ReadUsersAsync(string procedure, CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);

        try
        {
            await using var reader = await connection.ExecuteReaderAsync(new CommandDefinition(
                procedure,
                commandType: CommandType.StoredProcedure,
                cancellationToken: cancellationToken));

            var users = new List<GlobalUser>();

            while (await reader.ReadAsync(cancellationToken))
            {
                users.Add(new GlobalUser
                {
                    Id = reader.GetGuid(0),
                    UserName = reader.GetString(1),
                    FullName = reader.GetString(2),
                    Organisation = reader.GetString(3),
                    SubscribedToReviewEmails = reader.GetBoolean(4),
                    Role = ToRole(reader.GetBoolean(5), reader.GetBoolean(6)),
                    LastUpdated = (byte[])reader.GetValue(reader.GetOrdinal("LastUpdated"))
                });
            }

            return users;
        }
        catch (DbException exception)
        {
            logger.StoredProcedureFailed(exception, procedure);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<GlobalUser?> GetUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);

        try
        {
            await using var reader = await connection.ExecuteReaderAsync(new CommandDefinition(
                GetUserProcedure,
                new { UserId = userId },
                commandType: CommandType.StoredProcedure,
                cancellationToken: cancellationToken));

            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            var ssoUserId = reader.IsDBNull(7) ? Guid.Empty : reader.GetGuid(7);

            return new GlobalUser
            {
                Id = reader.GetGuid(0),
                UserName = reader.GetString(1),
                FullName = reader.GetString(2),
                Organisation = reader.GetString(3),
                SubscribedToReviewEmails = reader.GetBoolean(4),
                Role = ToRole(reader.GetBoolean(5), reader.GetBoolean(6)),
                IsSsoUser = ssoUserId != Guid.Empty,
                LastUpdated = (byte[])reader.GetValue(reader.GetOrdinal("LastUpdated"))
            };
        }
        catch (DbException exception)
        {
            logger.StoredProcedureFailed(exception, GetUserProcedure);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<UserVerification?> FindUserByUsernameAsync(string userName, CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);

        try
        {
            await using var reader = await connection.ExecuteReaderAsync(new CommandDefinition(
                FindByUsernameProcedure,
                new { UserName = userName },
                commandType: CommandType.StoredProcedure,
                cancellationToken: cancellationToken));

            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            return new UserVerification
            {
                Id = reader.GetGuid(0),
                IsUserManagementSystem = reader.GetBoolean(7)
            };
        }
        catch (DbException exception)
        {
            logger.StoredProcedureFailed(exception, FindByUsernameProcedure);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GlobalUser>> FindUsersByEmailAddressAsync(string emailAddress, CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);

        try
        {
            var parameters = new DynamicParameters();
            parameters.Add("@EmailAddress", emailAddress, DbType.AnsiString, size: EmailMaxLength);

            await using var reader = await connection.ExecuteReaderAsync(new CommandDefinition(
                UserStoredProcedures.GetByEmailAddress,
                parameters,
                commandType: CommandType.StoredProcedure,
                cancellationToken: cancellationToken));

            var users = new List<GlobalUser>();

            while (await reader.ReadAsync(cancellationToken))
            {
                users.Add(ReadEmailHolder(reader));
            }

            return users;
        }
        catch (DbException exception)
        {
            logger.StoredProcedureFailed(exception, UserStoredProcedures.GetByEmailAddress);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task SaveGlobalUserAsync(GlobalUser user, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);

        await using var connection = await OpenConnectionAsync(cancellationToken);

        try
        {
            var parameters = new DynamicParameters();
            parameters.Add("@UserId", user.Id, DbType.Guid);
            parameters.Add("@UserName", user.UserName, DbType.AnsiString, size: UserNameMaxLength);
            parameters.Add("@FullName", user.FullName, DbType.AnsiString, size: NameMaxLength);
            parameters.Add("@Organisation", user.Organisation, DbType.AnsiString, size: NameMaxLength);
            parameters.Add("@SubscribedToReviewEmails", user.SubscribedToReviewEmails, DbType.Boolean);
            parameters.Add("@IsProfileEditor", user.Role == GlobalUserRole.ProfileEditor, DbType.Boolean);
            parameters.Add("@IsPolicyProfileUser", user.Role == GlobalUserRole.PolicyProfileUser, DbType.Boolean);
            parameters.Add("@LastUpdated", user.LastUpdated, DbType.Binary, size: RowVersionLength);
            parameters.Add("@EmailAddress", user.EmailAddress, DbType.AnsiString, size: EmailMaxLength);
            parameters.Add("@SsoUserIdInt", user.SsoUserIdInt, DbType.Guid);
            parameters.Add("@IsInternal", user.IsInternal, DbType.Boolean);
            parameters.Add("@NewLastUpdated", null, DbType.Binary, ParameterDirection.Output, RowVersionLength);

            await connection.ExecuteAsync(new CommandDefinition(
                SaveProcedure,
                parameters,
                commandType: CommandType.StoredProcedure,
                cancellationToken: cancellationToken));
        }
        catch (DbException exception)
        {
            logger.StoredProcedureFailed(exception, SaveProcedure);

            if (HasMessage(exception, DuplicateUsernameMessageFragment))
            {
                throw new DuplicateUsernameException($"The username '{user.UserName}' is already in use.", exception);
            }

            if (HasMessage(exception, DuplicateEmailMessageFragment))
            {
                throw new DirectoryDetailsInUseException("The email address from the directory is already recorded for another user.", exception);
            }

            if (HasMessage(exception, DirectoryAccountLinkedMessageFragment) || HasMessage(exception, SsoUserIdIntIndexName))
            {
                throw new DirectoryDetailsInUseException("The directory account is already linked to another user.", exception);
            }

            throw HasMessage(exception, ConcurrencyMessageFragment)
                ? new ConcurrencyException($"Global user '{user.Id}' has been edited by another user. Re-read the user and try again.", exception)
                : exception;
        }
    }

    /// <inheritdoc />
    public async Task DeleteGlobalUserAsync(Guid userId, byte[] lastUpdated, CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);

        try
        {
            var parameters = new DynamicParameters();
            parameters.Add("@UserId", userId, DbType.Guid);
            parameters.Add("@LastUpdated", lastUpdated, DbType.Binary, size: RowVersionLength);
            parameters.Add("@NewLastUpdated", null, DbType.Binary, ParameterDirection.Output, RowVersionLength);

            await connection.ExecuteAsync(new CommandDefinition(
                DeleteProcedure,
                parameters,
                commandType: CommandType.StoredProcedure,
                cancellationToken: cancellationToken));
        }
        catch (DbException exception)
        {
            logger.StoredProcedureFailed(exception, DeleteProcedure);

            throw HasMessage(exception, ConcurrencyMessageFragment)
                ? new ConcurrencyException($"Global user '{userId}' has been edited by another user. Re-read the user and try again.", exception)
                : exception;
        }
    }

    private static GlobalUserRole ToRole(bool isProfileEditor, bool isPolicyProfileUser)
    {
        if (isProfileEditor)
        {
            return GlobalUserRole.ProfileEditor;
        }

        return isPolicyProfileUser ? GlobalUserRole.PolicyProfileUser : GlobalUserRole.None;
    }

    // Columns are read by name: the procedure is shared with CIDM sign-in and gained SsoUserIdInt in a later script.
    private static GlobalUser ReadEmailHolder(DbDataReader reader)
    {
        var ssoUserIdOrdinal = reader.GetOrdinal("SsoUserId");

        return new GlobalUser
        {
            Id = reader.GetGuid(reader.GetOrdinal("Id")),
            UserName = reader.GetString(reader.GetOrdinal("UserName")),
            FullName = reader.GetString(reader.GetOrdinal("FullName")),
            Organisation = reader.GetString(reader.GetOrdinal("Organisation")),
            SubscribedToReviewEmails = reader.GetBoolean(reader.GetOrdinal("SubscribedToReviewEmails")),
            Role = ToRole(reader.GetBoolean(reader.GetOrdinal("IsProfileEditor")), reader.GetBoolean(reader.GetOrdinal("IsPolicyProfileUser"))),
            IsSsoUser = !reader.IsDBNull(ssoUserIdOrdinal) && reader.GetGuid(ssoUserIdOrdinal) != Guid.Empty,
            LastUpdated = (byte[])reader.GetValue(reader.GetOrdinal("LastUpdated"))
        };
    }

    private static bool HasMessage(DbException exception, string fragment) =>
        exception.Message.Contains(fragment, StringComparison.OrdinalIgnoreCase);

    private async Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = connectionFactory.CreateConnection();

        if (connection is not DbConnection dbConnection)
        {
            connection.Dispose();
            throw new InvalidOperationException(
                $"{nameof(GlobalUsersRepository)} requires a {nameof(DbConnection)} so that database calls can be awaited.");
        }

        try
        {
            await dbConnection.OpenAsync(cancellationToken);
            return dbConnection;
        }
        catch (DbException exception)
        {
            logger.StoredProcedureFailed(exception, "OpenConnection");
            await dbConnection.DisposeAsync();
            throw;
        }
    }
}
