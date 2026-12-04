using System.Net;
using System.Text.RegularExpressions;
using CDC.Common.Contracts;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using CDC.Web.Tests.Pages.SurveillanceProfiles;
using CDC.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDC.Web.Tests.Integration;

// The page's tab title is built from the profile title, which is stored as HTML, and the Add and Edit panels sit below the table.
public class MaintainContributorsPanelIntegrationTests
{
    private const string PanelId = "contributor-panel";

    private static readonly Guid ContributorId = Guid.Parse("bbbbbbbb-1111-1111-1111-111111111111");
    private static readonly Guid RoleId = Guid.Parse("cccccccc-1111-1111-1111-111111111111");

    private static WebApplicationFactory<Program> CreateFactory(Guid profileId, string profileTitle)
    {
        var profile = new ManageProfileViewModel { ProfileId = profileId, ProfileTitle = profileTitle };
        var contributors = new PagedResult<ContributorDto>
        {
            Items = [new ContributorDto { Id = ContributorId, UserName = "carrie.batten", FullName = "Carrie Batten", Organisation = "Pirbright Institute", Role = "Technical author" }],
            PageNumber = 1,
            PageSize = 10,
            TotalRecords = 1
        };
        var contributorForEdit = new ContributorEditDto
        {
            Id = ContributorId,
            UserName = "carrie.batten",
            FullName = "Carrie Batten",
            Organisation = "Pirbright Institute",
            RoleId = RoleId,
            IsSsoUser = false,
            SectionPermissionIds = [],
            LastUpdated = [1, 2, 3, 4, 5, 6, 7, 8]
        };
        IReadOnlyList<ProfileUserRoleDto> roles = [new() { Id = RoleId, Name = "Technical author", IsContributor = true }];
        var metadata = new ProfileQuestionnaireMetadataDto { Sections = [] };

        return new CdcWebTestFactory().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IApiClient>();
                services.AddSingleton<IApiClient>(new CDC.Web.Tests.Features.Landing.FakeApiClient(manageProfile: profile));
                services.RemoveAll<IProfileContributorsApiService>();
                services.AddSingleton<IProfileContributorsApiService>(
                    new FakeProfileContributorsApiService(contributors, contributorForEdit: contributorForEdit, profileUserRoles: roles));
                services.RemoveAll<IProfileSectionsApiService>();
                services.AddSingleton<IProfileSectionsApiService>(new FakeProfileSectionsApiService(metadata));
            }));
    }

    private static string PageTitle(string html)
    {
        var match = Regex.Match(html, "<title>(.*?)</title>", RegexOptions.Singleline, TimeSpan.FromSeconds(5));

        Assert.True(match.Success, "The page has no <title>.");

        return WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
    }

    [Fact]
    public async Task Title_ShowsTheProfileTitleAsPlainText_NotItsHtml()
    {
        var profileId = Guid.NewGuid();
        using var factory = CreateFactory(profileId, "<p><em>Aujeszky's</em>&nbsp;Disease</p>");
        var client = await factory.SignedInClientAsync();

        var body = await client.GetStringAsync($"/SurveillanceProfiles/MaintainContributors/{profileId}");
        var title = PageTitle(body);

        Assert.StartsWith("Maintain contributors for Aujeszky's\u00A0Disease", title, StringComparison.Ordinal);
        Assert.DoesNotContain('<', title);
        Assert.DoesNotContain("&nbsp;", title, StringComparison.Ordinal);
    }

    private static string FormTag(string html, string handler)
    {
        var tags = Regex.Matches(html, "<form[^>]*>", RegexOptions.None, TimeSpan.FromSeconds(5))
            .Select(match => WebUtility.HtmlDecode(match.Value))
            .Where(tag => tag.Contains($"handler={handler}", StringComparison.Ordinal))
            .ToList();

        return Assert.Single(tags);
    }

    [Fact]
    public async Task AddAndEditLinks_NameThePanel_SoThePageScrollsToIt()
    {
        var profileId = Guid.NewGuid();
        using var factory = CreateFactory(profileId, "<p>Aujeszky's Disease</p>");
        var client = await factory.SignedInClientAsync();

        var body = WebUtility.HtmlDecode(await client.GetStringAsync($"/SurveillanceProfiles/MaintainContributors/{profileId}"));

        Assert.Matches($"""(?i)<a class="govuk-button" href="[^"]*AddContributor=true[^"]*#{PanelId}">Add</a>""", body);
        Assert.Matches($"""(?i)<a class="govuk-link" href="[^"]*EditContributorId={ContributorId}[^"]*#{PanelId}">""", body);
    }

    [Fact]
    public async Task AddPanel_IsMarkedForFocus_AndItsForm_PostsBackToIt()
    {
        var profileId = Guid.NewGuid();
        using var factory = CreateFactory(profileId, "<p>Aujeszky's Disease</p>");
        var client = await factory.SignedInClientAsync();

        var body = await client.GetStringAsync($"/SurveillanceProfiles/MaintainContributors/{profileId}?AddContributor=true");
        var form = FormTag(body, "LookupUser");

        Assert.Contains($"id=\"{PanelId}\"", form, StringComparison.Ordinal);
        Assert.Contains("data-app-focus-panel", form, StringComparison.Ordinal);
        Assert.Contains($"#{PanelId}\"", form, StringComparison.Ordinal);
        Assert.Contains("Add profile contributor", body);
    }

    [Fact]
    public async Task EditPanel_IsMarkedForFocus_AndItsForm_PostsBackToIt()
    {
        var profileId = Guid.NewGuid();
        using var factory = CreateFactory(profileId, "<p>Aujeszky's Disease</p>");
        var client = await factory.SignedInClientAsync();

        var body = await client.GetStringAsync($"/SurveillanceProfiles/MaintainContributors/{profileId}?EditContributorId={ContributorId}");
        var form = FormTag(body, "SaveContributor");

        Assert.Contains($"id=\"{PanelId}\"", form, StringComparison.Ordinal);
        Assert.Contains("data-app-focus-panel", form, StringComparison.Ordinal);
        Assert.Contains($"#{PanelId}\"", form, StringComparison.Ordinal);
        Assert.Contains("Edit profile contributor", body);
    }
}
