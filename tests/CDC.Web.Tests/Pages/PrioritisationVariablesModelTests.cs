using CDC.Web.Infrastructure;
using CDC.Web.Models;
using CDC.Web.Pages.CrossProfileAdmin;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging.Abstractions;

namespace CDC.Web.Tests.Pages;

public class PrioritisationVariablesModelTests
{
    private static readonly Guid CategoryId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid CriterionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ValueId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    [Fact]
    public async Task OnPostRunDraftPrioritisation_SetsSuccessMessage()
    {
        var model = CreatePageModel();

        var result = await model.OnPostRunDraftPrioritisation(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Prioritisation of draft profiles was successful", model.SuccessMessage);
    }

    [Fact]
    public async Task OnPostRunDraftPrioritisation_ClearsSpuriousRangeValidationErrors()
    {
        // The "Go" form doesn't submit LowerBound/UpperBound, so Razor Pages model binding
        // raises their [Required] errors on every post to this handler; they must not surface.
        var model = CreatePageModel();
        model.ModelState.AddModelError(nameof(PrioritisationVariablesModel.LowerBound), "Lower bound cannot be blank");
        model.ModelState.AddModelError(nameof(PrioritisationVariablesModel.UpperBound), "Upper bound cannot be blank");

        var result = await model.OnPostRunDraftPrioritisation(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.True(model.ModelState.IsValid);
        Assert.Equal("Prioritisation of draft profiles was successful", model.SuccessMessage);
    }

    [Fact]
    public async Task OnPostUpdate_SavesRangeAndTriggersRecalculation_WhenNoCriterionSelected()
    {
        var model = CreatePageModel();
        model.LowerBound = 15;
        model.UpperBound = 35;

        var result = await model.OnPostUpdate(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.True(model.PublishedProfileScoresRecalculated);
        Assert.Equal("Your changes were successfully saved", model.UpdateResultMessage);
    }

    [Fact]
    public async Task OnPostUpdate_RejectsLowerBoundNotLessThanUpperBound()
    {
        var model = CreatePageModel();
        model.LowerBound = 50;
        model.UpperBound = 50;

        var result = await model.OnPostUpdate(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.False(model.PublishedProfileScoresRecalculated);
        Assert.Null(model.UpdateResultMessage);
        Assert.False(model.ModelState.IsValid);
    }

    [Fact]
    public async Task OnGetAsync_LoadsCategories()
    {
        var model = CreatePageModel();

        await model.OnGetAsync(CancellationToken.None);

        var category = Assert.Single(model.Categories);
        Assert.Equal("Animal welfare", category.Name);
    }

    [Fact]
    public async Task OnGetAsync_LoadsTheCurrentRankingRangeAndRowVersion()
    {
        var fakeService = new FakePrioritisationVariablesApiService(
            CreateCategories(),
            rankingRange: new PrioritisationRankingRangeDto { LowerBound = 20, UpperBound = 80, RowVersion = "AQIDBAUGBwg=" });
        var model = CreatePageModel(fakeService);

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal(20, model.LowerBound);
        Assert.Equal(90, model.UpperBound);
        Assert.Equal("AQIDBAUGBwg=", model.RowVersion);
    }

    [Fact]
    public async Task OnGetAsync_PopulatesCriteria_ForTheSelectedCategory()
    {
        var model = CreatePageModel();
        model.SelectedCategoryId = CategoryId;

        await model.OnGetAsync(CancellationToken.None);

        var criterion = Assert.Single(model.SelectedCategoryCriteria);
        Assert.Equal("C1", criterion.Code);
        Assert.Equal(10, criterion.Weight);
    }

    [Fact]
    public async Task OnGetAsync_LeavesCriteriaEmpty_WhenNoCategorySelected()
    {
        var model = CreatePageModel();

        await model.OnGetAsync(CancellationToken.None);

        Assert.Empty(model.SelectedCategoryCriteria);
    }

    [Fact]
    public async Task OnGetAsync_PrePopulatesCriterionWeightAndValueScores_ForTheSelectedCriterion()
    {
        var model = CreatePageModel();
        model.SelectedCategoryId = CategoryId;
        model.SelectedCriterionId = CriterionId;

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal(CriterionId, model.SelectedCriterion?.Id);
        Assert.Equal(10, model.CriterionWeight);
        var valueScore = Assert.Single(model.CriterionValueScores);
        Assert.Equal(ValueId, valueScore.Id);
        Assert.Equal(5, valueScore.Score);
    }

    [Fact]
    public async Task OnPostUpdate_SavesEveryPendingCriterionChange()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories());
        var model = CreatePageModel(fakeService);
        model.PendingChanges = Pending("Impact <em>renamed</em>", 42, 77);

        var result = await model.OnPostUpdate(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.True(model.ModelState.IsValid);
        Assert.True(model.PublishedProfileScoresRecalculated);
        Assert.Equal("Your changes were successfully saved", model.UpdateResultMessage);
        Assert.Equal(CriterionId, fakeService.LastUpdatedCriterionId);
        Assert.Equal(42, fakeService.LastUpdatedWeight);
        Assert.Equal("Impact <em>renamed</em>", fakeService.LastUpdatedName);
        var savedValueScore = Assert.Single(fakeService.LastUpdatedValueScores!);
        Assert.Equal(ValueId, savedValueScore.ValueId);
        Assert.Equal(77, savedValueScore.Score);
        Assert.Empty(model.PendingCriteria);
        Assert.Equal(string.Empty, model.SerialisedPendingChanges);
    }

    [Fact]
    public async Task OnPostUpdate_SavesOnlyTheRange_WhenNothingIsPending()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories());
        var model = CreatePageModel(fakeService);

        await model.OnPostUpdate(CancellationToken.None);

        Assert.True(model.ModelState.IsValid);
        Assert.Null(fakeService.LastUpdatedCriterionId);
        Assert.Equal(1, fakeService.RecalculationCount);
    }

    [Theory]
    [InlineData("Impact", 0, 5, "C1: Criterion weight must be a positive integer")]
    [InlineData("Impact", 42, 1000, "C1: N/A score must be a positive integer")]
    [InlineData("", 42, 5, "C1: You must enter criterion text")]
    [InlineData("<p><em> </em></p>", 42, 5, "C1: You must enter criterion text")]
    public async Task OnPostUpdate_RejectsInvalidPendingChanges_WithTheLegacyMessages(string name, int weight, int score, string expectedError)
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories());
        var model = CreatePageModel(fakeService);
        model.PendingChanges = Pending(name, weight, score);

        var result = await model.OnPostUpdate(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains(expectedError, model.ModelState["PendingCriteria[0]"]!.Errors.Select(error => error.ErrorMessage));
        Assert.False(model.PublishedProfileScoresRecalculated);
        Assert.Null(fakeService.LastUpdatedCriterionId);
        Assert.Null(fakeService.LastSavedRankingRange);
        Assert.Single(model.PendingCriteria);
    }

    [Fact]
    public async Task OnPostUpdate_RejectsCriterionNameLongerThan255CharactersOfText()
    {
        var model = CreatePageModel();
        model.PendingChanges = Pending(new string('a', 256), 42, 5);

        await model.OnPostUpdate(CancellationToken.None);

        Assert.Contains(
            "C1: The criterion text must be no longer than 255 characters",
            model.ModelState["PendingCriteria[0]"]!.Errors.Select(error => error.ErrorMessage));
    }

    [Fact]
    public async Task OnPostUpdate_StripsParagraphsAndLineBreaksFromTheCriterionName()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories());
        var model = CreatePageModel(fakeService);
        model.PendingChanges = Pending("<p>Impact on <em>herds</em>\n</p>", 42, 5);

        await model.OnPostUpdate(CancellationToken.None);

        Assert.Equal("Impact on <em>herds</em>", fakeService.LastUpdatedName);
    }

    [Fact]
    public async Task OnPostUpdate_RejectsPendingChangesThatCannotBeRead()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories());
        var model = CreatePageModel(fakeService);
        model.PendingChanges = "{not json";

        await model.OnPostUpdate(CancellationToken.None);

        Assert.False(model.ModelState.IsValid);
        Assert.Null(fakeService.LastSavedRankingRange);
    }

    [Fact]
    public async Task OnPostUpdate_KeepsPendingChanges_WhenTheApiFails()
    {
        var fakeService = new FakePrioritisationVariablesApiService(
            CreateCategories(),
            throwOnUpdateCriterion: new HttpRequestException("connection refused"));
        var model = CreatePageModel(fakeService);
        model.PendingChanges = Pending("Impact", 42, 5);

        var result = await model.OnPostUpdate(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.False(model.ModelState.IsValid);
        Assert.False(model.PublishedProfileScoresRecalculated);
        Assert.Null(model.UpdateResultMessage);
        Assert.Single(model.PendingCriteria);
        Assert.NotEmpty(model.SerialisedPendingChanges);
    }

    [Fact]
    public async Task OnPostRunDraftPrioritisation_KeepsPendingChanges()
    {
        var model = CreatePageModel();
        model.PendingChanges = Pending("Impact", 42, 5);

        await model.OnPostRunDraftPrioritisation(CancellationToken.None);

        Assert.Equal(42, Assert.Single(model.PendingCriteria).Weight);
    }

    [Fact]
    public async Task OnGetCriterionPanelAsync_ReturnsNotFound_ForACriterionOutsideTheCategory()
    {
        var model = CreatePageModel();
        model.SelectedCategoryId = CategoryId;
        model.SelectedCriterionId = Guid.NewGuid();

        var result = await model.OnGetCriterionPanelAsync(CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task OnPostUpdate_SavesRangeViaTheApi()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories());
        var model = CreatePageModel(fakeService);
        model.LowerBound = 15;
        model.UpperBound = 35;
        model.RowVersion = "AQIDBAUGBwg=";

        await model.OnPostUpdate(CancellationToken.None);

        Assert.NotNull(fakeService.LastSavedRankingRange);
        Assert.Equal(15, fakeService.LastSavedRankingRange!.LowerBound);
        Assert.Equal(35, fakeService.LastSavedRankingRange!.UpperBound);
        Assert.Equal("AQIDBAUGBwg=", fakeService.LastSavedRankingRange!.RowVersion);
    }

    [Fact]
    public async Task OnPostUpdate_ReportsConflict_WhenAnotherUserSavedFirst()
    {
        var fakeService = new FakePrioritisationVariablesApiService(
            CreateCategories(),
            rankingRange: new PrioritisationRankingRangeDto { LowerBound = 5, UpperBound = 95, RowVersion = "CQoLDA0ODxA=" },
            throwOnUpdateRankingRange: new RankingRangeConflictException(
                "Someone else has updated the prioritisation variables. Reload the page and try again."));
        var model = CreatePageModel(fakeService);
        model.LowerBound = 15;
        model.UpperBound = 35;
        model.RowVersion = "AQIDBAUGBwg=";

        var result = await model.OnPostUpdate(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.False(model.ModelState.IsValid);
        Assert.False(model.PublishedProfileScoresRecalculated);
        Assert.Null(model.UpdateResultMessage);
        Assert.Contains(
            model.ModelState.Values.SelectMany(value => value.Errors),
            error => error.ErrorMessage.Contains("Reload the page", StringComparison.Ordinal));

        // The current stored range is reloaded so the user can review it before retrying.
        Assert.Equal(5, model.LowerBound);
        Assert.Equal(95, model.UpperBound);
        Assert.Equal("CQoLDA0ODxA=", model.RowVersion);
    }

    [Fact]
    public async Task OnPostRunDraftPrioritisation_KeepsTheRankingRangeOnScreen()
    {
        var fakeService = new FakePrioritisationVariablesApiService(
            CreateCategories(),
            rankingRange: new PrioritisationRankingRangeDto { LowerBound = 0, UpperBound = 15, RowVersion = "AQIDBAUGBwg=" });
        var model = CreatePageModel(fakeService);
        model.LowerBound = 5;
        model.UpperBound = 90;

        await model.OnPostRunDraftPrioritisation(CancellationToken.None);

        Assert.Equal(5, model.LowerBound);
        Assert.Equal(90, model.UpperBound);
    }

    [Fact]
    public async Task OnPostRunDraftPrioritisation_CallsTheApi()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories());
        var model = CreatePageModel(fakeService);

        await model.OnPostRunDraftPrioritisation(CancellationToken.None);

        Assert.Equal(1, fakeService.DraftPrioritisationCount);
    }

    [Fact]
    public async Task OnPostRunDraftPrioritisation_ReportsFailure_WhenTheApiFails()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories())
        {
            ThrowOnPrioritiseDraftProfiles = new HttpRequestException("connection refused")
        };
        var model = CreatePageModel(fakeService);

        var result = await model.OnPostRunDraftPrioritisation(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Null(model.SuccessMessage);
        Assert.True(model.ModelState.ContainsKey(PrioritisationVariablesModel.DraftPrioritisationErrorKey));
    }

    [Fact]
    public async Task OnPostUpdate_RecalculatesPublishedProfileScores_AfterSaving()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories());
        var model = CreatePageModel(fakeService);
        model.LowerBound = 15;
        model.UpperBound = 35;

        await model.OnPostUpdate(CancellationToken.None);

        Assert.Equal(1, fakeService.RecalculationCount);
        Assert.True(model.PublishedProfileScoresRecalculated);
    }

    [Fact]
    public async Task OnPostUpdate_DoesNotRecalculate_WhenValidationFails()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories());
        var model = CreatePageModel(fakeService);
        model.LowerBound = 50;
        model.UpperBound = 50;

        await model.OnPostUpdate(CancellationToken.None);

        Assert.Equal(0, fakeService.RecalculationCount);
        Assert.Null(fakeService.LastSavedRankingRange);
    }

    [Fact]
    public async Task OnPostUpdate_ReportsFailure_WhenRecalculationFails()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories())
        {
            ThrowOnRecalculateScores = new HttpRequestException("timeout")
        };
        var model = CreatePageModel(fakeService);
        model.LowerBound = 15;
        model.UpperBound = 35;

        await model.OnPostUpdate(CancellationToken.None);

        Assert.False(model.ModelState.IsValid);
        Assert.False(model.PublishedProfileScoresRecalculated);
        Assert.Null(model.UpdateResultMessage);
    }

    [Fact]
    public async Task OnGetExportScoreDataAsync_ReturnsExcelFile_ForTheSelectedCategory()
    {
        var model = CreatePageModel();
        model.SelectedCategoryId = CategoryId;

        var result = await model.OnGetExportScoreDataAsync(CancellationToken.None);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.ContentType);
        Assert.Equal("Category.xlsx", file.FileDownloadName);
    }

    [Fact]
    public async Task OnGetExportScoreDataAsync_Redirects_WhenNoCategorySelected()
    {
        var model = CreatePageModel();

        var result = await model.OnGetExportScoreDataAsync(CancellationToken.None);

        Assert.IsType<RedirectToPageResult>(result);
    }

    [Fact]
    public async Task OnGetExportScoreDataAsync_ReturnsNotFound_ForAnUnknownCategory()
    {
        var model = CreatePageModel();
        model.SelectedCategoryId = Guid.NewGuid();

        var result = await model.OnGetExportScoreDataAsync(CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task OnGetExportScoreDataAsync_ShowsAnError_WhenTheApiFails()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories())
        {
            ThrowOnExport = new HttpRequestException("connection refused")
        };
        var model = CreatePageModel(fakeService);
        model.SelectedCategoryId = CategoryId;

        var result = await model.OnGetExportScoreDataAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.True(model.ModelState.ContainsKey(PrioritisationVariablesModel.ExportErrorKey));
    }

    [Fact]
    public async Task OnPostUpdate_RejectsPendingChangesForACriterionThatNoLongerExists()
    {
        var model = CreatePageModel();
        model.PendingChanges = System.Text.Json.JsonSerializer.Serialize(new[]
        {
            new { id = Guid.NewGuid(), name = "Impact", weight = 42, valueScores = Array.Empty<object>() }
        });

        await model.OnPostUpdate(CancellationToken.None);

        Assert.Contains(
            "A criterion with pending changes no longer exists",
            model.ModelState["PendingCriteria[0]"]!.Errors.Select(error => error.ErrorMessage));
    }

    [Fact]
    public async Task OnPostUpdate_RejectsPendingChangesForAValueThatNoLongerExists()
    {
        var model = CreatePageModel();
        model.PendingChanges = System.Text.Json.JsonSerializer.Serialize(new[]
        {
            new { id = CriterionId, name = "Impact", weight = 42, valueScores = new[] { new { id = Guid.NewGuid(), score = 5 } } }
        });

        await model.OnPostUpdate(CancellationToken.None);

        Assert.Contains(
            "C1: A value with pending changes no longer exists",
            model.ModelState["PendingCriteria[0]"]!.Errors.Select(error => error.ErrorMessage));
    }

    [Fact]
    public async Task OnGetExportNormalisedScoresAsync_ReturnsExcelFile()
    {
        var model = CreatePageModel();

        var result = await model.OnGetExportNormalisedScoresAsync(CancellationToken.None);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("NormalisedScoreSummary.xlsx", file.FileDownloadName);
    }

    [Fact]
    public async Task OnGetExportNormalisedScoresAsync_ShowsAnError_WhenTheApiFails()
    {
        var fakeService = new FakePrioritisationVariablesApiService(CreateCategories())
        {
            ThrowOnExport = new HttpRequestException("connection refused")
        };
        var model = CreatePageModel(fakeService);

        var result = await model.OnGetExportNormalisedScoresAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.True(model.ModelState.ContainsKey(PrioritisationVariablesModel.ExportErrorKey));
    }

    [Fact]
    public async Task PrintPrioritisationVariables_LoadsTheRequestedCategory()
    {
        var model = new PrintPrioritisationVariablesModel(
            new FakePrioritisationVariablesApiService(CreateCategories()),
            NullLogger<PrintPrioritisationVariablesModel>.Instance)
        {
            CategoryId = CategoryId
        };

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Animal welfare", model.Category?.Name);
    }

    [Fact]
    public async Task PrintPrioritisationVariables_ReturnsNotFound_ForAnUnknownCategory()
    {
        var model = new PrintPrioritisationVariablesModel(
            new FakePrioritisationVariablesApiService(CreateCategories()),
            NullLogger<PrintPrioritisationVariablesModel>.Instance)
        {
            CategoryId = Guid.NewGuid()
        };

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task PrintPrioritisationVariables_ShowsAnError_WhenTheApiFails()
    {
        var model = new PrintPrioritisationVariablesModel(
            new FakePrioritisationVariablesApiService(CreateCategories())
            {
                ThrowOnGetCategories = new HttpRequestException("connection refused")
            },
            NullLogger<PrintPrioritisationVariablesModel>.Instance)
        {
            CategoryId = CategoryId
        };

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Null(model.Category);
        Assert.NotNull(model.ErrorMessage);
    }

    private static string Pending(string name, int weight, int score) =>
        System.Text.Json.JsonSerializer.Serialize(new[]
        {
            new { id = CriterionId, name, weight, valueScores = new[] { new { id = ValueId, score } } }
        });

    private static IReadOnlyList<PrioritisationCategoryDto> CreateCategories() =>
    [
        new PrioritisationCategoryDto
        {
            Id = CategoryId,
            Name = "Animal welfare",
            Criteria =
            [
                new PrioritisationCriterionDto
                {
                    Id = CriterionId,
                    Code = "C1",
                    Name = "Impact",
                    Weight = 10,
                    Values = [new PrioritisationCriterionValueDto { Id = ValueId, Value = "N/A", Score = 5 }]
                }
            ]
        }
    ];

    private static PrioritisationVariablesModel CreatePageModel() =>
        CreatePageModel(new FakePrioritisationVariablesApiService(CreateCategories()));

    private static PrioritisationVariablesModel CreatePageModel(FakePrioritisationVariablesApiService fakeService) =>
        new(fakeService, NullLogger<PrioritisationVariablesModel>.Instance);
}

