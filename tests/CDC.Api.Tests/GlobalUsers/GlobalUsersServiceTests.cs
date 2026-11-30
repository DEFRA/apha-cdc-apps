using CDC.Api.Domain.Common;
using CDC.Api.Domain.Entities;
using CDC.Api.Domain.Exceptions;
using CDC.Api.Features.GlobalUsers;
using CDC.Api.Features.GlobalUsers.Commands;
using CDC.Api.Features.GlobalUsers.Interfaces;
using CDC.Common.Contracts;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CDC.Api.Tests.GlobalUsers;

public class GlobalUsersServiceTests
{
    private readonly Mock<IGlobalUsersRepository> repository = new(MockBehavior.Strict);

    // No user record holds the directory email address, unless a test says otherwise.
    public GlobalUsersServiceTests() =>
        repository.Setup(repo => repo.FindUsersByEmailAddressAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

    private GlobalUsersService CreateService() => new(repository.Object, NullLogger<GlobalUsersService>.Instance);

    private static GlobalUser User(string userName, GlobalUserRole role = GlobalUserRole.ProfileEditor, bool isSso = false) => new()
    {
        Id = Guid.NewGuid(),
        UserName = userName,
        FullName = $"{userName} full name",
        Organisation = "APHA",
        Role = role,
        SubscribedToReviewEmails = true,
        IsSsoUser = isSso,
        LastUpdated = [1, 2, 3, 4, 5, 6, 7, 8]
    };

    private static readonly Guid DirectoryObjectId = Guid.Parse("5c1f3a7e-0b6d-4f0e-9a43-7d2b8e9c1a10");

    private static SaveGlobalUserCommand Save(
        Guid? id = null,
        bool isNew = false,
        string userName = @"DEFRA\jsmith",
        string fullName = "Jo Smith",
        string organisation = "APHA",
        GlobalUserRole role = GlobalUserRole.PolicyProfileUser,
        string? emailAddress = "jo.smith@example.test",
        Guid? ssoUserIdInt = null,
        bool withObjectId = true) =>
        new(
            id ?? Guid.NewGuid(),
            isNew,
            userName,
            fullName,
            organisation,
            role,
            false,
            [1, 2, 3, 4, 5, 6, 7, 8],
            emailAddress,
            withObjectId ? ssoUserIdInt ?? DirectoryObjectId : (Guid?)null);

    [Fact]
    public async Task GetGlobalUsersAsync_ReturnsOnlyThatPage()
    {
        repository
            .Setup(repo => repo.GetGlobalUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User(@"D\a"), User(@"D\b"), User(@"D\c")]);

        var result = await CreateService().GetGlobalUsersAsync(pageNumber: 2, pageSize: 2, GlobalUserSortColumn.UserName, sortDescending: false, CancellationToken.None);

        result.Items.Should().ContainSingle().Which.UserName.Should().Be(@"D\c");
        result.TotalRecords.Should().Be(3);
        result.TotalPages.Should().Be(2);
    }

    [Fact]
    public async Task GetGlobalUsersAsync_SortsByFullNameBeforePaging_ByDefault()
    {
        repository
            .Setup(repo => repo.GetGlobalUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User(@"D\c"), User(@"D\a"), User(@"D\b")]);

        var result = await CreateService().GetGlobalUsersAsync(pageNumber: 1, pageSize: 2, GlobalUserSortColumn.FullName, sortDescending: false, CancellationToken.None);

        result.Items.Select(user => user.UserName).Should().Equal(@"D\a", @"D\b");
    }

    [Fact]
    public async Task GetGlobalUsersAsync_SortsDescending()
    {
        repository
            .Setup(repo => repo.GetGlobalUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User(@"D\a"), User(@"D\c"), User(@"D\b")]);

        var result = await CreateService().GetGlobalUsersAsync(pageNumber: 1, pageSize: 0, GlobalUserSortColumn.UserName, sortDescending: true, CancellationToken.None);

        result.Items.Select(user => user.UserName).Should().Equal(@"D\c", @"D\b", @"D\a");
    }

    [Fact]
    public async Task GetGlobalUsersAsync_SortsRoleByName()
    {
        repository
            .Setup(repo => repo.GetGlobalUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User(@"D\editor", GlobalUserRole.ProfileEditor), User(@"D\policy", GlobalUserRole.PolicyProfileUser)]);

        var result = await CreateService().GetGlobalUsersAsync(pageNumber: 1, pageSize: 0, GlobalUserSortColumn.Role, sortDescending: false, CancellationToken.None);

        result.Items.Select(user => user.Role).Should().Equal(GlobalUserRole.PolicyProfileUser, GlobalUserRole.ProfileEditor);
    }

    [Fact]
    public async Task GetGlobalUsersAsync_SortsByOrganisation()
    {
        var apha = User(@"D\a");
        var defra = User(@"D\b") with { Organisation = "Defra" };
        repository
            .Setup(repo => repo.GetGlobalUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([defra, apha]);

        var result = await CreateService().GetGlobalUsersAsync(pageNumber: 1, pageSize: 0, GlobalUserSortColumn.Organisation, sortDescending: false, CancellationToken.None);

        result.Items.Select(user => user.Organisation).Should().Equal("APHA", "Defra");
    }

    [Fact]
    public async Task GetGlobalUsersAsync_ReturnsEveryUser_WhenPageSizeIsZero()
    {
        repository
            .Setup(repo => repo.GetGlobalUsersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User(@"D\a"), User(@"D\b"), User(@"D\c")]);

        var result = await CreateService().GetGlobalUsersAsync(pageNumber: 1, pageSize: 0, GlobalUserSortColumn.FullName, sortDescending: false, CancellationToken.None);

        result.Items.Should().HaveCount(3);
        result.TotalPages.Should().Be(1);
    }

    [Fact]
    public async Task GetUsersWithGlobalRoleAsync_ReturnsEveryUserByFullName()
    {
        repository
            .Setup(repo => repo.GetUsersWithGlobalRoleAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User(@"D\c"), User(@"D\a", GlobalUserRole.PolicyProfileUser), User(@"D\b")]);

        var result = await CreateService().GetUsersWithGlobalRoleAsync(CancellationToken.None);

        result.Select(user => user.UserName).Should().Equal(@"D\a", @"D\b", @"D\c");
        result[0].Role.Should().Be(GlobalUserRole.PolicyProfileUser);
    }

    [Fact]
    public async Task LookupAsync_ReturnsExistingUserDetails()
    {
        var user = User(@"DEFRA\jsmith", GlobalUserRole.PolicyProfileUser);
        repository.Setup(repo => repo.FindUserByUsernameAsync(user.UserName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserVerification { Id = user.Id, IsUserManagementSystem = false });
        repository.Setup(repo => repo.GetUserAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var result = await CreateService().LookupAsync(user.UserName, null, CancellationToken.None);

        result.Outcome.Should().Be(GlobalUserLookupOutcome.ExistingUser);
        result.Id.Should().Be(user.Id);
        result.FullName.Should().Be(user.FullName);
        result.Role.Should().Be(GlobalUserRole.PolicyProfileUser);
        result.LastUpdated.Should().Equal(user.LastUpdated);
    }

    [Fact]
    public async Task LookupAsync_Blocks_UserManagementSystemAccounts()
    {
        repository.Setup(repo => repo.FindUserByUsernameAsync(@"DEFRA\system", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserVerification { Id = Guid.NewGuid(), IsUserManagementSystem = true });

        var result = await CreateService().LookupAsync(@"DEFRA\system", null, CancellationToken.None);

        result.Outcome.Should().Be(GlobalUserLookupOutcome.Blocked);
    }

    [Fact]
    public async Task LookupAsync_RejectsSsoUsers()
    {
        var user = User(@"DEFRA\sso", isSso: true);
        repository.Setup(repo => repo.FindUserByUsernameAsync(user.UserName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserVerification { Id = user.Id, IsUserManagementSystem = false });
        repository.Setup(repo => repo.GetUserAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var result = await CreateService().LookupAsync(user.UserName, null, CancellationToken.None);

        result.Outcome.Should().Be(GlobalUserLookupOutcome.SsoUser);
    }

    [Fact]
    public async Task LookupAsync_ReturnsANewUserWithNoName_WhenUnknownAndWellFormed()
    {
        repository.Setup(repo => repo.FindUserByUsernameAsync(@"DEFRA\new.user", It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserVerification?)null);

        var result = await CreateService().LookupAsync(@"DEFRA\new.user", null, CancellationToken.None);

        result.Outcome.Should().Be(GlobalUserLookupOutcome.NewUser);
        result.FullName.Should().BeEmpty();
        result.Organisation.Should().BeEmpty();
    }

    [Fact]
    public async Task LookupAsync_ReturnsInvalidFormat_WhenUnknownAndMalformed()
    {
        repository.Setup(repo => repo.FindUserByUsernameAsync("nodomain", It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserVerification?)null);

        var result = await CreateService().LookupAsync("nodomain", null, CancellationToken.None);

        result.Outcome.Should().Be(GlobalUserLookupOutcome.InvalidFormat);
    }

    private static readonly byte[] PostedRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];

    private static readonly byte[] HolderRowVersion = [9, 9, 9, 9, 9, 9, 9, 9];

    private static GlobalUser Holder(string userName = @"DEFRA\stored", bool isSso = false) =>
        User(userName, isSso: isSso) with { LastUpdated = HolderRowVersion };

    private void SetUpEmailHolders(params GlobalUser[] holders) =>
        repository
            .Setup(repo => repo.FindUsersByEmailAddressAsync("jo.smith@example.test", It.IsAny<CancellationToken>()))
            .ReturnsAsync(holders);

    private void SetUpUserManagementSystemFlag(GlobalUser user, bool isUserManagementSystem) =>
        repository
            .Setup(repo => repo.FindUserByUsernameAsync(user.UserName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserVerification { Id = user.Id, IsUserManagementSystem = isUserManagementSystem });

    [Fact]
    public async Task LookupAsync_ReturnsTheUserHoldingTheEmailAddress_WhateverItsUsername()
    {
        var holder = Holder("jo.smith@defra.gov.uk");
        SetUpEmailHolders(holder);
        SetUpUserManagementSystemFlag(holder, false);

        var result = await CreateService().LookupAsync(@"DEFRA\typed", " jo.smith@example.test ", CancellationToken.None);

        result.Outcome.Should().Be(GlobalUserLookupOutcome.ExistingUser);
        result.Id.Should().Be(holder.Id);
        result.UserName.Should().Be(@"DEFRA\typed");
        result.FullName.Should().Be(holder.FullName);
        result.Role.Should().Be(holder.Role);
        result.LastUpdated.Should().Equal(HolderRowVersion);
        repository.Verify(repo => repo.FindUserByUsernameAsync(@"DEFRA\typed", It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task LookupAsync_PrefersTheUserHoldingTheEmailAddress_ToTheUserTheUsernameNames()
    {
        var holder = Holder(@"DEFRA\holder");
        SetUpEmailHolders(holder);
        SetUpUserManagementSystemFlag(holder, false);

        var result = await CreateService().LookupAsync(@"DEFRA\named", "jo.smith@example.test", CancellationToken.None);

        result.Id.Should().Be(holder.Id);
    }

    [Fact]
    public async Task LookupAsync_Blocks_AUserManagementSystemAccountHoldingTheEmailAddress()
    {
        var holder = Holder();
        SetUpEmailHolders(holder);
        SetUpUserManagementSystemFlag(holder, true);

        var result = await CreateService().LookupAsync(@"DEFRA\typed", "jo.smith@example.test", CancellationToken.None);

        result.Outcome.Should().Be(GlobalUserLookupOutcome.Blocked);
    }

    [Fact]
    public async Task LookupAsync_RejectsAnSsoUserHoldingTheEmailAddress()
    {
        var holder = Holder(isSso: true);
        SetUpEmailHolders(holder);
        SetUpUserManagementSystemFlag(holder, false);

        var result = await CreateService().LookupAsync(@"DEFRA\typed", "jo.smith@example.test", CancellationToken.None);

        result.Outcome.Should().Be(GlobalUserLookupOutcome.SsoUser);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task LookupAsync_FallsBackToTheUsername_WhenNoSingleUserHoldsTheEmailAddress(int holderCount)
    {
        SetUpEmailHolders([.. Enumerable.Range(0, holderCount).Select(index => Holder($@"DEFRA\holder{index}"))]);
        repository.Setup(repo => repo.FindUserByUsernameAsync(@"DEFRA\new.user", It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserVerification?)null);

        var result = await CreateService().LookupAsync(@"DEFRA\new.user", "jo.smith@example.test", CancellationToken.None);

        result.Outcome.Should().Be(GlobalUserLookupOutcome.NewUser);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-at-sign")]
    public async Task LookupAsync_DoesNotSearchByEmailAddress_WhenThereIsNoUsableAddress(string? emailAddress)
    {
        repository.Setup(repo => repo.FindUserByUsernameAsync(@"DEFRA\new.user", It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserVerification?)null);

        var result = await CreateService().LookupAsync(@"DEFRA\new.user", emailAddress, CancellationToken.None);

        result.Outcome.Should().Be(GlobalUserLookupOutcome.NewUser);
        repository.Verify(repo => repo.FindUsersByEmailAddressAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_SavesNewUser()
    {
        var command = Save(isNew: true);
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);
        GlobalUser? saved = null;
        repository.Setup(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()))
            .Callback<GlobalUser, CancellationToken>((user, _) => saved = user)
            .Returns(Task.CompletedTask);

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        saved!.UserName.Should().Be(@"DEFRA\jsmith");
        saved.Role.Should().Be(GlobalUserRole.PolicyProfileUser);
    }

    private async Task<GlobalUser> SaveAndCaptureAsync(SaveGlobalUserCommand command, GlobalUser? existing)
    {
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        GlobalUser? saved = null;
        repository.Setup(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()))
            .Callback<GlobalUser, CancellationToken>((user, _) => saved = user)
            .Returns(Task.CompletedTask);

        (await CreateService().SaveAsync(command, CancellationToken.None)).IsSuccess.Should().BeTrue();

        return saved!;
    }

    [Fact]
    public async Task SaveAsync_RecordsTheDirectoryEmailAndObjectId_ForANewUser()
    {
        var objectId = Guid.NewGuid();

        var saved = await SaveAndCaptureAsync(
            Save(isNew: true, emailAddress: "  jo.smith@example.test ", ssoUserIdInt: objectId), existing: null);

        saved.EmailAddress.Should().Be("jo.smith@example.test");
        saved.SsoUserIdInt.Should().Be(objectId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-address")]
    [InlineData("a-very-long-name-for-a-mailbox-that-cannot-be-stored@example.test")]
    public async Task SaveAsync_RefusesAMissingOrUnstorableDirectoryEmail(string? emailAddress)
    {
        var command = Save(isNew: true, emailAddress: emailAddress);
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
        result.Error.Should().Contain("email address");
        repository.Verify(repo => repo.FindUsersByEmailAddressAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        repository.Verify(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_AcceptsADirectoryEmailOfExactlyFiftyCharacters()
    {
        var email = $"{new string('a', 37)}@example.test";
        email.Length.Should().Be(50);

        var saved = await SaveAndCaptureAsync(Save(isNew: true, emailAddress: email), existing: null);

        saved.EmailAddress.Should().Be(email);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsync_RefusesAMissingOrEmptyObjectId(bool missing)
    {
        var command = missing ? Save(isNew: true, withObjectId: false) : Save(isNew: true, ssoUserIdInt: Guid.Empty);
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
        result.Error.Should().Contain("object id");
        repository.Verify(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsync_RecordsTheDirectoryDetailsOfAnExistingUser_WhetherEditedOrAddedFromTheLookup(bool isNew)
    {
        var existing = User(@"DEFRA\stored");
        var objectId = Guid.NewGuid();

        var saved = await SaveAndCaptureAsync(
            Save(existing.Id, isNew, userName: existing.UserName, emailAddress: " other@example.test ", ssoUserIdInt: objectId), existing);

        saved.EmailAddress.Should().Be("other@example.test");
        saved.SsoUserIdInt.Should().Be(objectId);
    }

    [Fact]
    public async Task LookupAsync_ReturnsTheUserNameAsTyped_WhenItMatchesAnExistingUserInADifferentCase()
    {
        var user = User(@"Defra\jsmith");
        repository.Setup(repo => repo.FindUserByUsernameAsync(@"defra\jsmith", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new UserVerification { Id = user.Id, IsUserManagementSystem = false });
        repository.Setup(repo => repo.GetUserAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);

        var result = await CreateService().LookupAsync(@"defra\jsmith", null, CancellationToken.None);

        result.UserName.Should().Be(@"defra\jsmith");
    }

    [Fact]
    public async Task SaveAsync_KeepsTheTypedCase_WhenAddingAnExistingUser()
    {
        var existing = User(@"Defra\jsmith");

        var saved = await SaveAndCaptureAsync(Save(existing.Id, isNew: true, userName: @"defra\jsmith"), existing);

        saved.UserName.Should().Be(@"defra\jsmith");
    }

    [Fact]
    public async Task SaveAsync_RecordsANewUserAsInternal()
    {
        var saved = await SaveAndCaptureAsync(Save(isNew: true), existing: null);

        saved.IsInternal.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsync_RecordsAnExistingUserAsInternal_WhetherEditedOrAddedFromTheLookup(bool isNew)
    {
        var existing = User(@"DEFRA\stored");

        var saved = await SaveAndCaptureAsync(Save(existing.Id, isNew, userName: existing.UserName), existing);

        saved.IsInternal.Should().BeTrue();
    }

    [Theory]
    [InlineData(@"defra\STORED")]
    [InlineData("  ")]
    public async Task SaveAsync_KeepsTheStoredUserName_WhenEditing(string typedUserName)
    {
        var existing = User(@"DEFRA\Stored");

        var saved = await SaveAndCaptureAsync(Save(existing.Id, userName: typedUserName), existing);

        saved.UserName.Should().Be(@"DEFRA\Stored");
    }

    [Fact]
    public async Task SaveAsync_Refuses_AUsernameThatDoesNotMatchTheStoredUser()
    {
        var existing = User(@"DEFRA\stored");
        repository.Setup(repo => repo.GetUserAsync(existing.Id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        var result = await CreateService().SaveAsync(Save(existing.Id, userName: @"DEFRA\tampered"), CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
        repository.Verify(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_AllowsEditing_WhenStoredUserNameIsNotDomainFormat()
    {
        var existing = User("jo.smith@defra.gov.uk");
        repository.Setup(repo => repo.GetUserAsync(existing.Id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        repository.Setup(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await CreateService().SaveAsync(Save(existing.Id, userName: existing.UserName), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task SaveAsync_ReturnsNotFound_WhenEditingUnknownUser()
    {
        var command = Save();
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.NotFound);
    }

    [Fact]
    public async Task SaveAsync_Rejects_SsoUser()
    {
        var existing = User(@"DEFRA\sso", isSso: true);
        repository.Setup(repo => repo.GetUserAsync(existing.Id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);

        var result = await CreateService().SaveAsync(Save(existing.Id), CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
    }

    [Theory]
    [InlineData(GlobalUserRole.None, "Jo Smith", "APHA")]
    [InlineData(GlobalUserRole.ProfileEditor, " ", "APHA")]
    [InlineData(GlobalUserRole.ProfileEditor, "Jo Smith", "")]
    public async Task SaveAsync_ReturnsValidationFailed_ForMissingFields(GlobalUserRole role, string fullName, string organisation)
    {
        var command = Save(isNew: true, role: role, fullName: fullName, organisation: organisation);
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
    }

    [Fact]
    public async Task SaveAsync_ReturnsValidationFailed_ForOverlongFullName()
    {
        var command = Save(isNew: true, fullName: new string('a', 101));
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
    }

    [Fact]
    public async Task SaveAsync_ReturnsValidationFailed_ForOverlongOrganisation()
    {
        var command = Save(isNew: true, organisation: new string('a', 101));
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
    }

    [Fact]
    public async Task SaveAsync_ReturnsValidationFailed_ForMalformedNewUserName()
    {
        var command = Save(isNew: true, userName: "nodomain");
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
    }

    [Fact]
    public async Task SaveAsync_ReturnsConflict_WhenRowVersionMoved()
    {
        var command = Save(isNew: true);
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);
        repository.Setup(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyException("edited by another user", new InvalidOperationException()));

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.Conflict);
    }

    [Fact]
    public async Task SaveAsync_ReturnsValidationFailed_WhenUsernameInUse()
    {
        var command = Save(isNew: true);
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);
        repository.Setup(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DuplicateUsernameException("in use", new InvalidOperationException()));

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
    }

    [Theory]
    [InlineData("The email address from the directory is already recorded for another user.")]
    [InlineData("The directory account is already linked to another user.")]
    public async Task SaveAsync_ReturnsValidationFailed_WhenTheDirectoryDetailsBelongToAnotherUser(string message)
    {
        var command = Save(isNew: true);
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);
        repository.Setup(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DirectoryDetailsInUseException(message, new InvalidOperationException()));

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
        result.Error.Should().Be(message);
    }

    [Fact]
    public async Task SaveAsync_UpdatesTheUserHoldingTheEmailAddress_InsteadOfCreatingANewOne()
    {
        var holder = Holder();
        SetUpEmailHolders(holder);
        SetUpUserManagementSystemFlag(holder, false);

        var saved = await SaveAndCaptureAsync(
            Save(isNew: true, userName: @"DEFRA\typed", fullName: "Jo Smith", role: GlobalUserRole.ProfileEditor), existing: null);

        saved.Id.Should().Be(holder.Id);
        saved.UserName.Should().Be(holder.UserName);
        saved.LastUpdated.Should().Equal(HolderRowVersion);
        saved.EmailAddress.Should().Be("jo.smith@example.test");
        saved.SsoUserIdInt.Should().Be(DirectoryObjectId);
        saved.FullName.Should().Be("Jo Smith");
        saved.Role.Should().Be(GlobalUserRole.ProfileEditor);
        saved.IsInternal.Should().BeTrue();
    }

    [Fact]
    public async Task SaveAsync_UpdatesTheUserHoldingTheEmailAddress_EvenWhenTheUsernameNamesAnotherRecord()
    {
        var named = User(@"DEFRA\named");
        var holder = Holder(@"DEFRA\holder");
        SetUpEmailHolders(holder);
        SetUpUserManagementSystemFlag(holder, false);

        var saved = await SaveAndCaptureAsync(Save(named.Id, isNew: true, userName: named.UserName), named);

        saved.Id.Should().Be(holder.Id);
        saved.UserName.Should().Be(@"DEFRA\holder");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsync_AcceptsATypedUsernameThatDiffersFromTheStoredOne_WhenTheUserHoldsTheEmailAddress(bool isNew)
    {
        var existing = User("jo.smith@defra.gov.uk");
        SetUpEmailHolders(existing with { LastUpdated = HolderRowVersion });

        var saved = await SaveAndCaptureAsync(Save(existing.Id, isNew, userName: @"DEFRA\jsmith"), existing);

        saved.Id.Should().Be(existing.Id);
        saved.UserName.Should().Be(existing.UserName);
        saved.LastUpdated.Should().Equal(PostedRowVersion);
    }

    [Fact]
    public async Task SaveAsync_SearchesForTheTrimmedEmailAddress()
    {
        await SaveAndCaptureAsync(Save(isNew: true, emailAddress: "  jo.smith@example.test "), existing: null);

        repository.Verify(repo => repo.FindUsersByEmailAddressAsync("jo.smith@example.test", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_RefusesAnEdit_WhenAnotherUserHoldsTheEmailAddress()
    {
        var existing = User(@"DEFRA\stored");
        repository.Setup(repo => repo.GetUserAsync(existing.Id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        SetUpEmailHolders(Holder(@"DEFRA\other"));

        var result = await CreateService().SaveAsync(Save(existing.Id, userName: existing.UserName), CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
        result.Error.Should().Be("The email address from the directory is already recorded for another user.");
        repository.Verify(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SaveAsync_Refuses_WhenMoreThanOneUserHoldsTheEmailAddress(bool isNew)
    {
        var existing = User(@"DEFRA\stored");
        repository.Setup(repo => repo.GetUserAsync(existing.Id, It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        SetUpEmailHolders(existing, Holder(@"DEFRA\other"));

        var result = await CreateService().SaveAsync(Save(existing.Id, isNew, userName: existing.UserName), CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
        result.Error.Should().Contain("More than one user record holds the email address");
        repository.Verify(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_Rejects_AnSsoUserHoldingTheEmailAddress()
    {
        var holder = Holder(isSso: true);
        var command = Save(isNew: true);
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);
        SetUpEmailHolders(holder);
        SetUpUserManagementSystemFlag(holder, false);

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
        result.Error.Should().Be("SSO users cannot be given global access rights.");
        repository.Verify(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_Refuses_AUserManagementSystemAccountHoldingTheEmailAddress()
    {
        var holder = Holder();
        var command = Save(isNew: true);
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);
        SetUpEmailHolders(holder);
        SetUpUserManagementSystemFlag(holder, true);

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.ValidationFailed);
        result.Error.Should().Be("This user cannot be made a global user.");
        repository.Verify(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_ReturnsConflict_WhenTheUserHoldingTheEmailAddressWasEditedMeanwhile()
    {
        var holder = Holder();
        var command = Save(isNew: true);
        repository.Setup(repo => repo.GetUserAsync(command.Id, It.IsAny<CancellationToken>())).ReturnsAsync((GlobalUser?)null);
        SetUpEmailHolders(holder);
        SetUpUserManagementSystemFlag(holder, false);
        repository.Setup(repo => repo.SaveGlobalUserAsync(It.IsAny<GlobalUser>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyException("edited by another user", new InvalidOperationException()));

        var result = await CreateService().SaveAsync(command, CancellationToken.None);

        result.Status.Should().Be(ResultStatus.Conflict);
    }

    [Fact]
    public async Task DeleteAsync_Succeeds()
    {
        var id = Guid.NewGuid();
        byte[] version = [1, 2, 3, 4, 5, 6, 7, 8];
        repository.Setup(repo => repo.DeleteGlobalUserAsync(id, version, It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await CreateService().DeleteAsync(new DeleteGlobalUserCommand(id, version), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        repository.Verify(repo => repo.DeleteGlobalUserAsync(id, version, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_ReturnsConflict_WhenRowVersionMoved()
    {
        repository.Setup(repo => repo.DeleteGlobalUserAsync(It.IsAny<Guid>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ConcurrencyException("edited by another user", new InvalidOperationException()));

        var result = await CreateService().DeleteAsync(new DeleteGlobalUserCommand(Guid.NewGuid(), [1]), CancellationToken.None);

        result.Status.Should().Be(ResultStatus.Conflict);
    }
}
