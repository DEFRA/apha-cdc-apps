using System.Net;
using System.Text.RegularExpressions;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using CDC.Web.Tests.Pages;
using CDC.Web.Tests.TestSupport;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDC.Web.Tests.Integration;

// The default WebApplicationFactory<Program> has no live CDC.Api, so the category dropdown and
// criterion edit panel only ever render their empty/unselected paths. This swaps in a fake
// IPrioritisationVariablesApiService with real categories/criteria/values so the category's
// criteria grid and the selected criterion's value-score table actually render.
public class PrioritisationVariablesIntegrationTests
{
    private static readonly Guid CategoryId = Guid.Parse("6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f");
    private static readonly Guid CriterionId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ValueId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static readonly IReadOnlyList<PrioritisationCategoryDto> Categories =
    [
        new PrioritisationCategoryDto
        {
            Id = CategoryId,
            Name = "Disease impact",
            Criteria =
            [
                new PrioritisationCriterionDto
                {
                    Id = CriterionId,
                    Code = "DI1",
                    Name = "Herd prevalence",
                    Weight = 42,
                    Values =
                    [
                        new PrioritisationCriterionValueDto { Id = ValueId, Value = "Low", Score = 10 }
                    ]
                }
            ]
        }
    ];

    [Fact]
    public async Task Get_RendersSelectedCategoryCriteriaAndCriterionValueScores()
    {
        using var factory = CreateFactory(new FakePrioritisationVariablesApiService(Categories));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync(
            $"/CrossProfileAdmin/PrioritisationVariables?SelectedCategoryId={CategoryId}&SelectedCriterionId={CriterionId}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("DI1 - <span data-criterion-name>Herd prevalence</span>", body);
        Assert.Contains("Low", body);
        Assert.Contains(">OK</button>", body);
        Assert.Contains(">Cancel</button>", body);
    }

    [Fact]
    public async Task Get_RendersUpdateConfirmationAndCategoryActions_WhenACategoryIsSelected()
    {
        using var factory = CreateFactory(new FakePrioritisationVariablesApiService(Categories));
        var client = await factory.SignedInClientAsync();

        var body = await client.GetStringAsync($"/CrossProfileAdmin/PrioritisationVariables?SelectedCategoryId={CategoryId}");

        Assert.Contains("Are you sure you want to update the global prioritisation variables?", body);
        Assert.Contains("data-confirm-target=\"#confirm-update-dialog\"", body);
        Assert.Contains($"/CrossProfileAdmin/PrintPrioritisationVariables?categoryId={CategoryId}", body);
        Assert.Contains("Export score data", body);
        Assert.Contains("Export normalised scores (all categories)", body);
    }

    [Fact]
    public async Task Get_DisablesCategoryActions_WhenNoCategoryIsSelected()
    {
        using var factory = CreateFactory(new FakePrioritisationVariablesApiService(Categories));
        var client = await factory.SignedInClientAsync();

        var body = await client.GetStringAsync("/CrossProfileAdmin/PrioritisationVariables");

        Assert.Contains("disabled aria-disabled=\"true\">Print category variables</button>", body);
        Assert.Contains("disabled aria-disabled=\"true\">Export score data</button>", body);
        Assert.DoesNotContain("PrintPrioritisationVariables?categoryId=", body);
        Assert.Contains("Export normalised scores (all categories)", body);
    }

    [Fact]
    public async Task GetCategorySection_ReturnsOnlyTheCategoryActionsAndCriteria()
    {
        using var factory = CreateFactory(new FakePrioritisationVariablesApiService(Categories));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync(
            $"/CrossProfileAdmin/PrioritisationVariables?handler=CategorySection&SelectedCategoryId={CategoryId}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("<html", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("data-fragment=\"category-actions\"", body);
        Assert.Contains($"PrintPrioritisationVariables?categoryId={CategoryId}", body);
        Assert.Contains("DI1 - <span data-criterion-name>Herd prevalence</span>", body);
    }

    [Fact]
    public async Task GetCriterionPanel_ReturnsOnlyThePanelWithTheEditableName()
    {
        using var factory = CreateFactory(new FakePrioritisationVariablesApiService(Categories));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync(
            $"/CrossProfileAdmin/PrioritisationVariables?handler=CriterionPanel&SelectedCategoryId={CategoryId}&SelectedCriterionId={CriterionId}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("<html", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("id=\"criterion-name\"", body);
        Assert.Contains("value=\"Herd prevalence\"", body);
        Assert.Contains("Low", body);
    }

    [Fact]
    public async Task GetPrintPage_RendersTheCategoryCriteriaAndScores()
    {
        using var factory = CreateFactory(new FakePrioritisationVariablesApiService(Categories));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync($"/CrossProfileAdmin/PrintPrioritisationVariables?categoryId={CategoryId}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Disease impact", body);
        Assert.Contains("DI1 - Herd prevalence", body);
        Assert.Contains("Low", body);
    }

    // The inputs render the values the user posted in preference to the page model's, so a token or range the handler has refreshed only
    // reaches the page if the handler also clears what was posted. Without it a second save from the same page, or a retry after a
    // conflict, sent the old token and was refused as "Someone else has updated the prioritisation variables".
    [Fact]
    public async Task PostUpdate_RendersTheNewRowVersion_SoASecondSaveFromTheSamePageIsNotRefused()
    {
        var fakeService = new FakePrioritisationVariablesApiService(Categories);
        using var factory = CreateFactory(fakeService);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync(PagePath);
        Assert.Equal("AQIDBAUGBwg=", InputValue(page, "RowVersion"));

        var response = await PostUpdateAsync(client, page, rowVersion: "AQIDBAUGBwg=", lowerBound: "10", upperBound: "50");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Your changes were successfully saved", body);
        Assert.Equal("CQoLDA0ODxA=", InputValue(body, "RowVersion"));

        // The second save, from the page the first one returned.
        var second = await PostUpdateAsync(client, body, rowVersion: InputValue(body, "RowVersion")!, lowerBound: "10", upperBound: "50");

        Assert.Equal("CQoLDA0ODxA=", fakeService.LastSavedRankingRange!.RowVersion);
        Assert.Contains("Your changes were successfully saved", await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PostUpdate_AfterAConflict_RendersTheStoredRangeAndItsRowVersion_SoTheUserCanReviewThenRetry()
    {
        var fakeService = new FakePrioritisationVariablesApiService(
            Categories,
            rankingRange: new PrioritisationRankingRangeDto { LowerBound = 5, UpperBound = 95, RowVersion = "CQoLDA0ODxA=" },
            throwOnUpdateRankingRange: new RankingRangeConflictException(
                "Someone else has updated the prioritisation variables. Reload the page and try again."));
        using var factory = CreateFactory(fakeService);
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync(PagePath);
        var response = await PostUpdateAsync(client, page, rowVersion: "AQIDBAUGBwg=", lowerBound: "15", upperBound: "35");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Someone else has updated the prioritisation variables", body);
        Assert.Equal("CQoLDA0ODxA=", InputValue(body, "RowVersion"));
        Assert.Equal("5", InputValue(body, "LowerBound"));
        Assert.Equal("95", InputValue(body, "UpperBound"));
    }

    private const string PagePath = "/CrossProfileAdmin/PrioritisationVariables";

    private static Task<HttpResponseMessage> PostUpdateAsync(HttpClient client, string page, string rowVersion, string lowerBound, string upperBound) =>
        client.PostAsync(
            $"{PagePath}?handler=Update",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = AntiforgeryToken(page),
                ["RowVersion"] = rowVersion,
                ["LowerBound"] = lowerBound,
                ["UpperBound"] = upperBound,
                ["PendingChanges"] = string.Empty
            }));

    private static string AntiforgeryToken(string html)
    {
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(5));

        Assert.True(match.Success, "No antiforgery token found on the page.");

        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    // The value the page would send for the named input, as the browser reads it.
    private static string? InputValue(string html, string name)
    {
        var tag = Regex.Match(html, $"<input[^>]*name=\"{name}\"[^>]*>", RegexOptions.None, TimeSpan.FromSeconds(5));
        var value = Regex.Match(tag.Value, "value=\"([^\"]*)\"", RegexOptions.None, TimeSpan.FromSeconds(5));

        return value.Success ? WebUtility.HtmlDecode(value.Groups[1].Value) : null;
    }

    private static WebApplicationFactory<Program> CreateFactory(IPrioritisationVariablesApiService fakeService) =>
        new CdcWebTestFactory().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IPrioritisationVariablesApiService>();
                services.AddSingleton(fakeService);
            }));
}
