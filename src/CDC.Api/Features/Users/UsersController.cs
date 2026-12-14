using CDC.Api.Application.Extensions;
using CDC.Api.Features.Users.Commands;
using CDC.Api.Features.Users.Dtos;
using CDC.Api.Features.Users.Queries;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace CDC.Api.Features.Users;

/// <summary>
/// Resolves the <c>[dbo].[User]</c> row for a CIDM-authenticated external user or an Entra
/// ID-authenticated internal user. Called by CDC.Web once per sign-in, from the validated
/// id_token's claims. Also finds a user by email address, read-only, for CDC.Web's LoadTesting sign-in.
/// </summary>
/// <param name="mediator">Dispatches the resolve and lookup commands.</param>
[ApiController]
[Route("api/users")]
[Produces("application/json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
public sealed class UsersController(ISender mediator) : ControllerBase
{
    /// <summary>
    /// Resolves (or provisions) the external user matching the supplied CIDM claims.
    /// </summary>
    /// <param name="command">The CIDM claims to resolve against.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The resolved user, or a problem response when not permitted.</returns>
    [HttpPost("external/resolve")]
    [ProducesResponseType(typeof(ResolvedExternalUserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ResolvedExternalUserDto>> ResolveExternalUser(
        ResolveExternalUserCommand command,
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(command, cancellationToken);

        return result.ToActionResult(this);
    }

    /// <summary>
    /// Resolves the internal user matching the supplied Entra ID claims. Internal users are never
    /// auto-provisioned: when no row matches, a limited-access user (no privileges, empty identifier) is returned.
    /// </summary>
    /// <param name="command">The Entra ID claims to resolve against.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The resolved user, or a limited-access user when no account matches.</returns>
    [HttpPost("internal/resolve")]
    [ProducesResponseType(typeof(InternalUserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InternalUserDto>> ResolveInternalUser(
        ResolveInternalUserCommand command,
        CancellationToken cancellationToken)
    {
        var result = await mediator.Send(command, cancellationToken);

        return result.ToActionResult(this);
    }

    /// <summary>
    /// Reads the current role flags of the internal user with an Entra ID object id, so CDC.Web can keep a signed-in session's
    /// permissions in step with the database on every request. Read-only. A user with no row (never added, or deleted) is returned
    /// as a limited-access user: <c>Id</c> empty and both role flags <see langword="false"/>.
    /// </summary>
    /// <param name="ssoUserIdInt">The Entra ID 'oid' claim.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The user's current record, or a limited-access user when none matches.</returns>
    [HttpGet("internal/{ssoUserIdInt:guid}")]
    [ProducesResponseType(typeof(InternalUserDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<InternalUserDto>> GetInternalUser(Guid ssoUserIdInt, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetInternalUserQuery { SsoUserIdInt = ssoUserIdInt }, cancellationToken);

        return result.ToActionResult(this);
    }

    /// <summary>
    /// Reads the current role flags of the internal user with a <c>[dbo].[User].Id</c>, so CDC.Web can keep the session of a user who
    /// signed in without an Entra ID object id (LoadTesting) in step with the database on every request. Read-only. A user with no row
    /// is returned as a limited-access user: <c>Id</c> empty and both role flags <see langword="false"/>. The name is not read.
    /// </summary>
    /// <param name="userId">The user's <c>[dbo].[User].Id</c>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The user's current role flags, or a limited-access user when none matches.</returns>
    [HttpGet("internal/by-id/{userId:guid}")]
    [ProducesResponseType(typeof(InternalUserDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<InternalUserDto>> GetInternalUserById(Guid userId, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(new GetInternalUserByIdQuery { UserId = userId }, cancellationToken);

        return result.ToActionResult(this);
    }

    /// <summary>
    /// Finds the internal user holding an email address, so CDC.Web's LoadTesting can sign that user in without Entra ID. Read-only:
    /// no user is created and no identifier is recorded.
    /// </summary>
    /// <param name="command">The email address to look up.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The user, or a problem response when none, several, or an external user holds the address.</returns>
    [HttpPost("internal/lookup")]
    [ProducesResponseType(typeof(UserLookupDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<UserLookupDto>> LookUpInternalUser(
        LookUpUserByEmailCommand command,
        CancellationToken cancellationToken) =>
        LookUpAsync(command with { Kind = UserLookupKind.Internal }, cancellationToken);

    /// <summary>
    /// Finds the external user holding an email address, so CDC.Web's LoadTesting can sign that user in without CIDM. Read-only:
    /// no user is linked or created and no identifier is recorded.
    /// </summary>
    /// <param name="command">The email address to look up.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The user, or a problem response when none, several, or a user who may not sign in externally holds the address.</returns>
    [HttpPost("external/lookup")]
    [ProducesResponseType(typeof(UserLookupDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public Task<ActionResult<UserLookupDto>> LookUpExternalUser(
        LookUpUserByEmailCommand command,
        CancellationToken cancellationToken) =>
        LookUpAsync(command with { Kind = UserLookupKind.External }, cancellationToken);

    private async Task<ActionResult<UserLookupDto>> LookUpAsync(LookUpUserByEmailCommand command, CancellationToken cancellationToken)
    {
        var result = await mediator.Send(command, cancellationToken);

        return result.ToActionResult(this);
    }
}
