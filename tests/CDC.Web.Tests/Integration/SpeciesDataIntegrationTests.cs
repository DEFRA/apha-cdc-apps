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

// The default WebApplicationFactory<Program> has no live CDC.Api to call, so every species page
// only ever renders its error-banner path. These tests swap in a fake ISpeciesApiService with
// real data, so the tree/audit-trail/edit-panel views actually render their success paths.
public partial class SpeciesDataIntegrationTests
{
    private static readonly Guid CattleId = Guid.Parse("6d0b9f0e-6d0f-4a1a-9a1e-2b1f2c3d4e5f");
    private static readonly Guid DairyId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static readonly IReadOnlyList<SpeciesDto> Species =
    [
        new SpeciesDto { Id = CattleId, ParentId = Guid.Empty, Description = "Cattle", IsActive = true, IsInUse = true },
        new SpeciesDto { Id = DairyId, ParentId = CattleId, Description = "Dairy cattle", IsActive = true, IsInUse = true }
    ];

    [Fact]
    public async Task Maintain_RendersSpeciesTree_WhenSpeciesAreAvailable()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync("/SpeciesData/Maintain");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Cattle", body);
        Assert.Contains("app-tree", body);
    }

    [Fact]
    public async Task Maintain_RendersAuditTrail_WhenHandlerRequested()
    {
        var auditTrailEntryId = Guid.NewGuid();
        IReadOnlyList<SpeciesAuditTrailEntryDto> auditTrail =
        [
            new SpeciesAuditTrailEntryDto
            {
                Id = auditTrailEntryId,
                OldName = "Dairy cattle",
                NewName = "Dairy",
                OldParent = "Cattle",
                NewParent = "Cattle",
                ChangedBy = "a.user",
                LogDate = DateTime.UtcNow,
                ReasonForChange = "Simplifying the name"
            }
        ];
        using var factory = CreateFactory(new FakeSpeciesApiService(Species, auditTrail: auditTrail));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync($"/SpeciesData/Maintain?handler=AuditTrail&AuditTrailDetailsId={auditTrailEntryId}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Species name/parent audit trail", body);
        Assert.Contains("Simplifying the name", body);
    }

    // The pagination links reload this region in place, so the details of the change shown below the table are inside it too.
    [Fact]
    public async Task Maintain_MarksTheAuditTrailAndItsPaginationAsAPagedRegion_WhenThereIsMoreThanOnePage()
    {
        var auditTrail = Enumerable.Range(1, 25)
            .Select(number => new SpeciesAuditTrailEntryDto
            {
                Id = Guid.NewGuid(),
                OldName = $"Old name {number}",
                NewName = $"New name {number}",
                OldParent = "Cattle",
                NewParent = "Cattle",
                ChangedBy = "a.user",
                LogDate = DateTime.UtcNow,
                ReasonForChange = "Simplifying the name"
            })
            .ToList();
        using var factory = CreateFactory(new FakeSpeciesApiService(Species, auditTrail: auditTrail));
        var client = await factory.SignedInClientAsync();

        var body = await client.GetStringAsync($"/SpeciesData/Maintain?handler=AuditTrail&AuditTrailPage=2&AuditTrailPageSize=10&AuditTrailDetailsId={auditTrail[12].Id}");

        PagedRegionAssert.ContainsPagination(body, "audit-trail-region");
        Assert.True(
            body.IndexOf("Details of change to", StringComparison.Ordinal) > body.IndexOf("id=\"audit-trail-region\"", StringComparison.Ordinal),
            "The details of the change are not inside the region.");
    }

    [Fact]
    public async Task Maintain_OffersAnAddAction_WhenSpeciesAreAvailable()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync("/SpeciesData/Maintain");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("handler=Add", body);
    }

    [Fact]
    public async Task Maintain_RendersLegacyTreeControls_AndSelectionRemovalAction()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync("/SpeciesData/Maintain");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("app-tree__toggle-all", body);
        Assert.Contains("Close all", body);
        Assert.Contains("Remove selection", body);
        Assert.Contains("app-tree__status", body);
    }

    [Fact]
    public async Task Maintain_RendersEveryLegacyActionButton()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync("/SpeciesData/Maintain");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Add", body);
        Assert.Contains("Edit name/parent", body);
        Assert.Contains("Edit data", body);
        Assert.Contains("Delete", body);
        Assert.Contains("Inactivate", body);
        Assert.Contains("Reorder list", body);
        Assert.Contains("View audit trail", body);
    }

    [Fact]
    public async Task Maintain_RequiresASelection_ForActionsThatNeedOne()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var body = await PostAsync(client, "EditData", new Dictionary<string, string>());

        Assert.Contains("Select a species or species group to edit.", body);
    }

    [Fact]
    public async Task ViewSpeciesData_RendersSpeciesTree_WhenSpeciesAreAvailable()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync("/ViewSpeciesData");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Cattle", body);
    }

    // The legacy page opened every node and offered "Close all"; closing and reopening are the tree script's job.
    [Fact]
    public async Task ViewSpeciesData_ShowsTheTreeFullyExpanded_WithTheToggleOfferingToCloseAll()
    {
        IReadOnlyList<SpeciesDto> species =
        [
            .. Species,
            new SpeciesDto { Id = Guid.NewGuid(), ParentId = DairyId, Description = "Holstein", IsActive = true, IsInUse = true }
        ];
        using var factory = CreateFactory(new FakeSpeciesApiService(species));
        var client = await factory.SignedInClientAsync();

        var page = await client.GetStringAsync("/ViewSpeciesData");

        Assert.Contains("data-app-tree-action=\"toggle-all\" aria-expanded=\"true\"", page);
        Assert.Contains("<span class=\"app-tree__toggle-all-text\">Close all</span>", page);
        Assert.DoesNotContain("Open all", page);
        Assert.Equal(3, Regex.Count(page, "class=\"app-tree__item\" data-app-tree-expanded=\"true\"", RegexOptions.None, TimeSpan.FromSeconds(5)));
        Assert.DoesNotContain("data-app-tree-expanded=\"false\"", page);
    }

    [Fact]
    public async Task ViewSpeciesData_AsksForASpecies_WhenViewDataIsPressedWithNoneSelected()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var first = await client.GetStringAsync("/ViewSpeciesData");
        var submitted = await client.GetStringAsync("/ViewSpeciesData?viewRequested=true");

        Assert.Contains("name=\"viewRequested\" value=\"true\"", first);
        Assert.DoesNotContain("species-select-error", first);
        Assert.Contains("<p class=\"govuk-error-message\" id=\"species-select-error\">", submitted);
        Assert.Contains("Please select a species to view", submitted);
        Assert.Contains("<title>Error: View species data", submitted);
    }

    private static WebApplicationFactory<Program> CreateFactory(ISpeciesApiService fakeService) =>
        new CdcWebTestFactory().WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISpeciesApiService>();
                services.AddSingleton(fakeService);
            }));

    [Fact]
    public async Task Maintain_RendersSuccessBanner_AfterASave()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync("/SpeciesData/Maintain?saved=true");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("govuk-notification-banner--success", body);
        Assert.Contains("The species name and parent were updated.", body);
    }

    [Fact]
    public async Task Maintain_RendersSuccessBanner_AfterAnAdd()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync("/SpeciesData/Maintain?added=true");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("The new species was added to the hierarchy.", body);
    }

    [Fact]
    public async Task Maintain_RendersEmptyState_WhenNoActiveSpeciesExist()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService([]));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync("/SpeciesData/Maintain");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("No active species data is available.", body);
    }

    [Fact]
    public async Task Maintain_RendersErrorSummary_WhenTheApiIsUnreachable()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(throwOnGetAllSpecies: new HttpRequestException("down")));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync("/SpeciesData/Maintain");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("We could not load species data. Try again later.", body);
    }

    [Fact]
    public async Task Maintain_RendersAddSpeciesPanel_WhenAddIsPosted()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var body = await PostAsync(client, "Add", new Dictionary<string, string>());

        Assert.Contains("Add species data value", body);
        // Old name and old parent are fixed placeholders for a species that does not exist yet.
        Assert.Contains("- new entry -", body);
        Assert.Contains("- root species -", body);
        Assert.Contains("Dairy cattle", body);
    }

    [Fact]
    public async Task Maintain_RendersValidationErrors_WhenANewSpeciesIsSavedWithNoValues()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var body = await PostAsync(client, "SaveNew", new Dictionary<string, string>
        {
            ["AddInput.Name"] = string.Empty,
            ["AddInput.ParentId"] = string.Empty,
            ["AddInput.Reason"] = string.Empty
        });

        Assert.Contains("There is a problem", body);
        Assert.Contains("You need to provide a new name for this species", body);
        Assert.Contains("You must select a new parent for the species", body);
        Assert.Contains("You need to provide a reason for this change", body);
    }

    [Fact]
    public async Task Maintain_RendersSelectionError_WhenEditIsPostedWithNoSelection()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(Species));
        var client = await factory.SignedInClientAsync();

        var body = await PostAsync(client, "EditNameParent", new Dictionary<string, string>());

        Assert.Contains("Select a species or species group to edit.", body);
    }

    [Fact]
    public async Task Maintain_RendersEditNameParentPanel_WhenASpeciesIsSelected()
    {
        var detail = new SpeciesDetailDto
        {
            Id = DairyId,
            Name = "Dairy cattle",
            ParentId = CattleId,
            ParentName = "Cattle",
            IsActive = true,
            LastUpdated = [0, 0, 0, 0, 0, 0, 0, 1]
        };
        using var factory = CreateFactory(new FakeSpeciesApiService(
            Species,
            speciesDetail: detail,
            validParents: [new SpeciesValidParentDto { Id = CattleId, Name = "Cattle" }]));
        var client = await factory.SignedInClientAsync();

        var body = await PostAsync(client, "EditNameParent", new Dictionary<string, string>
        {
            ["species"] = DairyId.ToString()
        });

        Assert.Contains("Edit species data value", body);
        Assert.Contains("Reason for change", body);
    }

    [Theory]
    [InlineData(false, "species-accordion")]
    [InlineData(true, "edit-species-accordion")]
    public async Task EditSpecies_RendersQuestionAccordionAndSectionPagination(bool edit, string accordionId)
    {
        var sectionId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var listFieldId = Guid.NewGuid();
        var referenceTableId = Guid.NewGuid();
        var checkedOptionId = Guid.NewGuid();

        var metadata = new SpeciesMetadataDto
        {
            Sections =
            [
                new SpeciesSectionMetadataDto
                {
                    Id = sectionId,
                    // Must match the first entry in EditSpeciesSectionCatalog, which the page defaults to.
                    Name = "Animal identification",
                    ShortName = "Ident",
                    SectionNumber = 1,
                    Questions =
                    [
                        new SpeciesQuestionMetadataDto
                        {
                            Id = questionId,
                            SectionId = sectionId,
                            Name = "Can individual animals be identified?",
                            ShortName = "Identifiable",
                            QuestionNumber = 1,
                            Fields =
                            [
                                new SpeciesFieldMetadataDto
                                {
                                    Id = Guid.NewGuid(),
                                    QuestionId = questionId,
                                    Name = "Is it possible?",
                                    FieldNumber = 1,
                                    DataTypeName = "Boolean"
                                },
                                new SpeciesFieldMetadataDto
                                {
                                    Id = listFieldId,
                                    QuestionId = questionId,
                                    Name = "Which records are used?",
                                    FieldNumber = 2,
                                    DataTypeName = "List",
                                    ReferenceTableId = referenceTableId
                                }
                            ]
                        }
                    ]
                }
            ]
        };
        var answerData = new SpeciesAnswerDataDto
        {
            SpeciesId = DairyId,
            SpeciesName = "Dairy cattle",
            LastUpdated = [0, 0, 0, 0, 0, 0, 0, 1],
            Sections =
            [
                new SpeciesSectionDto
                {
                    SectionId = sectionId,
                    FieldValues =
                    [
                        new SpeciesFieldValueDto { QuestionId = questionId, FieldNumber = 1, BooleanValue = true },
                        new SpeciesFieldValueDto { QuestionId = questionId, FieldNumber = 2, ListValue = checkedOptionId }
                    ]
                }
            ]
        };
        var referenceValues = new Dictionary<Guid, IReadOnlyList<ReferenceValueDto>>
        {
            [referenceTableId] =
            [
                new ReferenceValueDto { Id = Guid.NewGuid(), Value = "Market records" },
                new ReferenceValueDto { Id = checkedOptionId, Value = "Show records" }
            ]
        };

        using var factory = CreateFactory(new FakeSpeciesApiService(
            Species,
            speciesMetadata: metadata,
            speciesAnswerData: answerData,
            referenceValuesByTable: referenceValues));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync($"/EditSpecies/{DairyId}{(edit ? "?edit=true" : string.Empty)}");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Can individual animals be identified?", body);
        Assert.Contains("Show records", body);
        Assert.Contains("Movements", body);

        // Moving between sections is the Design System's "block" pagination, with only a next link from the first section.
        Assert.Contains("<nav class=\"govuk-pagination govuk-pagination--block govuk-!-margin-top-6\" aria-label=\"Section pagination\">", body);
        Assert.Contains("<span class=\"govuk-pagination__link-label\">2. Movements</span>", body);
        Assert.Contains("Next<span class=\"govuk-visually-hidden\"> page</span>", body);
        Assert.DoesNotContain("rel=\"prev\"", body);

        // The wrapper is what site.css keys on to put Previous and Next on the left and right of the panel.
        var wrapper = body.IndexOf("<div class=\"app-section-pagination\">", StringComparison.Ordinal);
        Assert.InRange(wrapper, 0, body.IndexOf("<nav class=\"govuk-pagination", StringComparison.Ordinal) - 1);

        // The title is centred, and the accordion forgets which sub-sections were open so a section always opens collapsed, as the legacy page did.
        Assert.Contains("<h1 class=\"govuk-heading-l govuk-!-text-align-centre\">", body);
        Assert.Contains($"data-module=\"govuk-accordion\" data-remember-expanded=\"false\" id=\"{accordionId}\"", body);
    }

    // The legacy page showed a long answer in a fixed-height box that always scrolls, keeping its formatting but never a script.
    [Fact]
    public async Task EditSpecies_ShowsSupportingComments_InAScrollingBoxUnderItsLabel()
    {
        var sectionId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var metadata = new SpeciesMetadataDto
        {
            Sections =
            [
                new SpeciesSectionMetadataDto
                {
                    Id = sectionId,
                    Name = "Animal identification",
                    ShortName = "Ident",
                    SectionNumber = 1,
                    Questions =
                    [
                        new SpeciesQuestionMetadataDto
                        {
                            Id = questionId,
                            SectionId = sectionId,
                            Name = "How many animals are there in GB?",
                            ShortName = "Number",
                            QuestionNumber = 2,
                            Fields =
                            [
                                new SpeciesFieldMetadataDto { Id = Guid.NewGuid(), QuestionId = questionId, Name = "Supporting comments", FieldNumber = 1, DataTypeName = "Long Text" }
                            ]
                        }
                    ]
                }
            ]
        };
        var answerData = new SpeciesAnswerDataDto
        {
            SpeciesId = DairyId,
            SpeciesName = "Dairy cattle",
            LastUpdated = [0, 0, 0, 0, 0, 0, 0, 1],
            Sections =
            [
                new SpeciesSectionDto
                {
                    SectionId = sectionId,
                    FieldValues =
                    [
                        new SpeciesFieldValueDto { QuestionId = questionId, FieldNumber = 1, TextValue = "<p>About <em>1,000</em> animals.</p><script>alert(1)</script>" }
                    ]
                }
            ]
        };
        using var factory = CreateFactory(new FakeSpeciesApiService(Species, speciesMetadata: metadata, speciesAnswerData: answerData));
        var client = await factory.SignedInClientAsync();

        var body = await client.GetStringAsync($"/EditSpecies/{DairyId}");

        Assert.Contains("<h3 class=\"govuk-heading-s govuk-!-margin-bottom-1\" id=\"species-accordion-field-1-2-0-label\">Supporting comments</h3>", body);
        Assert.Contains(
            "<section class=\"govuk-body-s app-readonly-long-text\" aria-labelledby=\"species-accordion-field-1-2-0-label\"><p>About <em>1,000</em> animals.</p></section>",
            body);
        Assert.DoesNotContain("<script>alert", body);
        Assert.DoesNotContain("<dt class=\"govuk-summary-list__key\">Supporting comments</dt>", body);
    }

    [Fact]
    public async Task EditSpecies_RendersErrorState_WhenTheApiIsUnreachable()
    {
        using var factory = CreateFactory(new FakeSpeciesApiService(
            Species,
            throwOnGetSpeciesAnswerData: new HttpRequestException("down")));
        var client = await factory.SignedInClientAsync();

        var response = await client.GetAsync($"/EditSpecies/{DairyId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // Razor Pages validates an antiforgery token on every POST, so the form has to be round-tripped.
    private static async Task<string> PostAsync(HttpClient client, string handler, IDictionary<string, string> fields)
    {
        var page = await client.GetStringAsync("/SpeciesData/Maintain");
        var token = AntiforgeryTokenRegex().Match(page).Groups[1].Value;

        Assert.False(string.IsNullOrEmpty(token));

        var form = new Dictionary<string, string>(fields) { ["__RequestVerificationToken"] = token };
        using var response = await client.PostAsync($"/SpeciesData/Maintain?handler={handler}", new FormUrlEncodedContent(form));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadAsStringAsync();
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*?value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryTokenRegex();
}
