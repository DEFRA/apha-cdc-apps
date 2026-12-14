using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CDC.Common.Contracts;
using CDC.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace CDC.Web.Infrastructure;

public interface IApiClient
{
    Task<ApiHealthResponse?> GetHealthAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets enriched profile search results, with version history, from
    /// <c>GET /api/profile-search/search</c>. <paramref name="displayMyProfiles"/> keeps only the profiles the signed-in user is an author or a
    /// reviewer of.</summary>
    Task<IReadOnlyList<ProfileSearchResultDto>> SearchProfilesAsync(
        string? searchText,
        bool displayPublished,
        bool displayDraft,
        bool displayScenarios,
        bool displayMyProfiles,
        SearchForType searchForType,
        CancellationToken cancellationToken = default);

    /// <summary>Gets whether the signed-in user is offered the "Display my own profiles only" filter - an author or a reviewer of at least one
    /// profile - from <c>GET /api/profile-search/my-profiles-permission</c>.</summary>
    Task<bool> CanFilterToMyProfilesAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets a profile's attributes from <c>GET /api/profiles/{profileId}/attributes</c>.</summary>
    /// <returns>The profile's attributes, or <see langword="null"/> when no such profile exists.</returns>
    Task<ProfileAttributesDto?> GetProfileAttributesAsync(Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Updates a profile's title via <c>PUT /api/profiles/{profileId}</c>, leaving every
    /// other attribute unchanged.</summary>
    Task<UpdateProfileTitleResult> UpdateProfileTitleAsync(
        Guid profileId,
        string title,
        byte[] lastUpdated,
        CancellationToken cancellationToken = default);

    /// <summary>Gets the details shown on the "Manage profile" page from
    /// <c>GET /api/profiles/{profileId}/manage</c>.</summary>
    Task<ManageProfileViewModel?> GetManageProfileAsync(Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Gets the details shown on the "Manage profile" page for a user who followed a version's link, so CDC.Api can refuse
    /// them a draft they may not read. The version does not choose what is returned: the profile's current version does.</summary>
    Task<ManageProfileViewModel?> GetManageProfileAsync(Guid profileId, Guid? profileVersionId, CancellationToken cancellationToken = default);

    /// <summary>Resolves (or provisions) the external user matching the given CIDM claims via
    /// <c>POST /api/users/external/resolve</c>.</summary>
    Task<ResolveExternalUserResult> ResolveExternalUserAsync(ResolveExternalUserRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>Resolves the internal user matching the given Entra ID claims via
    /// <c>POST /api/users/internal/resolve</c>.</summary>
    Task<ResolveInternalUserResult> ResolveInternalUserAsync(ResolveInternalUserRequestDto request, CancellationToken cancellationToken = default);

    /// <summary>Reads the current record of the internal user with an Entra ID object id via
    /// <c>GET /api/users/internal/{ssoUserIdInt}</c>, so a signed-in session can follow changes to the user's permissions. A user with no
    /// row comes back as a limited-access user. Nothing is created or changed in CDC.Api.</summary>
    Task<ResolveInternalUserResult> GetInternalUserAsync(Guid ssoUserIdInt, CancellationToken cancellationToken = default);

    /// <summary>Reads the current role flags of the internal user with a <c>[dbo].[User].Id</c> via
    /// <c>GET /api/users/internal/by-id/{userId}</c>, so the session of a user LoadTesting signed in, who has no Entra ID object id, can
    /// follow changes to the user's permissions. A user with no row comes back as a limited-access user, and the name is not read. Nothing
    /// is created or changed in CDC.Api.</summary>
    Task<ResolveInternalUserResult> GetInternalUserByIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Finds the user holding an email address, for a LoadTesting sign-in, via <c>POST /api/users/internal/lookup</c> or
    /// <c>POST /api/users/external/lookup</c>. Nothing is created or changed in CDC.Api.</summary>
    /// <param name="kind">The kind of sign-in the user is wanted for.</param>
    /// <param name="emailAddress">The email address to look up.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    Task<UserLookupResult> LookUpUserByEmailAsync(UserLookupKind kind, string emailAddress, CancellationToken cancellationToken = default);

    /// <summary>Gets every profile status a profile can be set to, from <c>GET /api/profiles/status-types</c>.</summary>
    Task<IReadOnlyList<ProfileStatusTypeDto>> GetProfileStatusTypesAsync(CancellationToken cancellationToken = default);

    /// <summary>Updates a profile's status via <c>PUT /api/profiles/{profileId}/status</c>.</summary>
    Task<UpdateProfileStatusResult> UpdateProfileStatusAsync(
        Guid profileId,
        Guid profileStatusId,
        CancellationToken cancellationToken = default);

    /// <summary>Gets the current public static reports or manuals from <c>GET /api/static-reports</c>.</summary>
    Task<IReadOnlyList<StaticReportListItemDto>> GetCurrentStaticReportsAsync(
        bool isUserManual = false,
        bool publicOnly = true,
        CancellationToken cancellationToken = default);

    /// <summary>Gets every version of one static report or manual from
    /// <c>GET /api/static-reports/{staticReportId}/history</c>.</summary>
    Task<IReadOnlyList<StaticReportListItemDto>> GetStaticReportHistoryAsync(
        Guid staticReportId,
        bool publicOnly = true,
        CancellationToken cancellationToken = default);

    /// <summary>Gets whether the current user may upload static reports or user manuals from
    /// <c>GET /api/static-reports/upload-permission</c>.</summary>
    Task<bool> CanUploadStaticReportsAsync(CancellationToken cancellationToken = default);

    /// <summary>Uploads a new static report or user manual version via <c>POST /api/static-reports</c>.</summary>
    Task<UploadStaticReportResult> UploadStaticReportAsync(
        string title,
        byte[] pdfData,
        bool isUserManual,
        bool isPublic,
        CancellationToken cancellationToken = default);

    /// <summary>Marks one static report version as public via <c>PUT /api/static-reports/versions/{staticReportVersionId}/public</c>.</summary>
    Task<bool> SetStaticReportPublicAccessAsync(Guid staticReportVersionId, CancellationToken cancellationToken = default);

    /// <summary>Deletes a static report or user manual version via
    /// <c>DELETE /api/static-reports/versions/{staticReportVersionId}</c>.</summary>
    Task<DeleteStaticReportVersionResult> DeleteStaticReportVersionAsync(
        Guid staticReportVersionId,
        CancellationToken cancellationToken = default);

    /// <summary>Creates a new version of a profile via <c>POST /api/profiles/versions</c>.</summary>
    /// <param name="profileVersionId">The profile version to base the new version on. Must be the latest version.</param>
    /// <param name="isPublished">Whether the new version is published rather than a draft.</param>
    /// <param name="isPublic">Whether the new version is publicly visible. Only valid when <paramref name="isPublished"/> is <see langword="true"/>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    Task<CreateNewProfileVersionResult> CreateNewProfileVersionAsync(
        Guid profileVersionId,
        bool isPublished,
        bool isPublic,
        CancellationToken cancellationToken = default);

    /// <summary>Publishes a profile's current draft version via <c>POST /api/profiles/{profileId}/publish</c>. The draft is
    /// validated first, as the legacy "Manage profile" page did, and a draft with validation errors is not published.</summary>
    /// <param name="profileId">The profile to publish.</param>
    /// <param name="isPublic">Whether the published version is also made public rather than visible to DefraNet only.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    Task<PublishProfileResult> PublishProfileAsync(Guid profileId, bool isPublic, CancellationToken cancellationToken = default);

    /// <summary>Deletes a profile version via <c>DELETE /api/profiles/versions/{profileVersionId}</c>.</summary>
    Task<DeleteProfileVersionResult> DeleteProfileVersionAsync(Guid profileVersionId, CancellationToken cancellationToken = default);

    /// <summary>Makes a published profile version public via <c>PUT /api/profiles/versions/{profileVersionId}/public-access</c>,
    /// as the legacy "Allow public access" link did. This cannot be undone.</summary>
    /// <returns><see langword="true"/> when the version was made public.</returns>
    Task<bool> SetProfileVersionPublicAccessAsync(Guid profileVersionId, CancellationToken cancellationToken = default);
}

// Thin typed HttpClient wrapper around CDC.Api. All business-logic/data calls from CDC.Web go through
// an interface like this rather than talking to the database directly.
public sealed class ApiClient(HttpClient httpClient) : IApiClient
{
    public Task<ApiHealthResponse?> GetHealthAsync(CancellationToken cancellationToken = default) =>
        httpClient.GetFromJsonAsync<ApiHealthResponse>("/health", cancellationToken);

    public async Task<IReadOnlyList<ProfileSearchResultDto>> SearchProfilesAsync(
        string? searchText,
        bool displayPublished,
        bool displayDraft,
        bool displayScenarios,
        bool displayMyProfiles,
        SearchForType searchForType,
        CancellationToken cancellationToken = default)
    {
        var url = QueryHelpers.AddQueryString("/api/profile-search/search", new Dictionary<string, string?>
        {
            ["searchText"] = searchText,
            ["displayPublished"] = displayPublished.ToString(),
            ["displayDraft"] = displayDraft.ToString(),
            ["displayScenarios"] = displayScenarios.ToString(),
            ["displayMyProfiles"] = displayMyProfiles.ToString(),
            ["searchForType"] = searchForType.ToString()
        });

        var results = await httpClient.GetFromJsonAsync<IReadOnlyList<ProfileSearchResultDto>>(url, cancellationToken);

        return results ?? [];
    }

    public async Task<bool> CanFilterToMyProfilesAsync(CancellationToken cancellationToken = default)
    {
        var permission = await httpClient.GetFromJsonAsync<MyProfilesFilterPermissionDto>(
            "/api/profile-search/my-profiles-permission", cancellationToken);

        return permission?.CanFilter ?? false;
    }

    public async Task<ProfileAttributesDto?> GetProfileAttributesAsync(Guid profileId, CancellationToken cancellationToken = default)
    {
        var response = await httpClient.GetAsync($"/api/profiles/{profileId}/attributes", cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<ProfileAttributesDto>(cancellationToken);
    }

    public async Task<UpdateProfileTitleResult> UpdateProfileTitleAsync(
        Guid profileId,
        string title,
        byte[] lastUpdated,
        CancellationToken cancellationToken = default)
    {
        var request = new UpdateProfileTitleRequest { Id = profileId, Title = title, LastUpdated = lastUpdated };
        var response = await httpClient.PutAsJsonAsync($"/api/profiles/{profileId}", request, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return new UpdateProfileTitleResult(UpdateProfileTitleOutcome.Success, null);
        }

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
            return new UpdateProfileTitleResult(
                UpdateProfileTitleOutcome.Conflict,
                problem?.Detail ?? "This profile has been edited by another user. Reload the page and try again.");
        }

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            // Validation failures list their errors; a title the database refuses (for example one already in use) gives its reason as the detail.
            var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(cancellationToken);
            var message = problem?.Errors.Count > 0
                ? string.Join(" ", problem.Errors.SelectMany(error => error.Value))
                : problem?.Detail ?? "The profile title could not be saved.";

            return new UpdateProfileTitleResult(UpdateProfileTitleOutcome.ValidationFailed, message);
        }

        // The API reads the user's current role from the database, so it can refuse someone whose sign-in still says they may edit.
        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            return new UpdateProfileTitleResult(UpdateProfileTitleOutcome.Error, "You do not have permission to edit a profile title.");
        }

        return new UpdateProfileTitleResult(UpdateProfileTitleOutcome.Error, "The profile title could not be saved. Please try again.");
    }

    public async Task<CreateNewProfileVersionResult> CreateNewProfileVersionAsync(
        Guid profileVersionId,
        bool isPublished,
        bool isPublic,
        CancellationToken cancellationToken = default)
    {
        var request = new { ProfileVersionId = profileVersionId, IsPublished = isPublished, IsPublic = isPublic };
        var response = await httpClient.PostAsJsonAsync("/api/profiles/versions", request, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            var result = await response.Content.ReadFromJsonAsync<NewProfileVersionResultDto>(cancellationToken);
            return new CreateNewProfileVersionResult(CreateNewProfileVersionOutcome.Success, result?.NewProfileVersionId, null);
        }

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
            return new CreateNewProfileVersionResult(
                CreateNewProfileVersionOutcome.Conflict,
                null,
                problem?.Detail ?? "This profile version is not eligible for a new draft version.");
        }

        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(cancellationToken);
            var message = problem?.Errors.Count > 0
                ? string.Join(" ", problem.Errors.SelectMany(error => error.Value))
                : "The new draft version could not be created.";

            return new CreateNewProfileVersionResult(CreateNewProfileVersionOutcome.ValidationFailed, null, message);
        }

        return new CreateNewProfileVersionResult(
            CreateNewProfileVersionOutcome.Error, null, "The new draft version could not be created. Please try again.");
    }

    public async Task<PublishProfileResult> PublishProfileAsync(
        Guid profileId,
        bool isPublic,
        CancellationToken cancellationToken = default)
    {
        var response = await httpClient.PostAsJsonAsync(
            $"/api/profiles/{profileId}/publish",
            new PublishProfileRequestDto { IsPublic = isPublic },
            cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            var published = await response.Content.ReadFromJsonAsync<PublishProfileResultDto>(cancellationToken);
            return new PublishProfileResult(PublishProfileOutcome.Success, published?.NewProfileVersionId, null);
        }

        // The API refuses to publish a draft that has validation errors and lists them in the response body.
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            var invalid = await response.Content.ReadFromJsonAsync<PublishProfileResultDto>(cancellationToken);
            return new PublishProfileResult(PublishProfileOutcome.InvalidProfile, null, null)
            {
                InvalidReasons = invalid?.InvalidReasons ?? []
            };
        }

        return response.StatusCode switch
        {
            HttpStatusCode.Conflict => new PublishProfileResult(
                PublishProfileOutcome.Conflict,
                null,
                await ReadProblemDetailAsync(response, "This profile cannot be published.", cancellationToken)),
            HttpStatusCode.Forbidden => new PublishProfileResult(
                PublishProfileOutcome.Forbidden,
                null,
                await ReadProblemDetailAsync(response, "You do not have permission to publish this profile.", cancellationToken)),
            HttpStatusCode.NotFound => new PublishProfileResult(
                PublishProfileOutcome.NotFound,
                null,
                await ReadProblemDetailAsync(response, "This profile could not be found. Another user may have already deleted it.", cancellationToken)),
            HttpStatusCode.BadRequest => new PublishProfileResult(
                PublishProfileOutcome.ValidationFailed,
                null,
                await ReadValidationMessageAsync(response, "The profile could not be published.", cancellationToken)),
            _ => new PublishProfileResult(
                PublishProfileOutcome.Error, null, "The profile could not be published. Please try again.")
        };
    }

    // The detail of an RFC 7807 problem response, which carries the legacy message; the fallback is used when the body is not a problem document.
    private static async Task<string> ReadProblemDetailAsync(HttpResponseMessage response, string fallback, CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
            return string.IsNullOrWhiteSpace(problem?.Detail) ? fallback : problem.Detail;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return fallback;
        }
    }

    private static async Task<string> ReadValidationMessageAsync(HttpResponseMessage response, string fallback, CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(cancellationToken);
            return problem?.Errors.Count > 0 ? string.Join(" ", problem.Errors.SelectMany(error => error.Value)) : fallback;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return fallback;
        }
    }

    public async Task<DeleteProfileVersionResult> DeleteProfileVersionAsync(
        Guid profileVersionId,
        CancellationToken cancellationToken = default)
    {
        var response = await httpClient.DeleteAsync($"/api/profiles/versions/{profileVersionId}", cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            var result = await response.Content.ReadFromJsonAsync<DeleteProfileVersionResultDto>(cancellationToken);
            return new DeleteProfileVersionResult(DeleteProfileVersionOutcome.Success, result?.IsProfileDeleted ?? false, null);
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken);
            return new DeleteProfileVersionResult(
                DeleteProfileVersionOutcome.NotFound,
                false,
                problem?.Detail ?? "This profile version could not be found. Another user may have already deleted it.");
        }

        return new DeleteProfileVersionResult(
            DeleteProfileVersionOutcome.Error, false, "The profile version could not be deleted. Please try again.");
    }

    public Task<ManageProfileViewModel?> GetManageProfileAsync(Guid profileId, CancellationToken cancellationToken = default) =>
        GetManageProfileAsync(profileId, null, cancellationToken);

    public async Task<ManageProfileViewModel?> GetManageProfileAsync(Guid profileId, Guid? profileVersionId, CancellationToken cancellationToken = default)
    {
        var url = $"/api/profiles/{Uri.EscapeDataString(profileId.ToString())}/manage";

        if (profileVersionId is { } versionId)
        {
            url += $"?profileVersionId={Uri.EscapeDataString(versionId.ToString())}";
        }

        var response = await httpClient.GetAsync(url, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<ManageProfileViewModel>(cancellationToken);
    }

    public async Task<ResolveExternalUserResult> ResolveExternalUserAsync(
        ResolveExternalUserRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var response = await httpClient.PostAsJsonAsync("/api/users/external/resolve", request, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            var user = await response.Content.ReadFromJsonAsync<ExternalUserDto>(cancellationToken);
            return new ResolveExternalUserResult(ResolveExternalUserOutcome.Success, user);
        }

        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            return new ResolveExternalUserResult(ResolveExternalUserOutcome.NotPermitted, null);
        }

        return new ResolveExternalUserResult(ResolveExternalUserOutcome.Error, null);
    }

    public async Task<ResolveInternalUserResult> ResolveInternalUserAsync(
        ResolveInternalUserRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var response = await httpClient.PostAsJsonAsync("/api/users/internal/resolve", request, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            var user = await response.Content.ReadFromJsonAsync<InternalUserDto>(cancellationToken);
            return new ResolveInternalUserResult(ResolveInternalUserOutcome.Success, user);
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new ResolveInternalUserResult(ResolveInternalUserOutcome.NotPermitted, null);
        }

        return new ResolveInternalUserResult(ResolveInternalUserOutcome.Error, null);
    }

    public async Task<ResolveInternalUserResult> GetInternalUserAsync(Guid ssoUserIdInt, CancellationToken cancellationToken = default) =>
        await ReadInternalUserAsync($"/api/users/internal/{ssoUserIdInt}", cancellationToken);

    public async Task<ResolveInternalUserResult> GetInternalUserByIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await ReadInternalUserAsync($"/api/users/internal/by-id/{userId}", cancellationToken);

    private async Task<ResolveInternalUserResult> ReadInternalUserAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync(path, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return new ResolveInternalUserResult(ResolveInternalUserOutcome.Error, null);
        }

        var user = await response.Content.ReadFromJsonAsync<InternalUserDto>(cancellationToken);

        return user is null
            ? new ResolveInternalUserResult(ResolveInternalUserOutcome.Error, null)
            : new ResolveInternalUserResult(ResolveInternalUserOutcome.Success, user);
    }

    public async Task<UserLookupResult> LookUpUserByEmailAsync(
        UserLookupKind kind,
        string emailAddress,
        CancellationToken cancellationToken = default)
    {
        var path = kind == UserLookupKind.Internal ? "/api/users/internal/lookup" : "/api/users/external/lookup";

        using var response = await httpClient.PostAsJsonAsync(path, new { EmailAddress = emailAddress }, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            var user = await response.Content.ReadFromJsonAsync<UserLookupDto>(cancellationToken);

            return user is null
                ? new UserLookupResult(UserLookupOutcome.Error, null)
                : new UserLookupResult(UserLookupOutcome.Found, user);
        }

        var outcome = response.StatusCode switch
        {
            HttpStatusCode.NotFound => UserLookupOutcome.NotFound,
            HttpStatusCode.Forbidden => UserLookupOutcome.NotPermitted,
            HttpStatusCode.Conflict => UserLookupOutcome.Ambiguous,
            HttpStatusCode.BadRequest => UserLookupOutcome.InvalidEmailAddress,
            _ => UserLookupOutcome.Error
        };

        return new UserLookupResult(outcome, null);
    }

    public async Task<IReadOnlyList<ProfileStatusTypeDto>> GetProfileStatusTypesAsync(CancellationToken cancellationToken = default)
    {
        var statusTypes = await httpClient.GetFromJsonAsync<IReadOnlyList<ProfileStatusTypeDto>>("/api/profiles/status-types", cancellationToken);

        return statusTypes ?? [];
    }

    public async Task<UpdateProfileStatusResult> UpdateProfileStatusAsync(
        Guid profileId,
        Guid profileStatusId,
        CancellationToken cancellationToken = default)
    {
        var response = await httpClient.PutAsJsonAsync(
            $"/api/profiles/{profileId}/status",
            new { ProfileStatusId = profileStatusId },
            cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return new UpdateProfileStatusResult(UpdateProfileStatusOutcome.Success, null);
        }

        return response.StatusCode switch
        {
            HttpStatusCode.NotFound => new UpdateProfileStatusResult(
                UpdateProfileStatusOutcome.NotFound,
                "The selected profile status could not be found."),
            _ => new UpdateProfileStatusResult(
                UpdateProfileStatusOutcome.Error,
                "The profile status could not be saved. Please try again.")
        };
    }

    public async Task<IReadOnlyList<StaticReportListItemDto>> GetCurrentStaticReportsAsync(
        bool isUserManual = false,
        bool publicOnly = true,
        CancellationToken cancellationToken = default)
    {
        var url = QueryHelpers.AddQueryString("/api/static-reports", new Dictionary<string, string?>
        {
            ["isUserManual"] = isUserManual.ToString(),
            ["publicOnly"] = publicOnly.ToString()
        });

        var reports = await httpClient.GetFromJsonAsync<IReadOnlyList<StaticReportListItemDto>>(url, cancellationToken);
        return reports ?? [];
    }

    public async Task<IReadOnlyList<StaticReportListItemDto>> GetStaticReportHistoryAsync(
        Guid staticReportId,
        bool publicOnly = true,
        CancellationToken cancellationToken = default)
    {
        var url = QueryHelpers.AddQueryString(
            $"/api/static-reports/{staticReportId}/history",
            new Dictionary<string, string?> { ["publicOnly"] = publicOnly.ToString() });

        var versions = await httpClient.GetFromJsonAsync<IReadOnlyList<StaticReportListItemDto>>(url, cancellationToken);
        return versions ?? [];
    }

    public async Task<bool> CanUploadStaticReportsAsync(CancellationToken cancellationToken = default)
    {
        var permission = await httpClient.GetFromJsonAsync<StaticReportUploadPermissionDto>(
            "/api/static-reports/upload-permission", cancellationToken);

        return permission?.CanUpload ?? false;
    }

    public async Task<UploadStaticReportResult> UploadStaticReportAsync(
        string title,
        byte[] pdfData,
        bool isUserManual,
        bool isPublic,
        CancellationToken cancellationToken = default)
    {
        var request = new { Title = title, PdfData = pdfData, IsUserManual = isUserManual, IsPublic = isPublic };
        var response = await httpClient.PostAsJsonAsync("/api/static-reports", request, cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return new UploadStaticReportResult(UploadStaticReportOutcome.Success, null);
        }

        // A proxy or WAF in front of CDC.Api can answer with an HTML body, which is not ProblemDetails.
        var problem = response.Content.Headers.ContentType?.MediaType?.EndsWith("json", StringComparison.OrdinalIgnoreCase) == true
            ? await response.Content.ReadFromJsonAsync<ProblemDetails>(cancellationToken)
            : null;

        return response.StatusCode switch
        {
            HttpStatusCode.Forbidden => new UploadStaticReportResult(
                UploadStaticReportOutcome.Forbidden, problem?.Detail ?? "You do not have permission to upload documents."),
            _ => new UploadStaticReportResult(
                UploadStaticReportOutcome.ValidationFailed, problem?.Detail ?? "The document could not be uploaded. Please try again.")
        };
    }

    public async Task<bool> SetStaticReportPublicAccessAsync(Guid staticReportVersionId, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PutAsync($"/api/static-reports/versions/{staticReportVersionId}/public", null, cancellationToken);
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> SetProfileVersionPublicAccessAsync(Guid profileVersionId, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PutAsync($"/api/profiles/versions/{profileVersionId}/public-access", null, cancellationToken);
        return response.IsSuccessStatusCode;
    }

    public async Task<DeleteStaticReportVersionResult> DeleteStaticReportVersionAsync(
        Guid staticReportVersionId,
        CancellationToken cancellationToken = default)
    {
        var response = await httpClient.DeleteAsync($"/api/static-reports/versions/{staticReportVersionId}", cancellationToken);

        if (response.IsSuccessStatusCode)
        {
            return new DeleteStaticReportVersionResult(DeleteStaticReportVersionOutcome.Success, null);
        }

        if (response.StatusCode == HttpStatusCode.Forbidden)
        {
            return new DeleteStaticReportVersionResult(
                DeleteStaticReportVersionOutcome.Forbidden, "You do not have permission to delete this document.");
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new DeleteStaticReportVersionResult(
                DeleteStaticReportVersionOutcome.NotFound, "This document could not be found. Another user may have already deleted it.");
        }

        return new DeleteStaticReportVersionResult(
            DeleteStaticReportVersionOutcome.Error, "The document could not be deleted. Please try again.");
    }
}

public sealed record ApiHealthResponse(string? Status, double UptimeSeconds, DateTime TimestampUtc);

/// <summary>Outcome of <see cref="IApiClient.UpdateProfileTitleAsync"/>.</summary>
public enum UpdateProfileTitleOutcome
{
    Success,
    ValidationFailed,
    Conflict,
    Error
}

/// <summary>Result of attempting to update a profile's title.</summary>
public sealed record UpdateProfileTitleResult(UpdateProfileTitleOutcome Outcome, string? ErrorMessage);
