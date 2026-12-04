using CDC.Api.Domain.Entities;
using CDC.Api.Domain.Exceptions;
using CDC.Api.Features.ProfileManagement;
using CDC.Api.Features.ProfileManagement.Commands;
using CDC.Api.Features.ProfileManagement.Interfaces;
using CDC.Api.Features.ProfileSearch.Dtos;
using CDC.Api.Features.ProfileSearch.Interfaces;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CDC.Api.Tests.ProfileManagement;

// spiProfile and spuProfile refuse a title only when it equals another's exactly as stored, and stored titles are HTML the legacy editor
// wrapped in a paragraph, so cloning "Aujeszky's Disease" (sent without the paragraph) was never refused. These cover the check made first.
public class ProfileTitleUniquenessTests
{
    private static readonly Guid AujeszkyId = Guid.Parse("a212415e-a231-4b82-9df9-c23046cad9d8");
    private static readonly Guid OtherId = Guid.Parse("c0ecc289-0000-0000-0000-000000000001");
    private static readonly Guid NewId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly Guid ScenarioAId = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid ScenarioBId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    private readonly Mock<IProfileManagementRepository> repository = new(MockBehavior.Strict);
    private readonly Mock<IProfileRepository> profileRepository = new(MockBehavior.Strict);

    private ProfileManagementService CreateService() =>
        new(repository.Object, profileRepository.Object, ManageProfileLinkVisibilityTests.TestUserContext.ProfileEditor, NullLogger<ProfileManagementService>.Instance);

    private void GivenStoredProfiles(params ProfileSearchResultDto[] profiles) =>
        profileRepository
            .Setup(repo => repo.GetAllProfilesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(profiles);

    private void GivenTheRepositorySaves()
    {
        repository
            .Setup(repo => repo.CreateProfileAsync(It.IsAny<CreateProfileCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProfileCreationResult { NewProfileId = NewId, NewLastUpdated = [1] });
        repository
            .Setup(repo => repo.UpdateProfileAttributesAsync(It.IsAny<UpdateProfileAttributesCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([2]);
    }

    private static ProfileSearchResultDto Stored(Guid id, string title, params ProfileScenarioDto[] scenarios) => new()
    {
        Id = id,
        Title = title,
        Status = "Published",
        CreatedAtUtc = DateTime.UtcNow,
        ModifiedAtUtc = DateTime.UtcNow,
        IsPublic = false,
        AffectedSpecies = [],
        PublishedVersions = [],
        DraftVersions = [],
        WhatIfScenarios = scenarios
    };

    private static ProfileScenarioDto Scenario(Guid id, string scenarioTitle) => new()
    {
        ScenarioId = id,
        ScenarioTitle = scenarioTitle,
        PublishedVersions = [],
        DraftVersions = []
    };

    private static CreateProfileCommand NewProfile(string title) => new()
    {
        Id = NewId,
        CurrentDraftProfileVersionId = Guid.NewGuid(),
        CloneProfileVersionId = AujeszkyId,
        ParentId = Guid.Empty,
        ProfileStatusId = Guid.Empty,
        Title = title
    };

    private static CreateProfileCommand NewScenario(Guid parentId, string scenarioTitle) => new()
    {
        Id = NewId,
        CurrentDraftProfileVersionId = Guid.NewGuid(),
        CloneProfileVersionId = AujeszkyId,
        ParentId = parentId,
        ProfileStatusId = Guid.Empty,
        ScenarioTitle = scenarioTitle
    };

    // --- Creating (cloning) a profile -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("<p>Aujeszky's Disease</p>", "Aujeszky's Disease")]
    [InlineData("<p>Aujeszky's Disease</p>", "<p>Aujeszky's Disease</p>")]
    [InlineData("<p>Aujeszky&#39;s Disease</p>", "Aujeszky's Disease")]
    [InlineData("<p>Aujeszky's Disease</p>", "  AUJESZKY'S   disease  ")]
    [InlineData("<p><em>Aujeszky's</em> Disease</p>", "Aujeszky's Disease")]
    [InlineData("<p>African&nbsp;Swine Fever (ASF)</p>", "African Swine Fever (ASF)")]
    [InlineData("Aujeszky's Disease", "Aujeszky's Disease")]
    public async Task CreateProfile_IsRefused_WhenAnotherProfileHasATitleThatReadsTheSame(string storedTitle, string newTitle)
    {
        GivenStoredProfiles(Stored(AujeszkyId, storedTitle), Stored(OtherId, "<p>Anthrax</p>"));

        var act = () => CreateService().CreateProfileAsync(NewProfile(newTitle), CancellationToken.None);

        (await act.Should().ThrowAsync<ProfileTitleRefusedException>())
            .WithMessage(ProfileManagementService.ProfileTitleInUseMessage);
        repository.Verify(repo => repo.CreateProfileAsync(It.IsAny<CreateProfileCommand>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateProfile_IsAllowed_WhenNoOtherProfileHasATitleThatReadsTheSame()
    {
        GivenStoredProfiles(Stored(AujeszkyId, "<p>Aujeszky's Disease</p>"), Stored(OtherId, "<p>Anthrax</p>"));
        GivenTheRepositorySaves();

        var result = await CreateService().CreateProfileAsync(NewProfile("Aujeszky's Disease (clone)"), CancellationToken.None);

        result.NewProfileId.Should().Be(NewId);
    }

    [Fact]
    public async Task CreateProfile_DoesNotCountTheProfileBeingCreated_AsAnotherProfile()
    {
        GivenStoredProfiles(Stored(NewId, "<p>Aujeszky's Disease</p>"));
        GivenTheRepositorySaves();

        var result = await CreateService().CreateProfileAsync(NewProfile("Aujeszky's Disease"), CancellationToken.None);

        result.NewProfileId.Should().Be(NewId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<p></p>")]
    [InlineData("<p>&nbsp;</p>")]
    public async Task CreateProfile_ChecksNothing_WhenThereIsNoTitleText(string title)
    {
        GivenTheRepositorySaves();

        await CreateService().CreateProfileAsync(NewProfile(title), CancellationToken.None);

        profileRepository.Verify(repo => repo.GetAllProfilesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateScenario_IsRefused_WhenAnotherScenarioOfTheSameProfileHasATitleThatReadsTheSame()
    {
        GivenStoredProfiles(Stored(AujeszkyId, "<p>Aujeszky's Disease</p>", Scenario(ScenarioAId, "<p>Wet&nbsp;spring</p>")));

        var act = () => CreateService().CreateProfileAsync(NewScenario(AujeszkyId, "Wet spring"), CancellationToken.None);

        (await act.Should().ThrowAsync<ProfileTitleRefusedException>())
            .WithMessage(ProfileManagementService.ScenarioTitleInUseMessage);
    }

    [Fact]
    public async Task CreateScenario_IsAllowed_WhenOnlyAScenarioOfAnotherProfileHasThatTitle()
    {
        GivenStoredProfiles(
            Stored(AujeszkyId, "<p>Aujeszky's Disease</p>"),
            Stored(OtherId, "<p>Anthrax</p>", Scenario(ScenarioAId, "<p>Wet spring</p>")));
        GivenTheRepositorySaves();

        var result = await CreateService().CreateProfileAsync(NewScenario(AujeszkyId, "Wet spring"), CancellationToken.None);

        result.NewProfileId.Should().Be(NewId);
    }

    [Fact]
    public async Task CreateScenario_IsNotRefused_BecauseAProfileHasTheSameTitle()
    {
        GivenStoredProfiles(Stored(AujeszkyId, "<p>Aujeszky's Disease</p>"), Stored(OtherId, "<p>Wet spring</p>"));
        GivenTheRepositorySaves();

        var result = await CreateService().CreateProfileAsync(NewScenario(AujeszkyId, "Wet spring"), CancellationToken.None);

        result.NewProfileId.Should().Be(NewId);
    }

    // --- Changing a profile's title --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateProfileAttributes_IsRefused_WhenTheNewTitleReadsTheSameAsAnotherProfilesTitle()
    {
        GivenStoredProfiles(Stored(AujeszkyId, "<p>Aujeszky's Disease</p>"), Stored(OtherId, "<p>Anthrax</p>"));

        var act = () => CreateService().UpdateProfileAttributesAsync(
            new UpdateProfileAttributesCommand { Id = OtherId, Title = "Aujeszky's Disease", LastUpdated = [1] }, CancellationToken.None);

        (await act.Should().ThrowAsync<ProfileTitleRefusedException>())
            .WithMessage(ProfileManagementService.ProfileTitleInUseMessage);
        repository.Verify(
            repo => repo.UpdateProfileAttributesAsync(It.IsAny<UpdateProfileAttributesCommand>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task UpdateProfileAttributes_IsAllowed_WhenTheTitleOnlyDiffersFromItsOwnStoredTitleInMarkup()
    {
        GivenStoredProfiles(Stored(AujeszkyId, "<p>Aujeszky's Disease</p>"));
        GivenTheRepositorySaves();

        var result = await CreateService().UpdateProfileAttributesAsync(
            new UpdateProfileAttributesCommand { Id = AujeszkyId, Title = "Aujeszky's Disease", LastUpdated = [1] }, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    // A profile that already shares its title with another (created before this check) must still be savable, for example to change its species.
    [Fact]
    public async Task UpdateProfileAttributes_IsAllowed_WhenTheTitleIsUnchanged_EvenIfAnotherProfileAlreadyHasIt()
    {
        GivenStoredProfiles(Stored(AujeszkyId, "<p>Aujeszky's Disease</p>"), Stored(OtherId, "Aujeszky's Disease"));
        GivenTheRepositorySaves();

        var result = await CreateService().UpdateProfileAttributesAsync(
            new UpdateProfileAttributesCommand { Id = OtherId, Title = "Aujeszky's Disease", LastUpdated = [1] }, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateProfileAttributes_ChecksNothing_WhenNeitherTitleIsBeingSet()
    {
        GivenTheRepositorySaves();

        var result = await CreateService().UpdateProfileAttributesAsync(
            new UpdateProfileAttributesCommand { Id = AujeszkyId, LastUpdated = [1] }, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        profileRepository.Verify(repo => repo.GetAllProfilesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateProfileAttributes_IsRefused_WhenTheNewScenarioTitleReadsTheSameAsASiblingScenario()
    {
        GivenStoredProfiles(Stored(
            AujeszkyId,
            "<p>Aujeszky's Disease</p>",
            Scenario(ScenarioAId, "<p>Wet spring</p>"),
            Scenario(ScenarioBId, "<p>Dry summer</p>")));

        var act = () => CreateService().UpdateProfileAttributesAsync(
            new UpdateProfileAttributesCommand { Id = ScenarioBId, ScenarioTitle = "Wet spring", LastUpdated = [1] }, CancellationToken.None);

        (await act.Should().ThrowAsync<ProfileTitleRefusedException>())
            .WithMessage(ProfileManagementService.ScenarioTitleInUseMessage);
    }

    [Fact]
    public async Task UpdateProfileAttributes_IsAllowed_WhenTheScenarioTitleIsUnchanged_OrIsAnotherProfilesScenarioTitle()
    {
        GivenStoredProfiles(
            Stored(AujeszkyId, "<p>Aujeszky's Disease</p>", Scenario(ScenarioAId, "<p>Wet spring</p>")),
            Stored(OtherId, "<p>Anthrax</p>", Scenario(ScenarioBId, "<p>Dry summer</p>")));
        GivenTheRepositorySaves();

        var unchanged = await CreateService().UpdateProfileAttributesAsync(
            new UpdateProfileAttributesCommand { Id = ScenarioAId, ScenarioTitle = "Wet spring", LastUpdated = [1] }, CancellationToken.None);
        var borrowedFromAnotherProfile = await CreateService().UpdateProfileAttributesAsync(
            new UpdateProfileAttributesCommand { Id = ScenarioBId, ScenarioTitle = "Wet spring", LastUpdated = [1] }, CancellationToken.None);

        unchanged.IsSuccess.Should().BeTrue();
        borrowedFromAnotherProfile.IsSuccess.Should().BeTrue();
    }
}
