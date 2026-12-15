using System.Security.Claims;
using CDC.Web.Models;
using CDC.Web.Pages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;

namespace CDC.Web.Tests.Pages;

public class EditSpeciesModelTests
{
    private static readonly Guid SpeciesId = Guid.NewGuid();
    private static readonly Guid MovementsSectionId = Guid.NewGuid();
    private static readonly Guid QuestionId = Guid.NewGuid();

    private static readonly string[] ExpectedMandatoryMessages =
    [
        "Select trade routes for question 2.3",
        "Select importance of export trade for question 2.3",
        "Select is it easy? for question 2.3",
        "Enter comments for question 2.3",
        "Enter notes for question 2.3"
    ];

    private sealed class StubAuthorizationService(bool succeed) : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, IEnumerable<IAuthorizationRequirement> requirements) =>
            Task.FromResult(succeed ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object? resource, string policyName) =>
            Task.FromResult(succeed ? AuthorizationResult.Success() : AuthorizationResult.Failed());
    }

    private static EditSpeciesModel CreatePageModel(
        SpeciesAnswerDataDto? speciesAnswerData = null,
        Exception? throwOnGetSpeciesAnswerData = null,
        SpeciesMetadataDto? speciesMetadata = null,
        string? section = null,
        IReadOnlyDictionary<Guid, IReadOnlyList<ReferenceValueDto>>? referenceValuesByTable = null,
        UpdateSpeciesAnswerDataResult? updateAnswerDataResult = null,
        FakeSpeciesApiService? speciesApiService = null,
        IDictionary<string, StringValues>? formValues = null,
        bool canManage = true)
    {
        var modelMetadataProvider = new EmptyModelMetadataProvider();
        var httpContext = new DefaultHttpContext();
        if (formValues is not null)
        {
            httpContext.Request.Form = new FormCollection(new Dictionary<string, StringValues>(formValues));
        }

        var pageModel = new EditSpeciesModel(
            speciesApiService ?? new FakeSpeciesApiService(
                speciesAnswerData: speciesAnswerData,
                throwOnGetSpeciesAnswerData: throwOnGetSpeciesAnswerData,
                speciesMetadata: speciesMetadata,
                referenceValuesByTable: referenceValuesByTable,
                updateAnswerDataResult: updateAnswerDataResult),
            new StubAuthorizationService(canManage),
            new AlwaysEnabledLogger<EditSpeciesModel>())
        {
            SpeciesId = SpeciesId,
            Section = section,
            PageContext = new PageContext
            {
                HttpContext = httpContext,
                ViewData = new ViewDataDictionary(modelMetadataProvider, new ModelStateDictionary())
            },
            MetadataProvider = modelMetadataProvider
        };

        return pageModel;
    }

    private static SpeciesAnswerDataDto AnswerData(IReadOnlyList<SpeciesSectionDto>? sections = null) => new()
    {
        SpeciesId = SpeciesId,
        SpeciesName = "Ruminants",
        LastUpdated = [1, 2, 3],
        Sections = sections ?? []
    };

    private static SpeciesMetadataDto MetadataWithMovementsSection() => new()
    {
        Sections =
        [
            new SpeciesSectionMetadataDto
            {
                Id = MovementsSectionId,
                Name = "Movements",
                ShortName = "Move",
                SectionNumber = 2,
                Questions =
                [
                    new SpeciesQuestionMetadataDto
                    {
                        Id = QuestionId,
                        SectionId = MovementsSectionId,
                        Name = "How easy is it to investigate the movement of a specific animal?",
                        ShortName = "Movement investigation",
                        QuestionNumber = 1,
                        Fields =
                        [
                            new SpeciesFieldMetadataDto
                            {
                                Id = Guid.NewGuid(),
                                QuestionId = QuestionId,
                                Name = "Is it easy?",
                                FieldNumber = 1,
                                DataTypeName = "Boolean"
                            }
                        ]
                    }
                ]
            }
        ]
    };

    private static SpeciesMetadataDto MetadataWithSupportingComments() => new()
    {
        Sections =
        [
            new SpeciesSectionMetadataDto
            {
                Id = MovementsSectionId,
                Name = "Movements",
                ShortName = "Move",
                SectionNumber = 2,
                Questions =
                [
                    new SpeciesQuestionMetadataDto
                    {
                        Id = QuestionId,
                        SectionId = MovementsSectionId,
                        Name = "Are there records of the movements?",
                        ShortName = "Records",
                        QuestionNumber = 2,
                        Fields =
                        [
                            new SpeciesFieldMetadataDto
                            {
                                Id = Guid.NewGuid(),
                                QuestionId = QuestionId,
                                Name = "Supporting comments",
                                FieldNumber = 1,
                                DataTypeName = "Long Text"
                            }
                        ]
                    }
                ]
            }
        ]
    };

    [Fact]
    public async Task OnPostSaveAsync_ReturnsForbid_AndDoesNotSave_WhenTheUserCannotManageSpeciesData()
    {
        var api = new FakeSpeciesApiService(speciesMetadata: MetadataWithMovementsSection());
        var pageModel = CreatePageModel(canManage: false, speciesApiService: api, section: "movements");
        pageModel.LastUpdatedBase64 = Convert.ToBase64String([1, 2, 3]);

        var result = await pageModel.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task OnGetAsync_ReturnsNotFound_WhenTheSpeciesDoesNotExist()
    {
        var pageModel = CreatePageModel(speciesAnswerData: null);

        var result = await pageModel.OnGetAsync(CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
        Assert.Null(pageModel.SpeciesName);
    }

    [Fact]
    public async Task OnGetAsync_ReturnsPageWithHasError_WhenLoadingTheSpeciesFails()
    {
        var pageModel = CreatePageModel(throwOnGetSpeciesAnswerData: new HttpRequestException("connection refused"));

        var result = await pageModel.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.True(pageModel.HasError);
        Assert.Null(pageModel.SpeciesName);
    }

    [Fact]
    public async Task OnGetAsync_PopulatesSpeciesName_WhenTheSpeciesExists()
    {
        var pageModel = CreatePageModel(AnswerData(), speciesMetadata: new SpeciesMetadataDto());

        var result = await pageModel.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Ruminants", pageModel.SpeciesName);
        Assert.False(pageModel.HasError);
    }

    [Fact]
    public async Task OnGetAsync_DefaultsToTheFirstSection_WhenNoSectionIsRequested()
    {
        var pageModel = CreatePageModel(AnswerData(), speciesMetadata: new SpeciesMetadataDto());

        await pageModel.OnGetAsync(CancellationToken.None);

        Assert.Equal(EditSpeciesSectionCatalog.Sections[0].Key, pageModel.CurrentSection.Key);
        Assert.Null(pageModel.PreviousSection);
        Assert.Equal(EditSpeciesSectionCatalog.Sections[1].Key, pageModel.NextSection!.Key);
    }

    [Fact]
    public async Task OnGetAsync_SelectsTheRequestedSection_AndComputesItsNeighbours()
    {
        var pageModel = CreatePageModel(AnswerData(), speciesMetadata: new SpeciesMetadataDto(), section: "movements");

        await pageModel.OnGetAsync(CancellationToken.None);

        Assert.Equal("movements", pageModel.CurrentSection.Key);
        Assert.Equal(EditSpeciesSectionCatalog.Sections[0].Key, pageModel.PreviousSection!.Key);
        Assert.Equal(EditSpeciesSectionCatalog.Sections[2].Key, pageModel.NextSection!.Key);
    }

    [Fact]
    public async Task OnGetAsync_FallsBackToTheFirstSection_WhenAnUnknownSectionIsRequested()
    {
        var pageModel = CreatePageModel(AnswerData(), speciesMetadata: new SpeciesMetadataDto(), section: "not-a-real-section");

        await pageModel.OnGetAsync(CancellationToken.None);

        Assert.Equal(EditSpeciesSectionCatalog.Sections[0].Key, pageModel.CurrentSection.Key);
    }

    [Fact]
    public async Task OnGetAsync_IsEmpty_WhenNoMetadataSectionMatchesTheCurrentSection()
    {
        var pageModel = CreatePageModel(AnswerData(), speciesMetadata: new SpeciesMetadataDto(), section: "movements");

        await pageModel.OnGetAsync(CancellationToken.None);

        Assert.Empty(pageModel.Questions);
    }

    [Fact]
    public async Task OnGetAsync_LoadsRealQuestions_ForTheMatchedSection()
    {
        var pageModel = CreatePageModel(AnswerData(), speciesMetadata: MetadataWithMovementsSection(), section: "movements");

        await pageModel.OnGetAsync(CancellationToken.None);

        var question = Assert.Single(pageModel.Questions);
        Assert.Equal("2.1", question.Number);
        Assert.Equal("How easy is it to investigate the movement of a specific animal?", question.Text);
        var field = Assert.Single(question.Fields);
        Assert.Equal("Is it easy?", field.Label);
        Assert.Equal("Not answered", field.ValueDisplay);
    }

    [Fact]
    public async Task OnGetAsync_FormatsRecordedAnswers_ForTheMatchedQuestionFields()
    {
        var answerData = AnswerData(
        [
            new SpeciesSectionDto
            {
                SectionId = MovementsSectionId,
                FieldValues =
                [
                    new SpeciesFieldValueDto { QuestionId = QuestionId, FieldNumber = 1, BooleanValue = true }
                ]
            }
        ]);
        var pageModel = CreatePageModel(answerData, speciesMetadata: MetadataWithMovementsSection(), section: "movements");

        await pageModel.OnGetAsync(CancellationToken.None);

        var field = Assert.Single(Assert.Single(pageModel.Questions).Fields);
        Assert.Equal("Yes", field.ValueDisplay);
    }

    [Fact]
    public async Task OnGetAsync_ShowsALongTextField_AsSanitisedHtml()
    {
        var answerData = AnswerData(
        [
            new SpeciesSectionDto
            {
                SectionId = MovementsSectionId,
                FieldValues =
                [
                    new SpeciesFieldValueDto { QuestionId = QuestionId, FieldNumber = 1, TextValue = "<p>Exports <em>rose</em></p><script>alert(1)</script>" }
                ]
            }
        ]);
        var pageModel = CreatePageModel(answerData, speciesMetadata: MetadataWithSupportingComments(), section: "movements");

        await pageModel.OnGetAsync(CancellationToken.None);

        var field = Assert.Single(Assert.Single(pageModel.Questions).Fields);
        Assert.Equal("Supporting comments", field.Label);
        Assert.True(field.IsHtml);
        Assert.Equal("<p>Exports <em>rose</em></p>", field.ValueDisplay);
        Assert.Empty(field.Options);
    }

    [Fact]
    public async Task OnGetAsync_ShowsAnEmptyBox_ForALongTextFieldWithNoAnswer()
    {
        var pageModel = CreatePageModel(AnswerData(), speciesMetadata: MetadataWithSupportingComments(), section: "movements");

        await pageModel.OnGetAsync(CancellationToken.None);

        var field = Assert.Single(Assert.Single(pageModel.Questions).Fields);
        Assert.True(field.IsHtml);
        Assert.Equal(string.Empty, field.ValueDisplay);
    }

    [Fact]
    public async Task OnGetAsync_RendersListFieldAsCheckboxOptions_FromItsReferenceTable()
    {
        var referenceTableId = Guid.NewGuid();
        var fieldId = Guid.NewGuid();
        var optionAId = Guid.NewGuid();
        var optionBId = Guid.NewGuid();
        var metadata = new SpeciesMetadataDto
        {
            Sections =
            [
                new SpeciesSectionMetadataDto
                {
                    Id = MovementsSectionId,
                    Name = "Movements",
                    SectionNumber = 2,
                    Questions =
                    [
                        new SpeciesQuestionMetadataDto
                        {
                            Id = QuestionId,
                            SectionId = MovementsSectionId,
                            Name = "Tick all that apply",
                            QuestionNumber = 2,
                            Fields =
                            [
                                new SpeciesFieldMetadataDto
                                {
                                    Id = fieldId,
                                    QuestionId = QuestionId,
                                    Name = "Tick all that apply",
                                    FieldNumber = 1,
                                    DataTypeName = "List",
                                    ReferenceTableId = referenceTableId
                                }
                            ]
                        }
                    ]
                }
            ]
        };
        var answerData = AnswerData(
        [
            new SpeciesSectionDto
            {
                SectionId = MovementsSectionId,
                FieldValues = [new SpeciesFieldValueDto { QuestionId = QuestionId, FieldNumber = 1, ListValue = optionBId }]
            }
        ]);
        var referenceValuesByTable = new Dictionary<Guid, IReadOnlyList<ReferenceValueDto>>
        {
            [referenceTableId] =
            [
                new ReferenceValueDto { Id = optionAId, Value = "Market records" },
                new ReferenceValueDto { Id = optionBId, Value = "Show records" }
            ]
        };
        var pageModel = CreatePageModel(
            answerData,
            speciesMetadata: metadata,
            section: "movements",
            referenceValuesByTable: referenceValuesByTable);

        await pageModel.OnGetAsync(CancellationToken.None);

        var field = Assert.Single(Assert.Single(pageModel.Questions).Fields);
        Assert.Null(field.ValueDisplay);
        Assert.Equal(2, field.Options.Count);
        Assert.False(field.Options[0].IsChecked);
        Assert.Equal("Market records", field.Options[0].Text);
        Assert.True(field.Options[1].IsChecked);
        Assert.Equal("Show records", field.Options[1].Text);
    }

    [Fact]
    public async Task OnPostSaveAsync_ReturnsPageWithError_WhenTheLastUpdatedTokenIsNotValidBase64()
    {
        var pageModel = CreatePageModel(AnswerData(), speciesMetadata: new SpeciesMetadataDto());
        pageModel.LastUpdatedBase64 = "not valid base64 !!";

        var result = await pageModel.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("The species data could not be saved. Reload and try again.", pageModel.SaveErrorMessage);
    }

    [Fact]
    public async Task OnPostSaveAsync_ReturnsPage_WhenNoMetadataSectionMatchesTheCurrentSection()
    {
        var fake = new FakeSpeciesApiService(speciesAnswerData: AnswerData(), speciesMetadata: new SpeciesMetadataDto());
        var pageModel = CreatePageModel(speciesApiService: fake, section: "movements");
        pageModel.LastUpdatedBase64 = Convert.ToBase64String([1, 2, 3]);

        var result = await pageModel.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Null(fake.LastUpdateAnswerDataRequest);
    }

    [Fact]
    public async Task OnPostSaveAsync_SavesEveryFieldKind_AndRedirectsOnSuccess()
    {
        var multiValueFieldId = Guid.NewGuid();
        var listFieldId = Guid.NewGuid();
        var booleanFieldId = Guid.NewGuid();
        var textFieldId = Guid.NewGuid();
        var referenceTableId = Guid.NewGuid();
        var selectedOptionId = Guid.NewGuid();
        var metadata = new SpeciesMetadataDto
        {
            Sections =
            [
                new SpeciesSectionMetadataDto
                {
                    Id = MovementsSectionId,
                    Name = "Movements",
                    SectionNumber = 2,
                    Questions =
                    [
                        new SpeciesQuestionMetadataDto
                        {
                            Id = QuestionId,
                            SectionId = MovementsSectionId,
                            Name = "Movements",
                            QuestionNumber = 1,
                            Fields =
                            [
                                new SpeciesFieldMetadataDto { Id = multiValueFieldId, QuestionId = QuestionId, Name = "Multi", FieldNumber = 1, DataTypeName = "MultiValueList", ReferenceTableId = referenceTableId },
                                new SpeciesFieldMetadataDto { Id = listFieldId, QuestionId = QuestionId, Name = "List", FieldNumber = 2, DataTypeName = "List" },
                                new SpeciesFieldMetadataDto { Id = booleanFieldId, QuestionId = QuestionId, Name = "Boolean", FieldNumber = 3, DataTypeName = "Boolean" },
                                new SpeciesFieldMetadataDto { Id = textFieldId, QuestionId = QuestionId, Name = "Text", FieldNumber = 4, DataTypeName = "Text" }
                            ]
                        }
                    ]
                }
            ]
        };
        var fake = new FakeSpeciesApiService(
            speciesAnswerData: AnswerData(),
            speciesMetadata: metadata,
            updateAnswerDataResult: new UpdateSpeciesAnswerDataResult { Outcome = SpeciesUpdateOutcome.Success });
        var formValues = new Dictionary<string, StringValues>
        {
            [$"field_{multiValueFieldId}"] = new([selectedOptionId.ToString()]),
            [$"field_{listFieldId}"] = string.Empty,
            [$"field_{booleanFieldId}"] = "true",
            [$"field_{textFieldId}"] = "Endemic in GB"
        };
        var pageModel = CreatePageModel(speciesApiService: fake, section: "movements", formValues: formValues);
        pageModel.LastUpdatedBase64 = Convert.ToBase64String([1, 2, 3]);

        var result = await pageModel.OnPostSaveAsync(CancellationToken.None);

        var redirect = Assert.IsType<RedirectToPageResult>(result);
        Assert.True((bool)redirect.RouteValues!["saved"]!);
        Assert.NotNull(fake.LastUpdateAnswerDataRequest);
        var changes = fake.LastUpdateAnswerDataRequest!.Changes;
        Assert.Equal(4, changes.Count);
        Assert.Equal(SpeciesFieldValueKind.MultiValue, changes[0].Kind);
        Assert.Equal(selectedOptionId, Assert.Single(changes[0].MultiValues));
        Assert.Equal(SpeciesFieldValueKind.None, changes[1].Kind);
        Assert.Equal(SpeciesFieldValueKind.Boolean, changes[2].Kind);
        Assert.True(changes[2].BooleanValue);
        Assert.Equal(SpeciesFieldValueKind.Text, changes[3].Kind);
        Assert.Equal("Endemic in GB", changes[3].TextValue);
    }

    [Fact]
    public async Task OnPostSaveAsync_ReturnsPageWithError_WhenTheSaveFails()
    {
        var fieldId = Guid.NewGuid();
        var metadata = new SpeciesMetadataDto
        {
            Sections =
            [
                new SpeciesSectionMetadataDto
                {
                    Id = MovementsSectionId,
                    Name = "Movements",
                    SectionNumber = 2,
                    Questions =
                    [
                        new SpeciesQuestionMetadataDto
                        {
                            Id = QuestionId,
                            SectionId = MovementsSectionId,
                            Name = "Movements",
                            QuestionNumber = 1,
                            Fields = [new SpeciesFieldMetadataDto { Id = fieldId, QuestionId = QuestionId, Name = "Text", FieldNumber = 1, DataTypeName = "Text" }]
                        }
                    ]
                }
            ]
        };
        var fake = new FakeSpeciesApiService(
            speciesAnswerData: AnswerData(),
            speciesMetadata: metadata,
            updateAnswerDataResult: new UpdateSpeciesAnswerDataResult
            {
                Outcome = SpeciesUpdateOutcome.Conflict,
                ErrorMessage = "Another user has changed this species since it was opened. Reload and try again."
            });
        var formValues = new Dictionary<string, StringValues> { [$"field_{fieldId}"] = "Some text" };
        var pageModel = CreatePageModel(speciesApiService: fake, section: "movements", formValues: formValues);
        pageModel.LastUpdatedBase64 = Convert.ToBase64String([1, 2, 3]);

        var result = await pageModel.OnPostSaveAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Another user has changed this species since it was opened. Reload and try again.", pageModel.SaveErrorMessage);
    }

    private static SpeciesFieldMetadataDto QuestionField(string name, string dataType, bool mandatory, Guid? referenceTableId = null) => new()
    {
        Id = Guid.NewGuid(),
        QuestionId = QuestionId,
        Name = name,
        FieldNumber = 1,
        DataTypeName = dataType,
        IsMandatory = mandatory,
        ReferenceTableId = referenceTableId ?? Guid.Empty
    };

    private static SpeciesMetadataDto MetadataWithFields(params SpeciesFieldMetadataDto[] fields) => new()
    {
        Sections =
        [
            new SpeciesSectionMetadataDto
            {
                Id = MovementsSectionId,
                Name = "Movements",
                SectionNumber = 2,
                Questions =
                [
                    new SpeciesQuestionMetadataDto
                    {
                        Id = QuestionId,
                        SectionId = MovementsSectionId,
                        Name = "Movements",
                        QuestionNumber = 3,
                        Fields = fields
                    }
                ]
            }
        ]
    };

    private static async Task<(EditSpeciesModel PageModel, FakeSpeciesApiService Api, IActionResult Result)> PostSaveAsync(
        SpeciesMetadataDto metadata,
        Dictionary<string, StringValues> formValues,
        IReadOnlyDictionary<Guid, IReadOnlyList<ReferenceValueDto>>? referenceValuesByTable = null)
    {
        var api = new FakeSpeciesApiService(
            speciesAnswerData: AnswerData(),
            speciesMetadata: metadata,
            referenceValuesByTable: referenceValuesByTable,
            updateAnswerDataResult: new UpdateSpeciesAnswerDataResult { Outcome = SpeciesUpdateOutcome.Success });
        var pageModel = CreatePageModel(speciesApiService: api, section: "movements", formValues: formValues);
        pageModel.LastUpdatedBase64 = Convert.ToBase64String([1, 2, 3]);

        var result = await pageModel.OnPostSaveAsync(CancellationToken.None);

        return (pageModel, api, result);
    }

    [Fact]
    public async Task OnPostSaveAsync_RefusesToSave_WhenMandatoryFieldsOfEveryKindAreEmpty()
    {
        var referenceTableId = Guid.NewGuid();
        var multiValue = QuestionField("Trade routes", "MultiValueList", true, referenceTableId);
        var list = QuestionField("Importance of export trade", "List", true, referenceTableId);
        var boolean = QuestionField("Is it easy?", "Boolean", true);
        var longText = QuestionField("Comments", "Long Text", true);
        var text = QuestionField("Notes", "Text", true);
        var formValues = new Dictionary<string, StringValues> { [$"field_{longText.Id}"] = "<p></p>" };
        var references = new Dictionary<Guid, IReadOnlyList<ReferenceValueDto>>
        {
            [referenceTableId] = [new ReferenceValueDto { Id = Guid.NewGuid(), Value = "Option" }]
        };

        var (pageModel, api, result) = await PostSaveAsync(MetadataWithFields(multiValue, list, boolean, longText, text), formValues, references);

        Assert.IsType<PageResult>(result);
        Assert.Null(api.LastUpdateAnswerDataRequest);
        Assert.Equal(ExpectedMandatoryMessages, pageModel.ValidationErrors.Select(error => error.Message));
        Assert.Equal($"#field_{multiValue.Id}-0", pageModel.ValidationErrors[0].Href);
        Assert.Equal($"#field_{list.Id}", pageModel.ValidationErrors[1].Href);
        var question = Assert.Single(pageModel.EditableQuestions);
        Assert.True(question.HasError);
        Assert.All(question.Fields, field => Assert.NotNull(field.ErrorMessage));
    }

    [Fact]
    public async Task OnPostSaveAsync_KeepsThePostedValues_WhenValidationRefusesTheSave()
    {
        var referenceTableId = Guid.NewGuid();
        var firstOption = new ReferenceValueDto { Id = Guid.NewGuid(), Value = "First" };
        var secondOption = new ReferenceValueDto { Id = Guid.NewGuid(), Value = "Second" };
        var list = QuestionField("Importance", "List", false, referenceTableId);
        var boolean = QuestionField("Is it easy?", "Boolean", false);
        var optionalText = QuestionField("Optional notes", "Text", false);
        var mandatoryText = QuestionField("Notes", "Text", true);
        var formValues = new Dictionary<string, StringValues>
        {
            [$"field_{list.Id}"] = secondOption.Id.ToString(),
            [$"field_{boolean.Id}"] = "false",
            [$"field_{optionalText.Id}"] = "Typed text"
        };
        var references = new Dictionary<Guid, IReadOnlyList<ReferenceValueDto>> { [referenceTableId] = [firstOption, secondOption] };

        var (pageModel, api, _) = await PostSaveAsync(MetadataWithFields(list, boolean, optionalText, mandatoryText), formValues, references);

        Assert.Null(api.LastUpdateAnswerDataRequest);
        var fields = Assert.Single(pageModel.EditableQuestions).Fields;
        Assert.False(fields[0].Options[0].IsChecked);
        Assert.True(fields[0].Options[1].IsChecked);
        Assert.False(fields[1].BooleanValue);
        Assert.Equal("Typed text", fields[2].TextValue);
        Assert.Null(fields[0].ErrorMessage);
        Assert.NotNull(fields[3].ErrorMessage);
    }

    [Fact]
    public async Task OnPostSaveAsync_Saves_WhenEveryMandatoryFieldIsAnswered_AndBooleanNoCounts()
    {
        var boolean = QuestionField("Is it easy?", "Boolean", true);
        var longText = QuestionField("Comments", "Long Text", true);
        var formValues = new Dictionary<string, StringValues>
        {
            [$"field_{boolean.Id}"] = "false",
            [$"field_{longText.Id}"] = "<p>Some comments</p>"
        };

        var (pageModel, api, result) = await PostSaveAsync(MetadataWithFields(boolean, longText), formValues);

        Assert.IsType<RedirectToPageResult>(result);
        Assert.NotNull(api.LastUpdateAnswerDataRequest);
        Assert.Empty(pageModel.ValidationErrors);
    }

    [Fact]
    public async Task OnPostSaveAsync_Saves_WhenOnlyOptionalFieldsAreEmpty()
    {
        var optional = QuestionField("Optional notes", "Text", false);

        var (pageModel, api, result) = await PostSaveAsync(MetadataWithFields(optional), []);

        Assert.IsType<RedirectToPageResult>(result);
        Assert.NotNull(api.LastUpdateAnswerDataRequest);
        Assert.Empty(pageModel.ValidationErrors);
    }
}
