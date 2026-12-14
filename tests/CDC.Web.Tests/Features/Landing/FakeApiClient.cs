using CDC.Web.Infrastructure;
using CDC.Web.Models;

namespace CDC.Web.Tests.Features.Landing;

// Test double for IApiClient so controller/health-check unit tests don't need a real HTTP call.
internal sealed class FakeApiClient( // NOSONAR
    ApiHealthResponse? response = null,
    Exception? throwOnGetHealth = null,
    IReadOnlyList<ProfileSearchResultDto>? searchResults = null,
    Exception? throwOnSearchProfiles = null,
    ProfileAttributesDto? profileAttributes = null,
    Exception? throwOnGetProfileAttributes = null,
    UpdateProfileTitleResult? updateProfileTitleResult = null,
    ManageProfileViewModel? manageProfile = null,
    Exception? throwOnGetManageProfile = null,
    IReadOnlyList<ProfileStatusTypeDto>? profileStatusTypes = null,
    UpdateProfileStatusResult? updateProfileStatusResult = null,
    IReadOnlyList<StaticReportListItemDto>? staticReports = null,
    Exception? throwOnGetCurrentStaticReports = null,
    IReadOnlyList<StaticReportListItemDto>? staticReportHistory = null,
    Exception? throwOnGetStaticReportHistory = null,
    bool canUploadStaticReports = true,
    UploadStaticReportResult? uploadStaticReportResult = null,
    DeleteStaticReportVersionResult? deleteStaticReportVersionResult = null,
    CreateNewProfileVersionResult? createNewProfileVersionResult = null,
    DeleteProfileVersionResult? deleteProfileVersionResult = null,
    bool staticReportOperationResult = false,
    Exception? throwOnStaticReportOperation = null,
    PublishProfileResult? publishProfileResult = null,
    Exception? throwOnGetManageProfileForAVersion = null,
    Action? onSearchProfiles = null,
    bool setProfileVersionPublicAccessResult = true,
    bool canFilterToMyProfiles = false,
    Exception? throwOnCanFilterToMyProfiles = null,
    Exception? throwOnPublishProfile = null) : IApiClient
{
    private readonly ApiHealthResponse? _response = response ?? new ApiHealthResponse("Healthy", 1, DateTime.UtcNow);
    private readonly IReadOnlyList<ProfileSearchResultDto> _searchResults = searchResults ?? [];
    private readonly IReadOnlyList<ProfileStatusTypeDto> _profileStatusTypes = profileStatusTypes ?? [];
    private readonly IReadOnlyList<StaticReportListItemDto> _staticReports = staticReports ?? [];
    private readonly IReadOnlyList<StaticReportListItemDto> _staticReportHistory = staticReportHistory ?? [];
    private readonly UploadStaticReportResult _uploadStaticReportResult =
        uploadStaticReportResult ?? new UploadStaticReportResult(UploadStaticReportOutcome.Success, null);
    private readonly DeleteStaticReportVersionResult _deleteStaticReportVersionResult =
        deleteStaticReportVersionResult ?? new DeleteStaticReportVersionResult(DeleteStaticReportVersionOutcome.Success, null);
    private readonly UpdateProfileTitleResult _updateProfileTitleResult =
        updateProfileTitleResult ?? new UpdateProfileTitleResult(UpdateProfileTitleOutcome.Success, null);
    private readonly UpdateProfileStatusResult _updateProfileStatusResult =
        updateProfileStatusResult ?? new UpdateProfileStatusResult(UpdateProfileStatusOutcome.Success, null);
    private readonly CreateNewProfileVersionResult _createNewProfileVersionResult =
        createNewProfileVersionResult ?? new CreateNewProfileVersionResult(CreateNewProfileVersionOutcome.Success, Guid.NewGuid(), null);
    private readonly DeleteProfileVersionResult _deleteProfileVersionResult =
        deleteProfileVersionResult ?? new DeleteProfileVersionResult(DeleteProfileVersionOutcome.Success, false, null);
    private readonly PublishProfileResult _publishProfileResult =
        publishProfileResult ?? new PublishProfileResult(PublishProfileOutcome.Success, Guid.NewGuid(), null);

    public Task<ApiHealthResponse?> GetHealthAsync(CancellationToken cancellationToken = default) =>
        throwOnGetHealth is not null
            ? Task.FromException<ApiHealthResponse?>(throwOnGetHealth)
            : Task.FromResult(_response);

    /// <summary>Gets whether the most recent search asked for only the user's own profiles, or <see langword="null"/> before any search.</summary>
    public bool? LastSearchDisplayMyProfiles { get; private set; }

    /// <summary>Gets how many times it was asked whether the user may filter to their own profiles.</summary>
    public int CanFilterToMyProfilesCalls { get; private set; }

    public Task<IReadOnlyList<ProfileSearchResultDto>> SearchProfilesAsync(
        string? searchText,
        bool displayPublished,
        bool displayDraft,
        bool displayScenarios,
        bool displayMyProfiles,
        SearchForType searchForType,
        CancellationToken cancellationToken = default)
    {
        LastSearchDisplayMyProfiles = displayMyProfiles;
        onSearchProfiles?.Invoke();

        return throwOnSearchProfiles is not null
            ? Task.FromException<IReadOnlyList<ProfileSearchResultDto>>(throwOnSearchProfiles)
            : Task.FromResult(_searchResults);
    }

    public Task<bool> CanFilterToMyProfilesAsync(CancellationToken cancellationToken = default)
    {
        CanFilterToMyProfilesCalls++;

        return throwOnCanFilterToMyProfiles is not null
            ? Task.FromException<bool>(throwOnCanFilterToMyProfiles)
            : Task.FromResult(canFilterToMyProfiles);
    }

    public Task<ProfileAttributesDto?> GetProfileAttributesAsync(Guid profileId, CancellationToken cancellationToken = default) =>
        throwOnGetProfileAttributes is not null
            ? Task.FromException<ProfileAttributesDto?>(throwOnGetProfileAttributes)
            : Task.FromResult(profileAttributes);

    /// <summary>Gets the title most recently sent to <see cref="UpdateProfileTitleAsync"/>, or <see langword="null"/> when none was.</summary>
    public string? LastUpdatedProfileTitle { get; private set; }

    public Task<UpdateProfileTitleResult> UpdateProfileTitleAsync(
        Guid profileId,
        string title,
        byte[] lastUpdated,
        CancellationToken cancellationToken = default)
    {
        LastUpdatedProfileTitle = title;

        return Task.FromResult(_updateProfileTitleResult);
    }

    public Task<ManageProfileViewModel?> GetManageProfileAsync(Guid profileId, CancellationToken cancellationToken = default) =>
        throwOnGetManageProfile is not null
            ? Task.FromException<ManageProfileViewModel?>(throwOnGetManageProfile)
            : Task.FromResult(manageProfile);

    /// <summary>Gets the version most recently asked for through the version-aware <c>GetManageProfileAsync</c>, or <see langword="null"/>
    /// when that call named none.</summary>
    public Guid? LastManageProfileVersionId { get; private set; }

    public Task<ManageProfileViewModel?> GetManageProfileAsync(Guid profileId, Guid? profileVersionId, CancellationToken cancellationToken = default)
    {
        LastManageProfileVersionId = profileVersionId;

        return profileVersionId is not null && throwOnGetManageProfileForAVersion is not null
            ? Task.FromException<ManageProfileViewModel?>(throwOnGetManageProfileForAVersion)
            : GetManageProfileAsync(profileId, cancellationToken);
    }

    public Task<ResolveExternalUserResult> ResolveExternalUserAsync(
        ResolveExternalUserRequestDto request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ResolveExternalUserResult(ResolveExternalUserOutcome.Error, null));

    public Task<ResolveInternalUserResult> ResolveInternalUserAsync(
        ResolveInternalUserRequestDto request,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ResolveInternalUserResult(ResolveInternalUserOutcome.Error, null));

    public Task<ResolveInternalUserResult> GetInternalUserAsync(Guid ssoUserIdInt, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ResolveInternalUserResult(ResolveInternalUserOutcome.Error, null));

    public Task<ResolveInternalUserResult> GetInternalUserByIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ResolveInternalUserResult(ResolveInternalUserOutcome.Error, null));

    public Task<UserLookupResult> LookUpUserByEmailAsync(UserLookupKind kind, string emailAddress, CancellationToken cancellationToken = default) =>
        Task.FromResult(new UserLookupResult(UserLookupOutcome.Error, null));

    public Task<IReadOnlyList<ProfileStatusTypeDto>> GetProfileStatusTypesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_profileStatusTypes);

    /// <summary>Gets the profile and status most recently sent to <see cref="UpdateProfileStatusAsync"/>, or <see langword="null"/> when none was.</summary>
    public (Guid ProfileId, Guid ProfileStatusId)? LastUpdatedProfileStatus { get; private set; }

    public Task<UpdateProfileStatusResult> UpdateProfileStatusAsync(
        Guid profileId,
        Guid profileStatusId,
        CancellationToken cancellationToken = default)
    {
        LastUpdatedProfileStatus = (profileId, profileStatusId);

        return Task.FromResult(_updateProfileStatusResult);
    }

    /// <summary>Gets the arguments most recently sent to <see cref="GetCurrentStaticReportsAsync"/>, or <see langword="null"/> when there was no call.</summary>
    public (bool IsUserManual, bool PublicOnly)? LastStaticReportsRequest { get; private set; }

    public Task<IReadOnlyList<StaticReportListItemDto>> GetCurrentStaticReportsAsync(
        bool isUserManual = false,
        bool publicOnly = true,
        CancellationToken cancellationToken = default)
    {
        LastStaticReportsRequest = (isUserManual, publicOnly);

        return throwOnGetCurrentStaticReports is not null
            ? Task.FromException<IReadOnlyList<StaticReportListItemDto>>(throwOnGetCurrentStaticReports)
            : Task.FromResult(_staticReports);
    }

    public Task<IReadOnlyList<StaticReportListItemDto>> GetStaticReportHistoryAsync(
        Guid staticReportId,
        bool publicOnly = true,
        CancellationToken cancellationToken = default) =>
        throwOnGetStaticReportHistory is not null
            ? Task.FromException<IReadOnlyList<StaticReportListItemDto>>(throwOnGetStaticReportHistory)
            : Task.FromResult(_staticReportHistory);

    public Task<bool> CanUploadStaticReportsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(canUploadStaticReports);

    public Task<bool> SetStaticReportPublicAccessAsync(Guid staticReportVersionId, CancellationToken cancellationToken = default) =>
        throwOnStaticReportOperation is not null
            ? Task.FromException<bool>(throwOnStaticReportOperation)
            : Task.FromResult(staticReportOperationResult);

    public string? LastUploadedStaticReportTitle { get; private set; }

    public byte[]? LastUploadedStaticReportPdfData { get; private set; }

    public Task<UploadStaticReportResult> UploadStaticReportAsync(
        string title,
        byte[] pdfData,
        bool isUserManual,
        bool isPublic,
        CancellationToken cancellationToken = default)
    {
        LastUploadedStaticReportTitle = title;
        LastUploadedStaticReportPdfData = pdfData;

        return throwOnStaticReportOperation is not null
            ? Task.FromException<UploadStaticReportResult>(throwOnStaticReportOperation)
            : Task.FromResult(_uploadStaticReportResult);
    }

    public Task<DeleteStaticReportVersionResult> DeleteStaticReportVersionAsync(
        Guid staticReportVersionId,
        CancellationToken cancellationToken = default) =>
        throwOnStaticReportOperation is not null
            ? Task.FromException<DeleteStaticReportVersionResult>(throwOnStaticReportOperation)
            : Task.FromResult(_deleteStaticReportVersionResult);

    public Task<CreateNewProfileVersionResult> CreateNewProfileVersionAsync(
        Guid profileVersionId,
        bool isPublished,
        bool isPublic,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_createNewProfileVersionResult);

    public Task<PublishProfileResult> PublishProfileAsync(Guid profileId, bool isPublic, CancellationToken cancellationToken = default)
    {
        PublishedProfileId = profileId;
        PublishedAsPublic = isPublic;

        return throwOnPublishProfile is not null
            ? Task.FromException<PublishProfileResult>(throwOnPublishProfile)
            : Task.FromResult(_publishProfileResult);
    }

    /// <summary>Gets the profile the last publish request named, or <see langword="null"/> when none was made.</summary>
    public Guid? PublishedProfileId { get; private set; }

    /// <summary>Gets whether the last publish request asked for the version to be made public, or <see langword="null"/> when none was made.</summary>
    public bool? PublishedAsPublic { get; private set; }

    public Task<DeleteProfileVersionResult> DeleteProfileVersionAsync(Guid profileVersionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_deleteProfileVersionResult);

    /// <summary>Gets the version the last make-public request named, or <see langword="null"/> when none was made.</summary>
    public Guid? PublicAccessProfileVersionId { get; private set; }

    public Task<bool> SetProfileVersionPublicAccessAsync(Guid profileVersionId, CancellationToken cancellationToken = default)
    {
        PublicAccessProfileVersionId = profileVersionId;

        return Task.FromResult(setProfileVersionPublicAccessResult);
    }
}
