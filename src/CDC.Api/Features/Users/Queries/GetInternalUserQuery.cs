using CDC.Api.Domain.Common;
using CDC.Api.Features.Users.Dtos;
using CDC.Api.Features.Users.Interfaces;
using MediatR;

namespace CDC.Api.Features.Users.Queries;

/// <summary>
/// Reads the current <c>[dbo].[User]</c> row of an Entra ID-authenticated internal user, by the 'oid' claim, so CDC.Web can keep
/// a signed-in session's permissions in step with the database on every request. Read-only: unlike resolving at sign-in, nothing
/// is linked, backfilled or recorded. A user with no row is returned as a limited-access user.
/// </summary>
public sealed record GetInternalUserQuery : IRequest<Result<InternalUserDto>>
{
    /// <summary>Gets the Entra ID 'oid' claim.</summary>
    public required Guid SsoUserIdInt { get; init; }
}

/// <summary>Handles <see cref="GetInternalUserQuery"/>.</summary>
/// <param name="userService">User application service.</param>
public sealed class GetInternalUserQueryHandler(IUserService userService)
    : IRequestHandler<GetInternalUserQuery, Result<InternalUserDto>>
{
    /// <inheritdoc />
    public async Task<Result<InternalUserDto>> Handle(GetInternalUserQuery request, CancellationToken cancellationToken)
    {
        var user = await userService.GetInternalUserAsync(request.SsoUserIdInt, cancellationToken);

        return Result.Success(new InternalUserDto
        {
            Id = user.Id,
            FullName = user.FullName,
            IsProfileEditor = user.IsProfileEditor,
            IsPolicyProfileUser = user.IsPolicyProfileUser
        });
    }
}
