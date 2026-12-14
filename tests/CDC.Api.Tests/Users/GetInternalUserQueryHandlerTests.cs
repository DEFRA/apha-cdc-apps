using CDC.Api.Domain.Entities;
using CDC.Api.Features.Users.Interfaces;
using CDC.Api.Features.Users.Queries;
using FluentAssertions;
using Moq;

namespace CDC.Api.Tests.Users;

public class GetInternalUserQueryHandlerTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid SsoUserIdInt = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private readonly Mock<IUserService> service = new(MockBehavior.Strict);

    [Fact]
    public async Task Handle_ReturnsTheCurrentRoleFlags()
    {
        service
            .Setup(svc => svc.GetInternalUserAsync(SsoUserIdInt, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InternalUser
            {
                Id = UserId,
                UserName = @"DEFRA\jdoe",
                FullName = "Jane Internal",
                SsoUserIdInt = SsoUserIdInt,
                IsProfileEditor = true,
                IsPolicyProfileUser = false
            });

        var result = await new GetInternalUserQueryHandler(service.Object)
            .Handle(new GetInternalUserQuery { SsoUserIdInt = SsoUserIdInt }, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be(UserId);
        result.Value.FullName.Should().Be("Jane Internal");
        result.Value.IsProfileEditor.Should().BeTrue();
        result.Value.IsPolicyProfileUser.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_ReturnsAnEmptyIdAndNoRoles_ForALimitedAccessUser()
    {
        service
            .Setup(svc => svc.GetInternalUserAsync(SsoUserIdInt, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InternalUser
            {
                Id = Guid.Empty,
                UserName = string.Empty,
                FullName = string.Empty,
                SsoUserIdInt = null,
                IsProfileEditor = false,
                IsPolicyProfileUser = false
            });

        var result = await new GetInternalUserQueryHandler(service.Object)
            .Handle(new GetInternalUserQuery { SsoUserIdInt = SsoUserIdInt }, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be(Guid.Empty);
        result.Value.IsProfileEditor.Should().BeFalse();
        result.Value.IsPolicyProfileUser.Should().BeFalse();
    }
}

public class GetInternalUserByIdQueryHandlerTests
{
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly Mock<IUserService> service = new(MockBehavior.Strict);

    [Fact]
    public async Task Handle_ReturnsTheCurrentRoleFlags()
    {
        service
            .Setup(svc => svc.GetInternalUserByIdAsync(UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InternalUser
            {
                Id = UserId,
                UserName = string.Empty,
                FullName = string.Empty,
                SsoUserIdInt = null,
                IsProfileEditor = true,
                IsPolicyProfileUser = false
            });

        var result = await new GetInternalUserByIdQueryHandler(service.Object)
            .Handle(new GetInternalUserByIdQuery { UserId = UserId }, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be(UserId);
        result.Value.IsProfileEditor.Should().BeTrue();
        result.Value.IsPolicyProfileUser.Should().BeFalse();
    }

    [Fact]
    public async Task Handle_ReturnsAnEmptyIdAndNoRoles_ForALimitedAccessUser()
    {
        service
            .Setup(svc => svc.GetInternalUserByIdAsync(UserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InternalUser
            {
                Id = Guid.Empty,
                UserName = string.Empty,
                FullName = string.Empty,
                SsoUserIdInt = null,
                IsProfileEditor = false,
                IsPolicyProfileUser = false
            });

        var result = await new GetInternalUserByIdQueryHandler(service.Object)
            .Handle(new GetInternalUserByIdQuery { UserId = UserId }, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Id.Should().Be(Guid.Empty);
        result.Value.IsProfileEditor.Should().BeFalse();
        result.Value.IsPolicyProfileUser.Should().BeFalse();
    }
}
