using CDC.Api.Domain.Common;
using CDC.Api.Features.GlobalUsers.Dtos;
using CDC.Api.Features.GlobalUsers.Interfaces;
using CDC.Common.Contracts;
using MediatR;

namespace CDC.Api.Features.GlobalUsers.Queries;

/// <summary>Retrieves one page of global users: the users linked to an Entra ID identity.</summary>
/// <param name="PageNumber">The 1-based page to return.</param>
/// <param name="PageSize">Items per page, or 0/negative for every user on a single page.</param>
/// <param name="SortColumn">The column to sort by before paging.</param>
/// <param name="SortDescending">Whether to sort in descending order.</param>
public sealed record GetGlobalUsersQuery(
    int PageNumber,
    int PageSize,
    GlobalUserSortColumn SortColumn = GlobalUserSortColumn.FullName,
    bool SortDescending = false) : IRequest<Result<PagedResult<GlobalUserDto>>>;

/// <summary>Handles <see cref="GetGlobalUsersQuery"/>.</summary>
/// <param name="service">Global users application service.</param>
public sealed class GetGlobalUsersQueryHandler(IGlobalUsersService service)
    : IRequestHandler<GetGlobalUsersQuery, Result<PagedResult<GlobalUserDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<GlobalUserDto>>> Handle(GetGlobalUsersQuery request, CancellationToken cancellationToken) =>
        Result.Success(await service.GetGlobalUsersAsync(
            request.PageNumber, request.PageSize, request.SortColumn, request.SortDescending, cancellationToken));
}

/// <summary>Retrieves every user who holds a global role, whether or not they have signed in through Entra ID.</summary>
public sealed record GetUsersWithGlobalRoleQuery : IRequest<Result<IReadOnlyList<GlobalUserDto>>>;

/// <summary>Handles <see cref="GetUsersWithGlobalRoleQuery"/>.</summary>
/// <param name="service">Global users application service.</param>
public sealed class GetUsersWithGlobalRoleQueryHandler(IGlobalUsersService service)
    : IRequestHandler<GetUsersWithGlobalRoleQuery, Result<IReadOnlyList<GlobalUserDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<GlobalUserDto>>> Handle(GetUsersWithGlobalRoleQuery request, CancellationToken cancellationToken) =>
        Result.Success(await service.GetUsersWithGlobalRoleAsync(cancellationToken));
}

/// <summary>Looks a username up for the "Add global user" step. Mirrors the legacy <c>btnLookup_Click</c>.</summary>
/// <param name="UserName">The username to look up.</param>
/// <param name="EmailAddress">The email address the directory holds for the username, when known. A user record holding it is found whatever its username.</param>
public sealed record LookupGlobalUserQuery(string UserName, string? EmailAddress = null) : IRequest<Result<GlobalUserLookupResult>>;

/// <summary>Handles <see cref="LookupGlobalUserQuery"/>.</summary>
/// <param name="service">Global users application service.</param>
public sealed class LookupGlobalUserQueryHandler(IGlobalUsersService service)
    : IRequestHandler<LookupGlobalUserQuery, Result<GlobalUserLookupResult>>
{
    /// <inheritdoc />
    public async Task<Result<GlobalUserLookupResult>> Handle(LookupGlobalUserQuery request, CancellationToken cancellationToken) =>
        Result.Success(await service.LookupAsync(request.UserName, request.EmailAddress, cancellationToken));
}
