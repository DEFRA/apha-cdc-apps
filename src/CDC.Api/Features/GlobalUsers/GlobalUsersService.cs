using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using CDC.Api.Domain.Common;
using CDC.Api.Domain.Entities;
using CDC.Api.Domain.Exceptions;
using CDC.Api.Features.GlobalUsers.Commands;
using CDC.Api.Features.GlobalUsers.Dtos;
using CDC.Api.Features.GlobalUsers.Interfaces;
using CDC.Common.Contracts;
using MediatR;

namespace CDC.Api.Features.GlobalUsers;

/// <summary>
/// Default <see cref="IGlobalUsersService"/>: pages the stored procedure's full result in memory
/// (it has no paging parameters) and replicates the legacy <c>GlobalUser</c> validation rules.
/// </summary>
/// <param name="repository">Global users data access.</param>
/// <param name="logger">Structured logger.</param>
public sealed partial class GlobalUsersService(
    IGlobalUsersRepository repository,
    ILogger<GlobalUsersService> logger)
    : IGlobalUsersService
{
    private const int UserNameMaxLength = 50;
    private const int NameMaxLength = 100;
    private const int EmailAddressMaxLength = 50;
    private const int RowVersionLength = 8;
    private const string SsoUserMessage = "SSO users cannot be given global access rights.";
    private const string CannotBeGlobalUserMessage = "This user cannot be made a global user.";
    private const string UserNameMismatchMessage = "The username does not match the user being saved.";
    private const string EmailHeldByAnotherUserMessage = "The email address from the directory is already recorded for another user.";
    private const string EmailHeldByManyUsersMessage = "More than one user record holds the email address from the directory, so it is not clear which one to update.";

    /// <summary>The user record a save updates (<see langword="null"/> when a new one is created), or why the save is refused.</summary>
    /// <param name="User">The record to update, or <see langword="null"/> to create a new one.</param>
    /// <param name="MatchedByEmail">Whether the record was found because it holds the directory email address.</param>
    /// <param name="Refusal">Why the save is refused, or <see langword="null"/> when it can go ahead.</param>
    private readonly record struct SaveTarget(GlobalUser? User, bool MatchedByEmail, string? Refusal)
    {
        public static SaveTarget Update(GlobalUser? user, bool matchedByEmail = false) => new(user, matchedByEmail, null);

        public static SaveTarget Refused(string reason) => new(null, false, reason);
    }

    /// <summary>Matches a legacy-style domain-qualified username (e.g. <c>DOMAIN\username</c>).</summary>
    [GeneratedRegex(@"^\w+([-.]\w+)*\\[\w-]+([\. ][\w-]+)*")]
    private static partial Regex UsernameFormatRegex();

    /// <inheritdoc />
    public async Task<PagedResult<GlobalUserDto>> GetGlobalUsersAsync(
        int pageNumber, int pageSize, GlobalUserSortColumn sortColumn, bool sortDescending, CancellationToken cancellationToken)
    {
        var users = await repository.GetGlobalUsersAsync(cancellationToken);
        logger.RetrievedGlobalUsers(users.Count);

        var effectivePageNumber = Math.Max(1, pageNumber);
        var effectivePageSize = Math.Max(0, pageSize);
        var sorted = Sort(users, sortColumn, sortDescending);

        var page = effectivePageSize > 0
            ? sorted.Skip((effectivePageNumber - 1) * effectivePageSize).Take(effectivePageSize)
            : sorted;

        return new PagedResult<GlobalUserDto>
        {
            Items = [.. page.Select(ToDto)],
            PageNumber = effectivePageNumber,
            PageSize = effectivePageSize,
            TotalRecords = users.Count
        };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GlobalUserDto>> GetUsersWithGlobalRoleAsync(CancellationToken cancellationToken)
    {
        var users = await repository.GetUsersWithGlobalRoleAsync(cancellationToken);
        logger.RetrievedUsersWithGlobalRole(users.Count);

        return [.. Sort(users, GlobalUserSortColumn.FullName, descending: false).Select(ToDto)];
    }

    /// <inheritdoc />
    public async Task<GlobalUserLookupResult> LookupAsync(string userName, string? emailAddress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userName);

        var result = await ClassifyAsync(userName, emailAddress, cancellationToken);
        logger.LookupCompleted(result.Outcome);

        return result;
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> SaveAsync(SaveGlobalUserCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var existing = await repository.GetUserAsync(command.Id, cancellationToken);

        if (!command.IsNew && existing is null)
        {
            return Result.NotFound<Unit>($"Global user '{command.Id}' was not found.");
        }

        var target = await ResolveTargetAsync(command, existing, cancellationToken);
        var refusal = target.Refusal ?? CheckTarget(command, target);

        if (refusal is not null)
        {
            return Result.ValidationFailed<Unit>(refusal);
        }

        var userName = ChooseUserName(command, target.User);
        var validationError = Validate(command, userName, checkUserName: target.User is null);

        if (validationError is not null)
        {
            return Result.ValidationFailed<Unit>(validationError);
        }

        return await SaveUserAsync(ToSaveModel(command, userName, target.User), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<Unit>> DeleteAsync(DeleteGlobalUserCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        logger.RevokingGlobalUser(command.Id);

        try
        {
            await repository.DeleteGlobalUserAsync(command.Id, command.LastUpdated, cancellationToken);

            logger.RevokedGlobalUser(command.Id);

            return Result.Success(Unit.Value);
        }
        catch (ConcurrencyException exception)
        {
            logger.GlobalUserConcurrencyConflict(command.Id);

            return Result.Conflict<Unit>(exception.Message);
        }
    }

    // The directory email address identifies the person: the one user record holding it is the one to update, so an add never creates
    // a second record for someone who already has one. An edit keeps the record it was opened for.
    private async Task<SaveTarget> ResolveTargetAsync(SaveGlobalUserCommand command, GlobalUser? existing, CancellationToken cancellationToken)
    {
        var holders = await FindEmailHoldersAsync(command.EmailAddress, cancellationToken);

        if (holders.Count == 0)
        {
            return SaveTarget.Update(existing);
        }

        if (holders.Count > 1)
        {
            logger.GlobalUserEmailHeldByManyUsers(command.Id, holders.Count);

            return SaveTarget.Refused(EmailHeldByManyUsersMessage);
        }

        var holder = holders[0];

        if (existing is not null && existing.Id == holder.Id)
        {
            return SaveTarget.Update(existing, matchedByEmail: true);
        }

        if (!command.IsNew)
        {
            logger.GlobalUserDirectoryDetailsInUse(command.Id);

            return SaveTarget.Refused(EmailHeldByAnotherUserMessage);
        }

        if (await IsUserManagementSystemAsync(holder.UserName, cancellationToken))
        {
            return SaveTarget.Refused(CannotBeGlobalUserMessage);
        }

        logger.GlobalUserMatchedByEmail(command.Id, holder.Id);

        return SaveTarget.Update(holder, matchedByEmail: true);
    }

    // The directory details were read for the typed username, so they are only saved against the user record that username names or
    // the one that holds the directory email address.
    private static string? CheckTarget(SaveGlobalUserCommand command, SaveTarget target)
    {
        if (target.User is not { } user)
        {
            return null;
        }

        if (user.IsSsoUser)
        {
            return SsoUserMessage;
        }

        var typedUserName = TypedUserName(command);
        var namesTheUser = typedUserName.Length == 0 || string.Equals(typedUserName, user.UserName.Trim(), StringComparison.OrdinalIgnoreCase);

        return target.MatchedByEmail || namesTheUser ? null : UserNameMismatchMessage;
    }

    // An existing user's username is never changed from here, except that adding one keeps the letter case the administrator typed.
    private static string ChooseUserName(SaveGlobalUserCommand command, GlobalUser? target)
    {
        var typedUserName = TypedUserName(command);

        return target is null || (command.IsNew && string.Equals(typedUserName, target.UserName, StringComparison.OrdinalIgnoreCase))
            ? typedUserName
            : target.UserName;
    }

    private static string TypedUserName(SaveGlobalUserCommand command) => command.UserName?.Trim() ?? string.Empty;

    private static GlobalUser ToSaveModel(SaveGlobalUserCommand command, string userName, GlobalUser? target) => new()
    {
        Id = target?.Id ?? command.Id,
        UserName = userName,
        FullName = command.FullName.Trim(),
        Organisation = command.Organisation.Trim(),
        SubscribedToReviewEmails = command.SubscribedToReviewEmails,
        Role = command.Role,
        LastUpdated = ChooseRowVersion(command, target),
        EmailAddress = command.EmailAddress?.Trim(),
        SsoUserIdInt = command.SsoUserIdInt,
        IsInternal = true
    };

    // A record picked by its email address was never shown to the caller, so the row version read a moment ago is used, not the one posted.
    private static byte[] ChooseRowVersion(SaveGlobalUserCommand command, GlobalUser? target)
    {
        if (target is not null && target.Id != command.Id)
        {
            return target.LastUpdated;
        }

        return command.LastUpdated is { Length: RowVersionLength } ? command.LastUpdated : new byte[RowVersionLength];
    }

    private async Task<Result<Unit>> SaveUserAsync(GlobalUser user, CancellationToken cancellationToken)
    {
        logger.SavingGlobalUser(user.Id);

        try
        {
            await repository.SaveGlobalUserAsync(user, cancellationToken);

            logger.SavedGlobalUser(user.Id);

            return Result.Success(Unit.Value);
        }
        catch (ConcurrencyException exception)
        {
            logger.GlobalUserConcurrencyConflict(user.Id);

            return Result.Conflict<Unit>(exception.Message);
        }
        catch (DuplicateUsernameException exception)
        {
            logger.GlobalUserDuplicateUsername(user.Id);

            return Result.ValidationFailed<Unit>(exception.Message);
        }
        catch (DirectoryDetailsInUseException exception)
        {
            logger.GlobalUserDirectoryDetailsInUse(user.Id);

            return Result.ValidationFailed<Unit>(exception.Message);
        }
    }

    // An address that cannot be stored is reported by Validate, so it is not searched for.
    private async Task<IReadOnlyList<GlobalUser>> FindEmailHoldersAsync(string? emailAddress, CancellationToken cancellationToken)
    {
        var email = emailAddress?.Trim();

        return IsStorableEmail(email) ? await repository.FindUsersByEmailAddressAsync(email, cancellationToken) : [];
    }

    private async Task<bool> IsUserManagementSystemAsync(string userName, CancellationToken cancellationToken) =>
        (await repository.FindUserByUsernameAsync(userName, cancellationToken))?.IsUserManagementSystem == true;

    private async Task<GlobalUserLookupResult> ClassifyAsync(string userName, string? emailAddress, CancellationToken cancellationToken)
    {
        // The directory email address identifies the person: a user record that holds it is the one to update, whatever its username.
        var holders = await FindEmailHoldersAsync(emailAddress, cancellationToken);

        var known = holders.Count == 1
            ? await ClassifyHolderAsync(holders[0], userName, cancellationToken)
            : await ClassifyByUserNameAsync(userName, cancellationToken);

        if (known is not null)
        {
            return known;
        }

        if (!UsernameFormatRegex().IsMatch(userName))
        {
            return new GlobalUserLookupResult { Outcome = GlobalUserLookupOutcome.InvalidFormat };
        }

        // The directory (Microsoft Graph) check is made by CDC.Web, which holds the Entra credentials.
        return new GlobalUserLookupResult
        {
            Outcome = GlobalUserLookupOutcome.NewUser,
            Id = Guid.NewGuid(),
            UserName = userName,
            FullName = string.Empty,
            Organisation = string.Empty,
            LastUpdated = new byte[RowVersionLength]
        };
    }

    private async Task<GlobalUserLookupResult?> ClassifyHolderAsync(GlobalUser holder, string userName, CancellationToken cancellationToken) =>
        await IsUserManagementSystemAsync(holder.UserName, cancellationToken)
            ? new GlobalUserLookupResult { Outcome = GlobalUserLookupOutcome.Blocked }
            : ToExistingUserResult(holder, userName);

    private async Task<GlobalUserLookupResult?> ClassifyByUserNameAsync(string userName, CancellationToken cancellationToken)
    {
        var match = await repository.FindUserByUsernameAsync(userName, cancellationToken);

        if (match is null)
        {
            return null;
        }

        if (match.IsUserManagementSystem)
        {
            return new GlobalUserLookupResult { Outcome = GlobalUserLookupOutcome.Blocked };
        }

        var user = await repository.GetUserAsync(match.Id, cancellationToken);

        return user is null ? null : ToExistingUserResult(user, userName);
    }

    private static GlobalUserLookupResult ToExistingUserResult(GlobalUser user, string userName) =>
        user.IsSsoUser
            ? new GlobalUserLookupResult { Outcome = GlobalUserLookupOutcome.SsoUser }
            : new GlobalUserLookupResult
            {
                Outcome = GlobalUserLookupOutcome.ExistingUser,
                Id = user.Id,
                // The database matches usernames regardless of case; show what was typed.
                UserName = userName,
                FullName = user.FullName,
                Organisation = user.Organisation,
                Role = user.Role,
                SubscribedToReviewEmails = user.SubscribedToReviewEmails,
                LastUpdated = user.LastUpdated
            };

    /// <summary>Returns the first validation failure message, or <see langword="null"/> when the change is valid.</summary>
    private static string? Validate(SaveGlobalUserCommand command, string userName, bool checkUserName)
    {
        // Stored usernames (e.g. Entra-style) need not match the legacy Domain\UserId format.
        if (checkUserName && (string.IsNullOrWhiteSpace(userName) || userName.Length > UserNameMaxLength || !UsernameFormatRegex().IsMatch(userName)))
        {
            return "Enter a username in the format Domain\\UserId.";
        }

        if (command.Role is not (GlobalUserRole.ProfileEditor or GlobalUserRole.PolicyProfileUser))
        {
            return "Select a valid role.";
        }

        if (string.IsNullOrWhiteSpace(command.FullName))
        {
            return "Enter a full name.";
        }

        if (command.FullName.Trim().Length > NameMaxLength)
        {
            return $"Full name must be {NameMaxLength} characters or fewer.";
        }

        if (string.IsNullOrWhiteSpace(command.Organisation))
        {
            return "Enter an organisation.";
        }

        if (command.Organisation.Trim().Length > NameMaxLength)
        {
            return $"Organisation must be {NameMaxLength} characters or fewer.";
        }

        return ValidateDirectoryDetails(command.EmailAddress, command.SsoUserIdInt);
    }

    // Both are read from the directory by CDC.Web and recorded on every save. [User].EmailAddress is varchar(50).
    private static string? ValidateDirectoryDetails(string? emailAddress, Guid? ssoUserIdInt)
    {
        var email = emailAddress?.Trim();

        if (string.IsNullOrEmpty(email))
        {
            return "The user's email address is required. It is read from the directory.";
        }

        if (!IsStorableEmail(email))
        {
            return $"The user's email address must contain an @ and be {EmailAddressMaxLength} characters or fewer.";
        }

        return ssoUserIdInt is { } objectId && objectId != Guid.Empty
            ? null
            : "The user's directory object id is required. It is read from the directory.";
    }

    private static bool IsStorableEmail([NotNullWhen(true)] string? email) =>
        !string.IsNullOrEmpty(email) && email.Length <= EmailAddressMaxLength && email.Contains('@', StringComparison.Ordinal);

    private static IEnumerable<GlobalUser> Sort(IEnumerable<GlobalUser> users, GlobalUserSortColumn column, bool descending)
    {
        Func<GlobalUser, string> key = column switch
        {
            GlobalUserSortColumn.UserName => user => user.UserName,
            GlobalUserSortColumn.Organisation => user => user.Organisation,
            // Legacy sorted on the role's name, not its numeric value.
            GlobalUserSortColumn.Role => user => user.Role.ToString(),
            _ => user => user.FullName
        };

        return descending
            ? users.OrderByDescending(key, StringComparer.OrdinalIgnoreCase)
            : users.OrderBy(key, StringComparer.OrdinalIgnoreCase);
    }

    private static GlobalUserDto ToDto(GlobalUser user) => new()
    {
        Id = user.Id,
        UserName = user.UserName,
        FullName = user.FullName,
        Organisation = user.Organisation,
        Role = user.Role,
        SubscribedToReviewEmails = user.SubscribedToReviewEmails,
        LastUpdated = user.LastUpdated
    };
}
