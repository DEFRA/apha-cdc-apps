using CDC.Api.Domain.Common;
using CDC.Api.Features.Users.Dtos;
using CDC.Api.Features.Users.Interfaces;
using MediatR;

namespace CDC.Api.Features.Users.Queries;

/// <summary>
/// Reads the current role flags of an internal user by their <c>[dbo].[User].Id</c>, so CDC.Web can keep the session of a user who
/// signed in without an Entra ID object id (LoadTesting) in step with the database. Read-only. A user with no row is returned as a
/// limited-access user. The display name is not read, so it comes back empty.
/// </summary>
public sealed record GetInternalUserByIdQuery : IRequest<Result<InternalUserDto>>
{
    /// <summary>Gets the user's <c>[dbo].[User].Id</c>.</summary>
    public required Guid UserId { get; init; }
}

/// <summary>Handles <see cref="GetInternalUserByIdQuery"/>.</summary>
/// <param name="userService">User application service.</param>
public sealed class GetInternalUserByIdQueryHandler(IUserService userService)
    : IRequestHandler<GetInternalUserByIdQuery, Result<InternalUserDto>>
{
    /// <inheritdoc />
    public async Task<Result<InternalUserDto>> Handle(GetInternalUserByIdQuery request, CancellationToken cancellationToken)
    {
        var user = await userService.GetInternalUserByIdAsync(request.UserId, cancellationToken);

        return Result.Success(new InternalUserDto
        {
            Id = user.Id,
            FullName = user.FullName,
            IsProfileEditor = user.IsProfileEditor,
            IsPolicyProfileUser = user.IsPolicyProfileUser
        });
    }
}
