using CDC.Api.Application;
using CDC.Api.Domain.Common;
using CDC.Api.Domain.Exceptions;
using CDC.Api.Features.ProfileManagement.Commands;
using CDC.Api.Features.ProfileManagement.Dtos;
using CDC.Api.Features.ProfileManagement.Interfaces;
using CDC.Api.Features.ProfileManagement.Mapping;
using CDC.Api.Features.ProfileSearch.Interfaces;
using CDC.Common.Contracts;
using ReviewType = CDC.Api.Domain.Entities.ReviewType;

namespace CDC.Api.Features.ProfileManagement;

/// <summary>
/// Default <see cref="IProfileManagementService"/>: reads and writes through
/// <see cref="IProfileManagementRepository"/> and maps domain entities onto the DTOs the API
/// returns.
/// </summary>
/// <param name="repository">Profile management data access.</param>
/// <param name="profileRepository">Reads every profile's title, so a new or changed title can be checked against the others.</param>
/// <param name="userContext">The current user's profile-authoring role flags.</param>
/// <param name="logger">Structured logger.</param>
public sealed class ProfileManagementService(
    IProfileManagementRepository repository,
    IProfileRepository profileRepository,
    IUserContext userContext,
    ILogger<ProfileManagementService> logger)
    : IProfileManagementService
{
    /// <summary>The legacy <c>Profile.Save</c> message when the user may not edit a profile.</summary>
    public const string EditNotPermittedMessage = "You do not have permission to edit profile data.";

    /// <summary>What <c>spiProfile</c> says when a profile title is already in use, which the page shows as it was shown in legacy.</summary>
    public const string ProfileTitleInUseMessage = "The profile title is already in use for a different profile";

    /// <summary>What <c>spiProfile</c> says when a scenario title is already in use by another scenario of the same profile.</summary>
    public const string ScenarioTitleInUseMessage = "The scenario title is already in use for a different scenario belonging to the same profile";

    /// <inheritdoc />
    public async Task<CreateProfileResultDto> CreateProfileAsync(CreateProfileCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await EnsureTitleIsNotInUseAsync(command, cancellationToken);

        var result = await repository.CreateProfileAsync(command, cancellationToken);
        logger.CreatedProfile(result.NewProfileId);

        return result.ToDto();
    }

    /// <inheritdoc />
    public async Task<Result<UpdateProfileAttributesResultDto>> UpdateProfileAttributesAsync(
        UpdateProfileAttributesCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // The legacy Profile.CanEditProfile(): a profile editor who is not a user management system account.
        if (!userContext.IsProfileEditor || userContext.IsUserManagementSystem)
        {
            logger.EditRefused(command.Id);

            return Result.Forbidden<UpdateProfileAttributesResultDto>(EditNotPermittedMessage);
        }

        await EnsureTitleIsNotInUseAsync(command, cancellationToken);

        var newLastUpdated = await repository.UpdateProfileAttributesAsync(command, cancellationToken);
        logger.UpdatedProfileAttributes(command.Id);

        return Result.Success(new UpdateProfileAttributesResultDto { NewLastUpdated = newLastUpdated });
    }

    // spiProfile and spuProfile refuse a title only when it equals another's exactly as stored. Stored titles are HTML the legacy editor
    // wrapped in a paragraph (<p>Aujeszky's Disease</p>), and the page's editor sends the title without it, so a duplicate was never caught.
    // The titles are compared as a reader sees them instead; the procedures still refuse an exact duplicate.
    private async Task EnsureTitleIsNotInUseAsync(CreateProfileCommand command, CancellationToken cancellationToken)
    {
        var isScenario = command.ParentId != Guid.Empty;
        var title = isScenario ? command.ScenarioTitle : command.Title;

        if (ProfileTitleText.ToVisibleText(title).Length == 0)
        {
            return;
        }

        var profiles = await profileRepository.GetAllProfilesAsync(cancellationToken);

        var inUse = isScenario
            ? profiles.FirstOrDefault(profile => profile.Id == command.ParentId)?.WhatIfScenarios
                .Any(scenario => scenario.ScenarioId != command.Id && ProfileTitleText.AreSame(scenario.ScenarioTitle, title)) == true
            : profiles.Any(profile => profile.Id != command.Id && ProfileTitleText.AreSame(profile.Title, title));

        if (inUse)
        {
            throw new ProfileTitleRefusedException(isScenario ? ScenarioTitleInUseMessage : ProfileTitleInUseMessage);
        }
    }

    // Only a title that has changed is checked, so a profile that already shares its title with another (from before this check) can
    // still have its species changed and be saved.
    private async Task EnsureTitleIsNotInUseAsync(UpdateProfileAttributesCommand command, CancellationToken cancellationToken)
    {
        var hasTitle = ProfileTitleText.ToVisibleText(command.Title).Length > 0;
        var hasScenarioTitle = ProfileTitleText.ToVisibleText(command.ScenarioTitle).Length > 0;

        if (!hasTitle && !hasScenarioTitle)
        {
            return;
        }

        var profiles = await profileRepository.GetAllProfilesAsync(cancellationToken);

        if (hasTitle)
        {
            var current = profiles.FirstOrDefault(profile => profile.Id == command.Id);
            var changed = current is null || !ProfileTitleText.AreSame(current.Title, command.Title);

            if (changed && profiles.Any(profile => profile.Id != command.Id && ProfileTitleText.AreSame(profile.Title, command.Title)))
            {
                throw new ProfileTitleRefusedException(ProfileTitleInUseMessage);
            }
        }

        if (hasScenarioTitle)
        {
            var parent = profiles.FirstOrDefault(profile => profile.WhatIfScenarios.Any(scenario => scenario.ScenarioId == command.Id));
            var current = parent?.WhatIfScenarios.First(scenario => scenario.ScenarioId == command.Id);
            var changed = current is null || !ProfileTitleText.AreSame(current.ScenarioTitle, command.ScenarioTitle);

            if (changed && parent is not null && parent.WhatIfScenarios.Any(scenario =>
                    scenario.ScenarioId != command.Id && ProfileTitleText.AreSame(scenario.ScenarioTitle, command.ScenarioTitle)))
            {
                throw new ProfileTitleRefusedException(ScenarioTitleInUseMessage);
            }
        }
    }

    /// <inheritdoc />
    public async Task<DeleteProfileVersionResultDto?> DeleteProfileVersionAsync(
        Guid profileVersionId,
        CancellationToken cancellationToken)
    {
        var result = await repository.DeleteProfileVersionAsync(profileVersionId, cancellationToken);

        if (result is null)
        {
            logger.ProfileVersionNotFoundForDeletion(profileVersionId);
            return null;
        }

        logger.DeletedProfileVersion(profileVersionId);

        return result.ToDto();
    }

    /// <inheritdoc />
    public async Task<NewProfileVersionResultDto> CreateNewProfileVersionAsync(
        CreateNewProfileVersionCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var newProfileVersionId = await repository.CreateNewProfileVersionAsync(command, cancellationToken);
        logger.CreatedNewProfileVersion(newProfileVersionId, command.ProfileVersionId);

        return new NewProfileVersionResultDto { NewProfileVersionId = newProfileVersionId };
    }

    /// <inheritdoc />
    public async Task<ProfileAttributesDto?> GetProfileAttributesAsync(Guid profileId, CancellationToken cancellationToken)
    {
        var profile = await repository.GetProfileAttributesAsync(profileId, cancellationToken);

        if (profile is null)
        {
            logger.ProfileNotFound(profileId);
            return null;
        }

        logger.RetrievedProfileAttributes(profileId);

        return profile.ToDto();
    }

    /// <inheritdoc />
    public async Task<NewProfileDefaultsDto?> GetNewProfileDefaultsAsync(
        Guid cloneProfileVersionId,
        bool isWhatIfScenario,
        CancellationToken cancellationToken)
    {
        var defaults = await repository.GetNewProfileDefaultsAsync(cloneProfileVersionId, isWhatIfScenario, cancellationToken);

        if (defaults is null)
        {
            return null;
        }

        logger.RetrievedNewProfileDefaults(cloneProfileVersionId);

        return defaults.ToDto();
    }

    /// <inheritdoc />
    public async Task<AffectedSpeciesDto?> GetAffectedSpeciesAsync(Guid speciesId, CancellationToken cancellationToken)
    {
        var species = await repository.GetAffectedSpeciesAsync(speciesId, cancellationToken);

        return species?.ToDto();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ProfileStatusTypeDto>> GetProfileStatusTypesAsync(CancellationToken cancellationToken)
    {
        var statusTypes = await repository.GetProfileStatusTypesAsync(cancellationToken);
        logger.RetrievedProfileStatusTypes(statusTypes.Count);

        return [.. statusTypes.Select(status => status.ToDto())];
    }

    /// <inheritdoc />
    public async Task SetProfileVersionPublicAccessAsync(Guid profileVersionId, CancellationToken cancellationToken)
    {
        await repository.SetProfileVersionPublicAccessAsync(profileVersionId, cancellationToken);
        logger.TogglePublicAccess(profileVersionId);
    }

    /// <inheritdoc />
    public async Task UpdateProfileStatusAsync(Guid profileId, Guid profileStatusId, CancellationToken cancellationToken)
    {
        await repository.UpdateProfileStatusAsync(profileId, profileStatusId, cancellationToken);
        logger.UpdatedProfileStatus(profileId, profileStatusId);
    }

    /// <inheritdoc />
    public Task<GetManageProfileResponse?> GetManageProfileAsync(Guid profileId, CancellationToken cancellationToken) =>
        GetManageProfileAsync(profileId, null, cancellationToken);

    /// <inheritdoc />
    public async Task<GetManageProfileResponse?> GetManageProfileAsync(Guid profileId, Guid? profileVersionId, CancellationToken cancellationToken)
    {
        var storedProfile = await repository.GetProfileAttributesAsync(profileId, cancellationToken);

        if (storedProfile is null)
        {
            logger.ProfileNotFound(profileId);
            return null;
        }

        // A user who may not view the profile's drafts is shown the profile as if it had none, so every page built from
        // this response falls back to the published version.
        var draftIsHidden = storedProfile.CurrentDraftProfileVersionId != Guid.Empty && !ProfileAccess.CanViewDraft(userContext, storedProfile.Id);
        var profile = draftIsHidden ? storedProfile with { CurrentDraftProfileVersionId = Guid.Empty } : storedProfile;

        // With no published version to fall back to, the draft was all there was to see, so the request is refused as the
        // legacy GetProfileVersionSection was, rather than answered with a profile that has no version.
        if (draftIsHidden && ResolveCurrentProfileVersionId(profile) == Guid.Empty)
        {
            throw new UnauthorizedAccessException("The acting user may not view any version of this profile.");
        }

        var publicVersionLabel = await FormatVersionLabelAsync(profile.CurrentPublicVersionId, cancellationToken);
        var publishedVersionLabel = await FormatVersionLabelAsync(profile.CurrentPublishedProfileVersionId, cancellationToken);
        var draftVersionLabel = await FormatVersionLabelAsync(profile.CurrentDraftProfileVersionId, cancellationToken);
        var statusName = await ResolveProfileStatusNameAsync(profile.ProfileStatusId, cancellationToken);
        var linkVisibility = await BuildLinkVisibilityAsync(profile, cancellationToken);
        var latestVersionId = ResolveLatestVersionId(profile);
        var newDraftVersionLabel = await FormatNewDraftVersionLabelAsync(latestVersionId, cancellationToken);
        // The version the user is browsing decides what they may do and which dates are shown. Taking the profile's current version
        // instead made an older version look editable, and the page then loaded and saved the current draft in its place.
        var currentProfileVersionId = profileVersionId is { } requestedVersionId && requestedVersionId != Guid.Empty
            ? requestedVersionId
            : ResolveCurrentProfileVersionId(profile);
        var currentVersionSummary = await repository.GetProfileVersionSummaryAsync(currentProfileVersionId, cancellationToken);
        var version = currentVersionSummary is null ? (ProfileVersionFacts?)null : ProfileVersionFacts.From(profile.Id, currentVersionSummary);
        var canEditAllSections = Allows(version, current => current.IsCurrentDraft && ProfileAccess.IsEditor(userContext));
        var canEditReviewDates = Allows(version, current => ProfileAccess.CanEditReviewDates(userContext, current));

        logger.RetrievedProfileAttributes(profileId);

        return new GetManageProfileResponse
        {
            ProfileId = profile.Id,
            ProfileTitle = profile.Title,
            ScenarioTitle = profile.ParentId == Guid.Empty ? "Current situation" : profile.ScenarioTitle,
            IsWhatIfScenario = profile.ParentId != Guid.Empty,
            LatestPublishedVersionPublic = publicVersionLabel,
            LatestPublishedVersionDefraNetOnly = publishedVersionLabel,
            LatestDraftVersion = draftVersionLabel,
            ProfileStatus = statusName,
            ProfileStatusId = profile.ProfileStatusId,
            CurrentProfileVersionId = currentProfileVersionId,
            NewDraftVersionLabel = newDraftVersionLabel,
            LatestVersionId = latestVersionId,
            CurrentPublishedVersionId = profile.CurrentPublishedProfileVersionId,
            LinkVisibility = linkVisibility,
            CurrentVersionNumber = currentVersionSummary is null
                ? string.Empty
                : $"{currentVersionSummary.VersionMajor}.{currentVersionSummary.VersionMinor}",
            CurrentVersionIsPublished = currentVersionSummary?.IsPublished ?? false,
            CurrentVersionValidFrom = currentVersionSummary?.EffectiveDateFrom,
            CurrentVersionValidTo = currentVersionSummary?.EffectiveDateTo,
            CanPrintProfileSection = Allows(version, current => ProfileAccess.CanPrintDraft(userContext, current)),
            CanViewProfileReports = Allows(version, current => ProfileAccess.CanRunDraftReports(userContext, current)),
            CanEditProfileSection = Allows(version, current => ProfileAccess.CanEditAnySection(userContext, current)),
            CanEditAllSections = canEditAllSections,
            EditableSectionIds = version is { IsCurrentDraft: true } && !canEditAllSections ? [.. userContext.GetAssignedSectionIds(profile.Id)] : [],
            CanEditAuthorReviewDates = canEditReviewDates,
            CanEditVaReviewDates = canEditReviewDates,
            CanEditPolicyReviewDates = canEditReviewDates,
            CanClearProfileSection = Allows(version, current => ProfileAccess.CanClearSection(userContext, current)),
            CanAddReviewComments = Allows(version, current => ProfileAccess.CanWriteReviewComments(userContext, current)),
            CanViewNotes = ProfileAccess.CanViewDraft(userContext, storedProfile.Id),
            CanViewReviewComments = Allows(version, current => ProfileAccess.CanViewDraftTabs(userContext, current)),
            CanViewContributions = Allows(version, current => ProfileAccess.CanViewDraftTabs(userContext, current)),
            CanViewAllRevisionDates = Allows(version, current => ProfileAccess.CanViewDraftTabs(userContext, current))
        };
    }

    private static bool Allows(ProfileVersionFacts? version, Func<ProfileVersionFacts, bool> rule) => version is { } current && rule(current);

    /// <summary>Legacy <c>profileData.LatestVersion</c>: the current draft, else the current
    /// published version - never the public version.</summary>
    private static Guid ResolveLatestVersionId(Domain.Entities.Profile profile) =>
        profile.CurrentDraftProfileVersionId != Guid.Empty
            ? profile.CurrentDraftProfileVersionId
            : profile.CurrentPublishedProfileVersionId;

    /// <summary>
    /// Formats <see cref="ResolveLatestVersionId"/> as <c>{VersionMajor}.{VersionMinor + 1}</c>,
    /// matching <c>ManageProfile.aspx.vb</c>'s "Create new draft version" link text verbatim.
    /// </summary>
    private async Task<string> FormatNewDraftVersionLabelAsync(Guid latestVersionId, CancellationToken cancellationToken)
    {
        var latestVersion = await repository.GetProfileVersionSummaryAsync(latestVersionId, cancellationToken);

        return latestVersion is null ? string.Empty : $"{latestVersion.VersionMajor}.{latestVersion.VersionMinor + 1}";
    }

    /// <summary>
    /// Computes the "Manage profile" action link visibility, matching
    /// <c>ManageProfile.aspx.vb</c>'s <c>RefreshDisplay</c> and the underlying
    /// <c>Profile.vb</c>/<c>ProfileContributorList.vb</c> rules verbatim, including their exact
    /// short-circuit order.
    /// </summary>
    private async Task<ManageProfileLinkVisibilityDto> BuildLinkVisibilityAsync(
        Domain.Entities.Profile profile,
        CancellationToken cancellationToken)
    {
        var isWhatIfScenario = profile.ParentId != Guid.Empty;
        var hasCurrentDraftVersion = profile.CurrentDraftProfileVersionId != Guid.Empty;
        var hasCurrentPublishedVersion = profile.CurrentPublishedProfileVersionId != Guid.Empty;

        // Only relevant for a what-if scenario: ParentProfile.CurrentPublishedVersion/HasPublicVersion.
        var parentProfile = isWhatIfScenario
            ? await repository.GetProfileAttributesAsync(profile.ParentId, cancellationToken)
            : null;
        var parentHasPublishedVersion = parentProfile is not null && parentProfile.CurrentPublishedProfileVersionId != Guid.Empty;
        var parentHasPublicVersion = parentProfile is not null && parentProfile.CurrentPublicVersionId != Guid.Empty;

        // GetProfileVersionSummaryAsync already returns null (=> not public) for Guid.Empty, so
        // the "has a version" checks above do not need to gate these calls.
        var parentPublishedVersionIsPublic = await IsVersionPublicAsync(
            parentProfile?.CurrentPublishedProfileVersionId ?? Guid.Empty, cancellationToken);
        var currentPublishedVersionIsPublic = await IsVersionPublicAsync(profile.CurrentPublishedProfileVersionId, cancellationToken);

        // ProfileContributorList.CanGetContributorList() / Profile.CanCreateProfile() /
        // Profile.CanEditProfile(): all identity.IsProfileEditor AndAlso Not IsUserManagementSystem.
        var isProfileEditorNotUserManagement = userContext.IsProfileEditor && !userContext.IsUserManagementSystem;

        var canPublish = ComputeCanPublish(hasCurrentDraftVersion, isWhatIfScenario, parentHasPublishedVersion, userContext.IsProfileEditor);
        var canPublishPublic = ComputeCanPublishPublic(isWhatIfScenario, parentHasPublishedVersion, canPublish, parentPublishedVersionIsPublic);
        var canChangePublicAccess = ComputeCanChangePublicAccess(
            hasCurrentPublishedVersion,
            currentPublishedVersionIsPublic,
            isWhatIfScenario,
            parentHasPublicVersion,
            isProfileEditorNotUserManagement);

        return new ManageProfileLinkVisibilityDto
        {
            CanEditProperties = isProfileEditorNotUserManagement && (isWhatIfScenario || hasCurrentDraftVersion),
            CanMaintainContributorsAndReviewers = isProfileEditorNotUserManagement,
            CanViewContributionsReport = (userContext.IsProfileEditor || userContext.IsPolicyProfileUser) && !userContext.IsUserManagementSystem,
            CanCreateNewDraftVersion = userContext.IsProfileEditor,
            CanDeleteCurrentVersion = hasCurrentDraftVersion && userContext.IsProfileEditor,
            CanCloneNewProfile = isProfileEditorNotUserManagement && !isWhatIfScenario,
            CanCloneNewScenario = isProfileEditorNotUserManagement,
            CanPublishPublic = canPublishPublic,
            CanPublishDefranetOnly = canPublish,
            CanAllowPublicAccess = canChangePublicAccess && profile.CurrentPublishedProfileVersionId != profile.CurrentPublicVersionId
        };
    }

    private async Task<bool> IsVersionPublicAsync(Guid profileVersionId, CancellationToken cancellationToken)
    {
        var summary = await repository.GetProfileVersionSummaryAsync(profileVersionId, cancellationToken);

        return summary?.IsPublic ?? false;
    }

    /// <summary>Profile.CanPublish(): false with no draft; false for a what-if scenario whose
    /// parent has no published version; otherwise identity.IsProfileEditor.</summary>
    private static bool ComputeCanPublish(bool hasCurrentDraftVersion, bool isWhatIfScenario, bool parentHasPublishedVersion, bool isProfileEditor)
    {
        if (!hasCurrentDraftVersion)
        {
            return false;
        }

        if (isWhatIfScenario && !parentHasPublishedVersion)
        {
            return false;
        }

        return isProfileEditor;
    }

    /// <summary>Profile.CanPublishPublic(): for a what-if scenario whose parent has a published
    /// version, only when that published version is itself public; otherwise same as CanPublish().</summary>
    private static bool ComputeCanPublishPublic(
        bool isWhatIfScenario, bool parentHasPublishedVersion, bool canPublish, bool parentPublishedVersionIsPublic) =>
        isWhatIfScenario && parentHasPublishedVersion
            ? canPublish && parentPublishedVersionIsPublic
            : canPublish;

    /// <summary>SetProfileVersionPublicAccessCommand.CanChangePublicAccess(profile.Id).</summary>
    private static bool ComputeCanChangePublicAccess(
        bool hasCurrentPublishedVersion,
        bool currentPublishedVersionIsPublic,
        bool isWhatIfScenario,
        bool parentHasPublicVersion,
        bool isProfileEditorNotUserManagement)
    {
        if (!hasCurrentPublishedVersion)
        {
            return false;
        }

        if (currentPublishedVersionIsPublic)
        {
            return false;
        }

        if (isWhatIfScenario && !parentHasPublicVersion)
        {
            return false;
        }

        return isProfileEditorNotUserManagement;
    }

    /// <summary>Draft take priority, then published, then public - matching the legacy "most
    /// current" version a user expects to browse/edit.</summary>
    private static Guid ResolveCurrentProfileVersionId(Domain.Entities.Profile profile)
    {
        if (profile.CurrentDraftProfileVersionId != Guid.Empty)
        {
            return profile.CurrentDraftProfileVersionId;
        }

        if (profile.CurrentPublishedProfileVersionId != Guid.Empty)
        {
            return profile.CurrentPublishedProfileVersionId;
        }

        return profile.CurrentPublicVersionId;
    }

    private async Task<string> FormatVersionLabelAsync(Guid profileVersionId, CancellationToken cancellationToken)
    {
        var summary = await repository.GetProfileVersionSummaryAsync(profileVersionId, cancellationToken);

        return summary is null ? "- none -" : $"{summary.VersionMajor}.{summary.VersionMinor}";
    }

    private async Task<string> ResolveProfileStatusNameAsync(Guid profileStatusId, CancellationToken cancellationToken)
    {
        var statusTypes = await repository.GetProfileStatusTypesAsync(cancellationToken);

        return statusTypes.FirstOrDefault(status => status.Id == profileStatusId)?.Name ?? string.Empty;
    }
}
