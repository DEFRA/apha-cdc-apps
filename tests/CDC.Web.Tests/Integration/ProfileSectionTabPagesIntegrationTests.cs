using System.Net;
using CDC.Common.Contracts;
using CDC.Web.Infrastructure;
using CDC.Web.Models;
using CDC.Web.Tests.Pages.SurveillanceProfiles;
using CDC.Web.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDC.Web.Tests.Integration;

// Renders each tab of a profile section through the real Razor pipeline (nested layout, tab strip, partials)
// with fakes standing in for CDC.Api, so a view that does not compile or render is caught here.
public class ProfileSectionTabPagesIntegrationTests : IClassFixture<CdcWebTestFactory>
{
    private static readonly Guid ProfileId = Guid.NewGuid();
    private static readonly Guid SummarySectionId = Guid.NewGuid();
    private static readonly Guid EpidemiologySectionId = Guid.NewGuid();
    private static readonly Guid QuestionId = Guid.NewGuid();
    private static readonly Guid ReviewCommentId = Guid.NewGuid();
    private static readonly Guid YearlyFrequencyId = Guid.NewGuid();
    private static readonly Guid CompleteStatusId = Guid.NewGuid();
    private static readonly Guid FurtherInformationNoteId = Guid.NewGuid();
    private static readonly Guid MasterListNoteId = Guid.NewGuid();
    private static readonly Guid ScientificNoteId = Guid.NewGuid();
    private static readonly Guid ScientificMasterNoteId = Guid.NewGuid();
    private static readonly Guid LegislativeNoteId = Guid.NewGuid();
    private static readonly Guid LegislativeMasterNoteId = Guid.NewGuid();
    private static readonly byte[] NoteRowVersion = [1, 2, 3, 4, 5, 6, 7, 8];

    private readonly CdcWebTestFactory _factory;

    public ProfileSectionTabPagesIntegrationTests(CdcWebTestFactory factory)
    {
        _factory = factory;
    }

    private static ManageProfileViewModel Profile(bool canViewTabs = true, bool canEdit = true) => new()
    {
        ProfileId = ProfileId,
        ProfileTitle = "Bovine tuberculosis",
        CurrentProfileVersionId = Guid.NewGuid(),
        CanEditProfileSection = canEdit,
        CanEditAllSections = canEdit,
        CanEditAuthorReviewDates = canEdit,
        CanEditVaReviewDates = canEdit,
        CanEditPolicyReviewDates = canEdit,
        CanAddReviewComments = canEdit,
        CanViewNotes = canViewTabs,
        CanViewReviewComments = canViewTabs,
        CanViewContributions = canViewTabs,
        CanViewAllRevisionDates = canViewTabs
    };

    private static ProfileQuestionnaireMetadataDto Metadata() => new()
    {
        Sections =
        [
            new ProfileSectionMetadataDto
            {
                Id = SummarySectionId,
                Name = "Summary",
                ShortName = "SUMMARY",
                SectionNumber = 1,
                Questions =
                [
                    new ProfileQuestionMetadataDto
                    {
                        Id = QuestionId,
                        SectionId = SummarySectionId,
                        ShortName = "Overview",
                        QuestionNumber = 1,
                        Fields =
                        [
                            new ProfileFieldMetadataDto { Id = Guid.NewGuid(), QuestionId = QuestionId, Name = "Is it endemic?", FieldNumber = 1, DataTypeName = "Boolean" },
                            new ProfileFieldMetadataDto { Id = Guid.NewGuid(), QuestionId = QuestionId, Name = "Date of onset", FieldNumber = 2, DataTypeName = "Date" }
                        ]
                    }
                ]
            },
            new ProfileSectionMetadataDto { Id = EpidemiologySectionId, Name = "Epidemiology", ShortName = "Epi", SectionNumber = 2, Questions = [] }
        ]
    };

    private async Task<string> GetAsync(
        string page,
        ManageProfileViewModel profile,
        string query = "",
        IReadOnlyList<ProfileNoteDto>? furtherInformationNotes = null,
        bool masterListsHoldUnlinkedNotes = true,
        IReadOnlyList<ProfileSectionContributionDto>? contributions = null)
    {
        var response = await SendAsync(page, profile, query, furtherInformationNotes, masterListsHoldUnlinkedNotes, contributions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadAsStringAsync();
    }

    private async Task<HttpResponseMessage> SendAsync(
        string page,
        ManageProfileViewModel profile,
        string query = "",
        IReadOnlyList<ProfileNoteDto>? furtherInformationNotes = null,
        bool masterListsHoldUnlinkedNotes = true,
        IReadOnlyList<ProfileSectionContributionDto>? contributions = null)
    {
        var scientificTypeId = Guid.NewGuid();
        var legislativeTypeId = Guid.NewGuid();
        var furtherInformationTypeId = Guid.NewGuid();

        // The section's note of each kind is linked to the Summary section's question; the master list also holds one that is not linked yet.
        ProfileNoteDto ScientificNote() => new()
        {
            Id = ScientificNoteId,
            NoteText = "A relevant paper.",
            LastUpdated = NoteRowVersion,
            QuestionReferences = [new QuestionReferenceDto { ProfileSectionId = SummarySectionId, ProfileQuestionId = QuestionId }]
        };
        ProfileNoteDto LegislativeNote() => new()
        {
            Id = LegislativeNoteId,
            NoteText = "Animal Health Act 1981.",
            LastUpdated = NoteRowVersion,
            QuestionReferences = [new QuestionReferenceDto { ProfileSectionId = SummarySectionId, ProfileQuestionId = QuestionId }]
        };

        // The section's source is linked to the Summary section's question; the master list also holds one that is not linked yet.
        IReadOnlyList<ProfileNoteDto> sectionSources = furtherInformationNotes ??
        [
            new ProfileNoteDto
            {
                Id = FurtherInformationNoteId,
                NoteText = "OIE Terrestrial Manual.",
                LastUpdated = NoteRowVersion,
                QuestionReferences = [new QuestionReferenceDto { ProfileSectionId = SummarySectionId, ProfileQuestionId = QuestionId }]
            }
        ];
        IReadOnlyList<ProfileNoteDto> masterList = masterListsHoldUnlinkedNotes
            ? [.. sectionSources, new ProfileNoteDto { Id = MasterListNoteId, NoteText = "<p>WAHIS database.</p>", LastUpdated = NoteRowVersion }]
            : sectionSources;
        IReadOnlyList<ProfileNoteDto> scientificMasterList = masterListsHoldUnlinkedNotes
            ? [ScientificNote(), new ProfileNoteDto { Id = ScientificMasterNoteId, NoteText = "<p>Another paper.</p>", LastUpdated = NoteRowVersion }]
            : [ScientificNote()];
        IReadOnlyList<ProfileNoteDto> legislativeMasterList = masterListsHoldUnlinkedNotes
            ? [LegislativeNote(), new ProfileNoteDto { Id = LegislativeMasterNoteId, NoteText = "<p>Environmental Protection Act 1990.</p>", LastUpdated = NoteRowVersion }]
            : [LegislativeNote()];

        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IApiClient>();
                services.AddSingleton<IApiClient>(new CDC.Web.Tests.Features.Landing.FakeApiClient(manageProfile: profile));
                services.RemoveAll<IProfileSectionsApiService>();
                services.AddSingleton<IProfileSectionsApiService>(new FakeProfileSectionsApiService(
                    metadata: Metadata(),
                    noteTypes:
                    [
                        new ProfileNoteTypeDto { Id = scientificTypeId, Name = "Scientific paper reference", PluralName = "Scientific paper references" },
                        new ProfileNoteTypeDto { Id = legislativeTypeId, Name = "Legislative reference", PluralName = "Legislative references" },
                        new ProfileNoteTypeDto { Id = furtherInformationTypeId, Name = "Source of further information", PluralName = "Sources of further information" }
                    ],
                    notesByNoteType: new Dictionary<Guid, IReadOnlyList<ProfileNoteDto>>
                    {
                        [scientificTypeId] = [ScientificNote()],
                        [legislativeTypeId] = [LegislativeNote()],
                        [furtherInformationTypeId] = sectionSources
                    },
                    notesByVersionAndNoteType: new Dictionary<Guid, IReadOnlyList<ProfileNoteDto>>
                    {
                        [scientificTypeId] = scientificMasterList,
                        [legislativeTypeId] = legislativeMasterList,
                        [furtherInformationTypeId] = masterList
                    },
                    questionInfos: [new ProfileQuestionInfoDto { Id = QuestionId, Name = "Is it endemic?", QuestionNumber = 1 }],
                    reviewComments: [new ProfileReviewCommentDto { Id = ReviewCommentId, CommentSubject = "Check the <dates>", CommentReference = "Ref 7", CommentText = "<p>Please <a href=\"https://example.com\">review</a></p><script>alert(1)</script>", UserFullName = "Jane Doe", Level = 1, CanEdit = true, CanDelete = true, LastUpdated = [1, 2, 3, 4, 5, 6, 7, 8], CommentDate = new DateTime(2026, 9, 11, 13, 14, 15) }],
                    contributions: contributions ?? [new ProfileSectionContributionDto { FullName = "John Smith", UserName = "jsmith", OrganisationName = "APHA", LastContributionDate = new DateTime(2026, 9, 11, 13, 14, 15) }],
                    allRevisionDates: new ProfileVersionAllRevisionDatesDto
                    {
                        Sections =
                        [
                            new ProfileSectionRevisionDatesDto
                            {
                                ProfileSectionId = SummarySectionId,
                                SectionName = "Summary",
                                SectionNumber = 1,
                                VaReviewFrequencyId = YearlyFrequencyId,
                                NextAuthorReview = new DateTime(2027, 1, 1),
                                AuthorReviewStatusId = CompleteStatusId,
                                LastUpdated = [1, 2, 3, 4, 5, 6, 7, 8]
                            }
                        ],
                        ReviewFrequencies = [new ReviewLookupItemDto { Id = YearlyFrequencyId, Name = "Every year" }],
                        ReviewStatuses = [new ReviewLookupItemDto { Id = CompleteStatusId, Name = "Complete" }]
                    }));
            }));
        var client = factory.CreateClient();
        var signIn = await client.GetAsync(CdcWebTestFactory.TestSignInPath);
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);

        return await client.GetAsync($"/SurveillanceProfiles/{page}/{ProfileId}{query}");
    }

    [Fact]
    public async Task EditProfileQuestions_ShowsEveryTab_AsAPostingButton_SoTheAnswersAreSavedBeforeNavigating()
    {
        var body = await GetAsync("EditProfileQuestions", Profile());

        Assert.Contains("Is it endemic?", body);
        Assert.Contains(">Summary</button>", body);
        Assert.Contains("name=\"tab\" value=\"References\"", body);
        Assert.Contains("name=\"tab\" value=\"FurtherInformation\"", body);
        Assert.Contains("name=\"tab\" value=\"ReviewComments\"", body);
        Assert.Contains("name=\"tab\" value=\"AllRevisionDates\"", body);
        Assert.Contains("name=\"tab\" value=\"Contributions\"", body);
        Assert.Contains("handler=NavigateTab", body);
        Assert.Contains("govuk-tabs__list-item--selected", body);
    }

    // Legacy saved the section's answers before moving to another section, from the section list and from Previous/Next, so on the
    // Questions page they post the answers form (which the buttons name with the form attribute, as they sit outside it) instead of linking.
    [Fact]
    public async Task EditProfileQuestions_SectionListAndNext_PostTheAnswersForm_SoTheAnswersAreSavedBeforeMoving()
    {
        var body = WebUtility.HtmlDecode(await GetAsync("EditProfileQuestions", Profile()));

        Assert.Contains(
            "<form method=\"post\" id=\"profile-questions-form\" data-app-unsaved-changes=\"Changes made to the profile will not be saved. Do you want to continue?\">",
            body);
        Assert.Matches($"<button type=\"submit\"[^>]*form=\"profile-questions-form\"[^>]*name=\"targetSection\"\\s+value=\"{SummarySectionId}\"", body);
        Assert.Matches($"<button type=\"submit\"[^>]*form=\"profile-questions-form\"[^>]*name=\"targetSection\"\\s+value=\"{EpidemiologySectionId}\"", body);
        Assert.Matches("formaction=\"[^\"]*handler=NavigateSection[^\"]*\"", body);

        // Two sections in the list and one Next link (the first section has no Previous).
        Assert.Equal(3, System.Text.RegularExpressions.Regex.Count(body, "name=\"targetSection\""));
        Assert.Matches("class=\"[^\"]*app-pagination-button[^\"]*\"[^>]*rel=\"next\"", body);
        Assert.DoesNotContain("rel=\"prev\"", body);
    }

    [Fact]
    public async Task EditProfileQuestions_SectionListAndNext_StayPlainLinks_WhenTheUserCannotEditTheSection()
    {
        var body = WebUtility.HtmlDecode(await GetAsync("EditProfileQuestions", Profile(canEdit: false)));

        Assert.DoesNotContain("name=\"targetSection\"", body);
        Assert.DoesNotContain("handler=NavigateSection", body);
        Assert.Matches("<a class=\"govuk-link govuk-pagination__link\" href=\"[^\"]*\" rel=\"next\">", body);
        Assert.Matches($"<a class=\"govuk-link[^\"]*\"\\s+href=\"[^\"]*section={EpidemiologySectionId}[^\"]*\"", body);
    }

    // Only the Questions page has answers to save, so the other tabs and the pages that share the partials keep plain links.
    [Theory]
    [InlineData("EditProfileReferences")]
    [InlineData("EditProfileFurtherInformation")]
    [InlineData("EditProfileReviewComments")]
    public async Task OtherTabs_KeepPlainSectionLinks(string page)
    {
        var body = await GetAsync(page, Profile());

        Assert.DoesNotContain("name=\"targetSection\"", body);
        Assert.DoesNotContain("handler=NavigateSection", body);
        Assert.Contains("rel=\"next\"", body);
    }

    [Fact]
    public async Task EditProfileQuestions_OffersTheCalendarOnADateField_ForItsThreeBoxes()
    {
        var body = await GetAsync("EditProfileQuestions", Profile());

        Assert.Contains("data-module=\"app-date-picker\" data-date-picker-label=\"Choose date for Date of onset\"", body);
        Assert.Contains("data-date-picker-part=\"day\"", body);
        Assert.Contains("data-date-picker-part=\"month\"", body);
        Assert.Contains("data-date-picker-part=\"year\"", body);
        Assert.Contains("/js/date-picker.js", body);
    }

    [Fact]
    public async Task EditProfileQuestions_HidesTheTabsTheUserCannotSee()
    {
        var body = await GetAsync("EditProfileQuestions", Profile(canViewTabs: false));

        Assert.Contains("value=\"References\"", body);
        Assert.DoesNotContain("value=\"ReviewComments\"", body);
        Assert.DoesNotContain("value=\"AllRevisionDates\"", body);
        Assert.DoesNotContain("value=\"Contributions\"", body);
    }

    // Inside the Questions form a button with no type would submit it, saving the answers instead of scrolling the tabs.
    [Theory]
    [InlineData("EditProfileQuestions")]
    [InlineData("EditProfileReferences")]
    public async Task TabPages_OfferViewMoreTabsLinks_ThatScrollTheTabsAndNeverSubmitAForm(string page)
    {
        var body = await GetAsync(page, Profile());

        Assert.Contains("<button type=\"button\" class=\"govuk-link app-link-button\" data-tab-scroll=\"left\"", body);
        Assert.Contains("<button type=\"button\" class=\"govuk-link app-link-button\" data-tab-scroll=\"right\"", body);
        Assert.Contains("class=\"app-tab-carousel__scroll\"", body);
        Assert.Contains("/js/tab-carousel.js", body);
    }

    // Narrator must announce the same role ("tab, selected, 1 of 3") whichever tab is active, so the Questions tabs
    // are buttons that carry the tab role rather than plain buttons that become links on the other pages.
    [Fact]
    public async Task EditProfileQuestions_ExposesTheTabsAsATabListWithTheActiveTabSelected()
    {
        var body = await GetAsync("EditProfileQuestions", Profile());

        Assert.Contains("role=\"tablist\"", body);
        Assert.Contains("<button type=\"submit\" class=\"govuk-tabs__tab app-tab-button\" id=\"profile-section-tab-questions\" role=\"tab\" aria-selected=\"true\" aria-controls=\"profile-questions-panel\"", body);
        Assert.Contains("<button type=\"submit\" class=\"govuk-tabs__tab app-tab-button\" id=\"profile-section-tab-references\" role=\"tab\" aria-selected=\"false\" name=\"tab\"", body);
        Assert.Contains("id=\"profile-questions-panel\" role=\"tabpanel\" aria-labelledby=\"profile-section-tab-questions\"", body);
    }

    [Fact]
    public async Task EditProfileReferences_RendersBothKindsOfReference_WithLinkTabsAndPaginationOnTheSameTab()
    {
        var body = await GetAsync("EditProfileReferences", Profile());

        Assert.Contains("A relevant paper.", body);
        Assert.Contains("Animal Health Act 1981.", body);
        Assert.DoesNotContain("OIE Terrestrial Manual.", body);
        Assert.Contains($"href=\"/SurveillanceProfiles/EditProfileFurtherInformation/{ProfileId}?section={SummarySectionId}\"", body);
        Assert.Contains($"href=\"/SurveillanceProfiles/EditProfileAllRevisionDates/{ProfileId}?section={SummarySectionId}\"", body);
        Assert.Contains("role=\"tablist\"", body);
        Assert.Contains($"id=\"profile-section-tab-references\" role=\"tab\" aria-selected=\"true\" aria-controls=\"profile-references-panel\">References</a>", body);
        Assert.Contains("id=\"profile-section-tab-furtherinformation\" role=\"tab\" aria-selected=\"false\">Further information</a>", body);
        Assert.Contains("role=\"tabpanel\" aria-labelledby=\"profile-section-tab-references\"", body);
        Assert.DoesNotContain("role=\"tab\" aria-current", body);
        Assert.Contains($"href=\"/SurveillanceProfiles/EditProfileReferences/{ProfileId}?section={EpidemiologySectionId}\"", body);
        Assert.Contains($"href=\"/SurveillanceProfiles/EditProfileQuestions/{ProfileId}?section={EpidemiologySectionId}\"", body);
    }

    // The pagination links reload this column in place, so it has to hold both tables, the forms that page them and their pagination.
    [Fact]
    public async Task EditProfileReferences_MarksTheColumnBesideTheLeftNavigationAsAPagedRegion()
    {
        var body = await GetAsync("EditProfileReferences", Profile());

        PagedRegionAssert.IsMarked(body, "profile-references-panel");
    }

    [Fact]
    public async Task EditProfileReferences_ShowsAnAddAndASelectButtonForEachKind_AboveItsTable()
    {
        var body = await GetAsync("EditProfileReferences", Profile());

        Assert.Contains("Add a new scientific paper reference:", body);
        Assert.Contains("Add<span class=\"govuk-visually-hidden\"> a new scientific paper reference</span></a>", body);
        Assert.Contains("Select a scientific paper reference from the master list:", body);
        Assert.Contains("Select<span class=\"govuk-visually-hidden\"> a scientific paper reference from the master list</span></a>", body);
        Assert.Contains("Add a new legislative reference:", body);
        Assert.Contains("Add<span class=\"govuk-visually-hidden\"> a new legislative reference</span></a>", body);
        Assert.Contains("Select a legislative reference from the master list:", body);
        Assert.Contains("Select<span class=\"govuk-visually-hidden\"> a legislative reference from the master list</span></a>", body);
        Assert.Contains("mode=add&amp;type=scientific", body);
        Assert.Contains("mode=add&amp;type=legislative", body);
        Assert.Contains("mode=select&amp;type=scientific", body);
        Assert.Contains("mode=select&amp;type=legislative", body);
        Assert.True(
            body.IndexOf("Add a new scientific paper reference:", StringComparison.Ordinal) < body.IndexOf("A relevant paper.", StringComparison.Ordinal),
            "The buttons should come above the table they add to.");
    }

    // The legacy page showed the Select button again after Add was cancelled, whatever the master list held, so it is never left out.
    [Fact]
    public async Task EditProfileReferences_ShowsASelectButtonForEachKind_WhateverTheirMasterListsHold()
    {
        var body = await GetAsync("EditProfileReferences", Profile(), masterListsHoldUnlinkedNotes: false);

        Assert.Contains("Select a scientific paper reference from the master list:", body);
        Assert.Contains("Select<span class=\"govuk-visually-hidden\"> a scientific paper reference from the master list</span></a>", body);
        Assert.Contains("Select a legislative reference from the master list:", body);
        Assert.Contains("Select<span class=\"govuk-visually-hidden\"> a legislative reference from the master list</span></a>", body);
        Assert.Contains("mode=select&amp;type=scientific", body);
        Assert.Contains("mode=select&amp;type=legislative", body);
    }

    [Fact]
    public async Task EditProfileReferences_ShowsTheSelectPanelWithAnEmptyDropDown_WhenTheKindsMasterListHoldsNothingToSelect()
    {
        var body = await GetAsync("EditProfileReferences", Profile(), "?mode=select&type=scientific", masterListsHoldUnlinkedNotes: false);
        var dropDown = body[body.IndexOf("id=\"NoteId\"", StringComparison.Ordinal)..];
        dropDown = dropDown[..dropDown.IndexOf("</select>", StringComparison.Ordinal)];

        Assert.Contains("Select a scientific paper reference</h2>", body);
        Assert.Equal(1, CountOf(dropDown, "<option"));
        Assert.Contains("Please select...", dropDown);
        Assert.Contains("Question references</legend>", body);
        Assert.Contains(">Tick all</button>", body);
        Assert.Contains(">Untick all</button>", body);
        Assert.Contains(">OK</button>", body);
        Assert.Contains(">Cancel</a>", body);
    }

    [Fact]
    public async Task EditProfileReferences_PutsEachTablesItemsPerPageOnTheRight()
    {
        var body = await GetAsync("EditProfileReferences", Profile());

        Assert.Equal(2, CountOf(body, "<form method=\"get\" class=\"govuk-!-margin-top-3 app-items-per-page\">"));
    }

    [Fact]
    public async Task EditProfileReferences_ShowsEachKindUnderItsOwnHeading_WithItsOwnSortableTableAndRowActions()
    {
        var body = await GetAsync("EditProfileReferences", Profile());

        Assert.Contains("<h2 class=\"govuk-heading-m\">Scientific paper references</h2>", body);
        Assert.Contains("<h2 class=\"govuk-heading-m\">Legislative references</h2>", body);
        Assert.Contains(">Scientific paper reference</a><span", body);
        Assert.Contains(">Legislative reference</a><span", body);
        Assert.Equal(2, CountOf(body, "aria-sort=\"ascending\""));
        Assert.Contains($"data-confirm-target=\"#delete-note-{ScientificNoteId}\"", body);
        Assert.Contains($"data-confirm-target=\"#delete-note-{LegislativeNoteId}\"", body);
        Assert.Contains("Are you sure you want to delete the association to this scientific paper reference?", body);
        Assert.Contains("Are you sure you want to delete the association to this legislative reference?", body);
        Assert.Contains("<input type=\"hidden\" name=\"type\" value=\"scientific\" />", body);
        Assert.Contains("<input type=\"hidden\" name=\"type\" value=\"legislative\" />", body);
        Assert.Equal(2, CountOf(body, "Items per page:"));
        Assert.Contains("id=\"scientific-PageSize\" name=\"scientific.pageSize\"", body);
        Assert.Contains("id=\"legislative-PageSize\" name=\"legislative.pageSize\"", body);
        Assert.Contains("name=\"scientific.pageNumber\" value=\"1\"", body);
        Assert.Contains("name=\"legislative.pageNumber\" value=\"1\"", body);
        Assert.DoesNotContain("Another paper.", body);
        Assert.DoesNotContain("Environmental Protection Act 1990.", body);
    }

    [Fact]
    public async Task EditProfileReferences_HidesEveryEditingControl_WhenTheUserCannotEdit()
    {
        var body = await GetAsync("EditProfileReferences", Profile(canEdit: false), "?mode=add&type=scientific");

        Assert.Contains("A relevant paper.", body);
        Assert.Contains("Animal Health Act 1981.", body);
        Assert.DoesNotContain("Add a new scientific paper reference:", body);
        Assert.DoesNotContain("Add a new legislative reference:", body);
        Assert.DoesNotContain("from the master list:", body);
        Assert.DoesNotContain("handler=Delete", body);
        Assert.DoesNotContain("noteId=", body);
        Assert.DoesNotContain("name=\"Input.NoteText\"", body);
    }

    [Fact]
    public async Task EditProfileReferences_ShowsTheAddPanelOfTheKindNamed_WithTheRichTextEditorAndTheSectionsQuestions()
    {
        var body = await GetAsync("EditProfileReferences", Profile(), "?mode=add&type=scientific");

        Assert.Equal(1, CountOf(body, "id=\"note-panel-heading\""));
        Assert.Contains("Add a scientific paper reference</h2>", body);
        Assert.DoesNotContain("Add a legislative reference", body);
        Assert.Contains("name=\"Input.NoteText\"", body);
        Assert.Contains("data-richtext-command=\"link\"", body);
        Assert.Contains("data-spellcheck-target=\"Input_NoteText\"", body);
        Assert.Contains("id=\"spell-check-dialog\"", body);
        Assert.Contains("/js/spell-check.js", body);
        Assert.Contains("Question references</legend>", body);
        Assert.Contains("id=\"Input_QuestionIds_0\" name=\"Input.QuestionIds\"", body);
        Assert.Contains("1.1: Is it endemic?", body);
        Assert.Contains("name=\"Input.Mode\" value=\"add\"", body);
        Assert.Contains("handler=Save", body);
        Assert.Contains("handler=TickAll", body);
        Assert.Contains("handler=UntickAll", body);
        Assert.Contains(">Tick all</button>", body);
        Assert.Contains(">Untick all</button>", body);
        Assert.Contains(">OK</button>", body);
        Assert.Contains(">Cancel</a>", body);
        Assert.DoesNotContain("checked=", body);
    }

    [Fact]
    public async Task EditProfileReferences_CarriesWhichKindAPanelIsFor_InEveryFormItPosts()
    {
        var body = await GetAsync("EditProfileReferences", Profile(), "?mode=add&type=legislative");
        var panel = body[body.IndexOf("id=\"note-panel-heading\"", StringComparison.Ordinal)..];

        Assert.Contains("Add a legislative reference</h2>", panel);
        Assert.Contains("<input type=\"hidden\" name=\"type\" value=\"legislative\" />", panel);
        Assert.DoesNotContain("value=\"scientific\"", panel);
        Assert.Contains($"name=\"section\" value=\"{SummarySectionId}\"", panel);
        Assert.Contains("name=\"scientific.sortColumn\" value=\"Reference\"", panel);
        Assert.Contains("name=\"legislative.sortDirection\" value=\"Ascending\"", panel);
    }

    [Fact]
    public async Task EditProfileReferences_ShowsTheSelectPanelOfTheKindNamed_ListingOnlyThatKindsMasterListNotesNotYetLinked()
    {
        var body = await GetAsync("EditProfileReferences", Profile(), "?mode=select&type=legislative");

        Assert.Contains("Select a legislative reference</h2>", body);
        Assert.Contains("Please select...", body);
        Assert.Contains($"<option value=\"{LegislativeMasterNoteId}\">Environmental Protection Act 1990.</option>", body);
        Assert.DoesNotContain($"<option value=\"{LegislativeNoteId}\"", body);
        Assert.DoesNotContain($"<option value=\"{ScientificMasterNoteId}\"", body);
        Assert.DoesNotContain("app-note-readonly", body);
    }

    [Fact]
    public async Task EditProfileReferences_ShowsTheChosenNoteInTheSelectPanel()
    {
        var body = await GetAsync("EditProfileReferences", Profile(), $"?mode=select&type=scientific&noteId={ScientificMasterNoteId}");

        Assert.Contains($"<option value=\"{ScientificMasterNoteId}\" selected=\"selected\">Another paper.</option>", body);
        Assert.Contains("<div class=\"app-note-readonly\">Another paper.</div>", body);
        Assert.Contains($"name=\"Input.NoteId\" value=\"{ScientificMasterNoteId}\"", body);
        Assert.Contains("name=\"Input.Mode\" value=\"select\"", body);
    }

    [Fact]
    public async Task EditProfileReferences_ShowsTheViewPanelOfTheKindNamed_WithTheLinkedQuestionTicked()
    {
        var body = await GetAsync("EditProfileReferences", Profile(), $"?type=legislative&noteId={LegislativeNoteId}");

        Assert.Contains("View a legislative reference</h2>", body);
        Assert.Contains("<div class=\"app-note-readonly\">Animal Health Act 1981.</div>", body);
        Assert.Contains("name=\"Input.Mode\" value=\"view\"", body);
        Assert.Matches("id=\"Input_QuestionIds_0\" name=\"Input.QuestionIds\" type=\"checkbox\" value=\"[^\"]+\" checked=\"checked\"", body);
    }

    [Fact]
    public async Task EditProfileReferences_BindsEachTablesPageSizeFromItsOwnQuerystringValues()
    {
        var body = await GetAsync("EditProfileReferences", Profile(), "?legislative.pageSize=50&legislative.sortColumn=QuestionReference&legislative.sortDirection=Descending");

        var scientific = body[body.IndexOf("id=\"scientific-PageSize\"", StringComparison.Ordinal)..body.IndexOf("id=\"legislative-PageSize\"", StringComparison.Ordinal)];
        var legislative = body[body.IndexOf("id=\"legislative-PageSize\"", StringComparison.Ordinal)..];

        Assert.Contains("<option value=\"10\" selected=\"selected\">10</option>", scientific);
        Assert.Contains("aria-sort=\"ascending\"", scientific);
        Assert.Contains("<option value=\"50\" selected=\"selected\">50</option>", legislative);
        Assert.Contains("aria-sort=\"descending\"", legislative);
    }

    // The pagination links reload this column in place, so it has to hold the reference type form, the table and the pagination.
    [Fact]
    public async Task Notes_MarksTheColumnBesideTheLeftNavigationAsAPagedRegion()
    {
        var body = await GetAsync("Notes", Profile());

        PagedRegionAssert.IsMarked(body, "notes-region");
    }

    [Fact]
    public async Task EditProfileFurtherInformation_RendersTheSourcesOfFurtherInformation()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile());

        Assert.Contains("OIE Terrestrial Manual.", body);
        Assert.DoesNotContain("A relevant paper.", body);
        PagedRegionAssert.IsMarked(body, "profile-further-information-panel");
    }

    [Fact]
    public async Task EditProfileFurtherInformation_ShowsTheAddAndSelectButtons_AboveTheSourcesTable()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile());

        Assert.Contains("Add a new source of further information:", body);
        Assert.Contains("Add<span class=\"govuk-visually-hidden\"> a new source of further information</span></a>", body);
        Assert.Contains("mode=add", body);
        Assert.Contains("Select a source of further information from the master list:", body);
        Assert.Contains("mode=select", body);
        Assert.Contains("Items per page:", body);
    }

    // The legacy page showed the Select button again after Add was cancelled, whatever the master list held, so it is never left out.
    [Fact]
    public async Task EditProfileFurtherInformation_ShowsTheSelectButton_WhateverTheMasterListHolds()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile(), masterListsHoldUnlinkedNotes: false);

        Assert.Contains("Select a source of further information from the master list:", body);
        Assert.Contains("Select<span class=\"govuk-visually-hidden\"> a source of further information from the master list</span></a>", body);
        Assert.Contains("mode=select", body);
    }

    [Fact]
    public async Task EditProfileFurtherInformation_ShowsTheSelectPanelWithAnEmptyDropDown_WhenTheMasterListHoldsNothingToSelect()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile(), "?mode=select", masterListsHoldUnlinkedNotes: false);
        var dropDown = body[body.IndexOf("id=\"NoteId\"", StringComparison.Ordinal)..];
        dropDown = dropDown[..dropDown.IndexOf("</select>", StringComparison.Ordinal)];

        Assert.Contains("Select a source of further information</h2>", body);
        Assert.Equal(1, CountOf(dropDown, "<option"));
        Assert.Contains("Please select...", dropDown);
        Assert.Contains("Question references</legend>", body);
        Assert.Contains("1.1: Is it endemic?", body);
        Assert.Contains(">Tick all</button>", body);
        Assert.Contains(">Untick all</button>", body);
        Assert.Contains(">OK</button>", body);
        Assert.Contains(">Cancel</a>", body);
    }

    // Legacy PageSizeList floated "Items per page:" to the right, above the grid.
    [Fact]
    public async Task EditProfileFurtherInformation_PutsItemsPerPageOnTheRight_AboveTheTable()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile());

        var form = body.IndexOf("<form method=\"get\" class=\"govuk-!-margin-top-3 app-items-per-page\">", StringComparison.Ordinal);
        var table = body.IndexOf("app-profile-note-table", StringComparison.Ordinal);

        Assert.True(form >= 0, "The Items per page form should be marked to sit on the right.");
        Assert.True(form < table, "Items per page should come above the table.");
        Assert.Contains("Items per page:", body[form..table]);
    }

    [Fact]
    public async Task EditProfileFurtherInformation_ShowsTheSourcesTable_WithSortableHeadersAndRowActions()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile());

        Assert.Contains("aria-sort=\"ascending\"", body);
        Assert.Contains(">Source of further information</a><span", body);
        Assert.Contains(">Question reference</a><span", body);
        Assert.Contains(">1.1</td>", body);
        Assert.Contains($"noteId={FurtherInformationNoteId}", body);
        Assert.Contains($"data-confirm-target=\"#delete-note-{FurtherInformationNoteId}\"", body);
        Assert.Contains("handler=Delete", body);
        Assert.Contains("name=\"lastUpdated\" value=\"AQIDBAUGBwg=\"", body);
        Assert.Contains("Are you sure you want to delete the association to this source of further information?", body);
        Assert.DoesNotContain("WAHIS database.", body);
    }

    [Fact]
    public async Task EditProfileFurtherInformation_ShowsTheLegacyEmptyMessage_WhenTheSectionHasNoSources()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile(), furtherInformationNotes: []);

        Assert.Contains("There are no sources of further information to display.", body);
        Assert.Contains("Add a new source of further information:", body);
        Assert.Contains("Select a source of further information from the master list:", body);
        Assert.DoesNotContain("app-profile-note-table", body);
        Assert.DoesNotContain("Items per page:", body);
    }

    [Fact]
    public async Task EditProfileFurtherInformation_HidesEveryEditingControl_WhenTheUserCannotEdit()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile(canEdit: false), "?mode=add");

        Assert.Contains("OIE Terrestrial Manual.", body);
        Assert.DoesNotContain("Add a new source of further information:", body);
        Assert.DoesNotContain("Select a source of further information from the master list:", body);
        Assert.DoesNotContain("handler=Delete", body);
        Assert.DoesNotContain("noteId=", body);
        Assert.DoesNotContain("name=\"Input.NoteText\"", body);
    }

    [Fact]
    public async Task EditProfileFurtherInformation_ShowsTheAddPanel_WithTheRichTextEditorAndTheSectionsQuestions()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile(), "?mode=add");

        Assert.Contains("Add a source of further information", body);
        Assert.Contains("name=\"Input.NoteText\"", body);
        Assert.Contains("data-richtext-command=\"link\"", body);
        Assert.Contains("data-spellcheck-target=\"Input_NoteText\"", body);
        Assert.Contains("id=\"spell-check-dialog\"", body);
        Assert.Contains("/js/spell-check.js", body);
        Assert.Contains("Question references</legend>", body);
        Assert.Contains("id=\"Input_QuestionIds_0\" name=\"Input.QuestionIds\"", body);
        Assert.Contains("1.1: Is it endemic?", body);
        Assert.Contains("name=\"Input.Mode\" value=\"add\"", body);
        Assert.Contains("handler=Save", body);
        Assert.Contains("handler=TickAll", body);
        Assert.Contains("handler=UntickAll", body);
        Assert.Contains("__RequestVerificationToken", body);
        Assert.Contains(">Tick all</button>", body);
        Assert.Contains(">Untick all</button>", body);
        Assert.Contains(">OK</button>", body);
        Assert.Contains(">Cancel</a>", body);
        Assert.DoesNotContain("checked=", body);
    }

    [Fact]
    public async Task EditProfileFurtherInformation_MakesOkTheDefaultButton_SoEnterDoesNotPressTickAll()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile(), "?mode=add");

        var hiddenDefault = body.IndexOf("<button type=\"submit\" hidden>OK</button>", StringComparison.Ordinal);
        var tickAll = body.IndexOf(">Tick all</button>", StringComparison.Ordinal);

        Assert.True(hiddenDefault >= 0, "The form should start with a hidden OK button.");
        Assert.True(hiddenDefault < tickAll, "The hidden OK button should come before Tick all.");
    }

    [Fact]
    public async Task EditProfileFurtherInformation_ShowsTheSelectPanel_ListingOnlyTheMasterListSourcesNotYetLinked()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile(), "?mode=select");

        Assert.Contains("Select a source of further information", body);
        Assert.Contains("name=\"noteId\"", body);
        Assert.Contains("Please select...", body);
        Assert.Contains($"<option value=\"{MasterListNoteId}\">WAHIS database.</option>", body);
        Assert.DoesNotContain($"<option value=\"{FurtherInformationNoteId}\"", body);
        Assert.DoesNotContain("app-note-readonly", body);
    }

    [Fact]
    public async Task EditProfileFurtherInformation_ShowsTheChosenSourceInTheSelectPanel()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile(), $"?mode=select&noteId={MasterListNoteId}");

        Assert.Contains($"<option value=\"{MasterListNoteId}\" selected=\"selected\">WAHIS database.</option>", body);
        Assert.Contains("<div class=\"app-note-readonly\">WAHIS database.</div>", body);
        Assert.Contains($"name=\"Input.NoteId\" value=\"{MasterListNoteId}\"", body);
        Assert.Contains("name=\"Input.Mode\" value=\"select\"", body);
    }

    [Fact]
    public async Task EditProfileFurtherInformation_ShowsTheViewPanel_WithTheLinkedQuestionTicked()
    {
        var body = await GetAsync("EditProfileFurtherInformation", Profile(), $"?noteId={FurtherInformationNoteId}");

        Assert.Contains("View a source of further information", body);
        Assert.Contains("<div class=\"app-note-readonly\">OIE Terrestrial Manual.</div>", body);
        Assert.Contains("name=\"Input.Mode\" value=\"view\"", body);
        Assert.Contains("name=\"Input.LastUpdated\" value=\"AQIDBAUGBwg=\"", body);
        Assert.Matches("id=\"Input_QuestionIds_0\" name=\"Input.QuestionIds\" type=\"checkbox\" value=\"[^\"]+\" checked=\"checked\"", body);
    }

    [Fact]
    public async Task EditProfileReviewComments_RendersTheComments()
    {
        var body = await GetAsync("EditProfileReviewComments", Profile());

        Assert.Contains("Check the &lt;dates&gt;", body);
        Assert.DoesNotContain("Check the <dates>", body);
        Assert.Contains("Jane Doe", body);
        Assert.Contains("Ref 7", body);
        Assert.Contains("11/09/26 13:14:15", body);
        Assert.Contains(">Date and time</th>", body);
        Assert.Contains(">Reviewer</th>", body);
        Assert.Contains($"commentId={ReviewCommentId}", body);
        Assert.Contains("Add a review comment:", body);
        Assert.Contains("Items per page:", body);
        PagedRegionAssert.IsMarked(body, "profile-review-comments-panel");
    }

    [Fact]
    public async Task EditProfileReviewComments_HidesTheAddButton_WhenTheUserCannotEdit()
    {
        var body = await GetAsync("EditProfileReviewComments", Profile(canEdit: false));

        Assert.DoesNotContain("Add a review comment:", body);
        Assert.Contains("Check the", body);
    }

    [Fact]
    public async Task EditProfileReviewComments_ShowsTheAddPanel_WithTheRichTextEditor()
    {
        var body = await GetAsync("EditProfileReviewComments", Profile(), "?mode=add");

        Assert.Contains("Add review comment", body);
        Assert.Contains("name=\"Input.Subject\"", body);
        Assert.Contains("name=\"Input.Reference\"", body);
        Assert.Contains("name=\"Input.CommentText\"", body);
        Assert.Contains("data-richtext-command=\"link\"", body);
        Assert.Contains("data-spellcheck-target=\"Input_CommentText\"", body);
        Assert.Contains("id=\"spell-check-dialog\"", body);
        Assert.Contains("/js/spell-check.js", body);
        Assert.Contains("handler=Save", body);
        Assert.Contains("__RequestVerificationToken", body);
        Assert.Contains(">OK</button>", body);
        Assert.Contains(">Cancel</a>", body);
    }

    [Fact]
    public async Task EditProfileReviewComments_ShowsTheViewPanel_WithSanitisedCommentAndTheActionButtons()
    {
        var body = await GetAsync("EditProfileReviewComments", Profile(), $"?commentId={ReviewCommentId}");

        Assert.Contains("View review comment", body);
        Assert.Contains("<a href=\"https://example.com\">review</a>", body);
        Assert.DoesNotContain("<script>alert(1)</script>", body);
        Assert.Contains(">Reply</a>", body);
        Assert.Contains(">Edit</a>", body);
        Assert.Contains("handler=Delete", body);
        Assert.Contains(">Close</a>", body);
        Assert.Contains("Are you sure you want to delete this review comment?", body);
    }

    [Fact]
    public async Task EditProfileReviewComments_ShowsTheEditPanel_PrefilledWithTheComment()
    {
        var body = await GetAsync("EditProfileReviewComments", Profile(), $"?mode=edit&commentId={ReviewCommentId}");

        Assert.Contains("Edit review comment", body);
        Assert.Contains("value=\"Ref 7\"", body);
        Assert.Contains("name=\"Input.LastUpdated\" value=\"AQIDBAUGBwg=\"", body);
    }

    // Legacy PageSizeList floated "Items per page:" to the right, above the grid.
    [Fact]
    public async Task EditProfileReviewComments_PutsItemsPerPageOnTheRight_AboveTheTable()
    {
        var body = await GetAsync("EditProfileReviewComments", Profile());

        var form = body.IndexOf("<form method=\"get\" class=\"govuk-!-margin-top-3 app-items-per-page\">", StringComparison.Ordinal);
        var table = body.IndexOf("<table", form, StringComparison.Ordinal);

        Assert.True(form >= 0, "The Items per page form should be marked to sit on the right.");
        Assert.Contains("Items per page:", body[form..table]);
    }

    // Legacy: the Add/Edit panel's OK and Cancel sat in a right-aligned div.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EditProfileReviewComments_PutsTheAddAndEditPanelsOkAndCancelOnTheRight(bool editing)
    {
        var body = await GetAsync("EditProfileReviewComments", Profile(), editing ? $"?mode=edit&commentId={ReviewCommentId}" : "?mode=add");

        Assert.Matches(
            "<div class=\"govuk-button-group app-button-group--right\">\\s*<button type=\"submit\" class=\"govuk-button\" data-module=\"govuk-button\">OK</button>\\s*<a class=\"govuk-button govuk-button--secondary\" href=\"[^\"]*\">Cancel</a>\\s*</div>",
            body);
    }

    // Legacy: the View panel's Reply, Edit, Delete and Close floated right.
    [Fact]
    public async Task EditProfileReviewComments_PutsTheViewPanelsButtonsOnTheRight()
    {
        var body = await GetAsync("EditProfileReviewComments", Profile(), $"?commentId={ReviewCommentId}");

        var buttons = body[body.IndexOf("<form method=\"post\" class=\"govuk-button-group app-button-group--right\"", StringComparison.Ordinal)..];
        buttons = buttons[..buttons.IndexOf("</form>", StringComparison.Ordinal)];

        Assert.Contains(">Reply</a>", buttons);
        Assert.Contains(">Edit</a>", buttons);
        Assert.Contains(">Delete</button>", buttons);
        Assert.Contains(">Close</a>", buttons);
    }

    [Fact]
    public async Task EditProfileContributions_RendersTheContributions_UnderTheLegacyHeadings_InTheLegacyOrder()
    {
        var body = await GetAsync("EditProfileContributions", Profile());

        Assert.Contains("John Smith", body);
        Assert.Contains("jsmith", body);
        Assert.Contains("11/09/26 13:14:15", body);

        var username = body.IndexOf(">Username</a><span", StringComparison.Ordinal);
        var fullName = body.IndexOf(">Full name</a><span", StringComparison.Ordinal);
        var organisation = body.IndexOf(">Organisation</a><span", StringComparison.Ordinal);
        var dateAndTime = body.IndexOf(">Contribution date and time</a><span", StringComparison.Ordinal);

        Assert.True(username >= 0 && username < fullName && fullName < organisation && organisation < dateAndTime, "The headings should be Username, Full name, Organisation, then Contribution date and time.");
        Assert.DoesNotContain("Last contribution date", body);
        Assert.DoesNotContain(">Name</th>", body);
        Assert.True(body.IndexOf("jsmith", dateAndTime, StringComparison.Ordinal) < body.IndexOf("John Smith", dateAndTime, StringComparison.Ordinal), "A row should read Username, Full name, ...");
    }

    // Legacy PaginatorPageSize: "Items per page:" floated right above the grid, which sorts newest first and pages.
    [Fact]
    public async Task EditProfileContributions_PutsItemsPerPageOnTheRight_AboveTheSortableTable()
    {
        var body = await GetAsync("EditProfileContributions", Profile());

        var form = body.IndexOf("<form method=\"get\" class=\"govuk-!-margin-top-3 app-items-per-page\">", StringComparison.Ordinal);
        var table = body.IndexOf("<table", form, StringComparison.Ordinal);

        Assert.True(form >= 0, "The Items per page form should be marked to sit on the right.");
        Assert.Contains("Items per page:", body[form..table]);
        Assert.Contains("id=\"PageSize\" name=\"pageSize\"", body);
        Assert.Contains("<option value=\"10\" selected=\"selected\">10</option>", body);
        Assert.Contains("name=\"sortColumn\" value=\"LastContributionDate\"", body);
        Assert.Contains("name=\"sortDirection\" value=\"Descending\"", body);
        Assert.Contains("aria-sort=\"descending\"", body);
        Assert.Contains("sortColumn=UserName&amp;sortDirection=Ascending", body);
        PagedRegionAssert.IsMarked(body, "profile-contributions-panel");
    }

    [Fact]
    public async Task EditProfileContributions_ShowsTheLegacyEmptyMessage_AndItemsPerPage_WhenThereAreNoContributions()
    {
        var body = await GetAsync("EditProfileContributions", Profile(), contributions: []);

        Assert.Contains("There are no contributions to display.", body);
        Assert.Contains("Items per page:", body);
        Assert.DoesNotContain("<table", body);
    }

    [Fact]
    public async Task EditProfileContributions_PagesTheTable_KeepingTheSortAndThePageSize()
    {
        var contributions = Enumerable.Range(1, 12)
            .Select(index => new ProfileSectionContributionDto { UserName = $"user{index:00}", FullName = $"User {index:00}", OrganisationName = "APHA", LastContributionDate = new DateTime(2026, 9, index) })
            .ToList();

        var body = await GetAsync("EditProfileContributions", Profile(), "?pageNumber=2&sortColumn=UserName&sortDirection=Ascending", contributions: contributions);

        Assert.Contains("user11", body);
        Assert.Contains("user12", body);
        Assert.DoesNotContain("user10", body);
        Assert.Contains("aria-sort=\"ascending\"", body);
        Assert.Contains("aria-label=\"Contribution pages\"", body);
        Assert.Contains("pageNumber=1&amp;pageSize=10&amp;sortColumn=UserName&amp;sortDirection=Ascending", body);
    }

    [Theory]
    [InlineData("EditProfileReviewComments")]
    [InlineData("EditProfileContributions")]
    [InlineData("EditProfileAllRevisionDates")]
    public async Task RestrictedTabPages_ReturnNotFound_WhenTheUserCannotViewThem(string page)
    {
        var response = await SendAsync(page, Profile(canViewTabs: false));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task EditProfileAllRevisionDates_RendersTheLegacyLayout_WithSaveAtTheTopAndBottom_WhenEditable()
    {
        var body = await GetAsync("EditProfileAllRevisionDates", Profile());

        Assert.Contains("Set For All Sections:", body);
        Assert.Contains("Author review status:", body);
        Assert.Contains("Next VA review:", body);
        Assert.Contains("Next policy review:", body);
        Assert.Contains("1. Summary", body);
        Assert.Contains("Author review frequency:", body);
        Assert.Contains("Please select...", body);
        Assert.Contains($"name=\"rev_{SummarySectionId:N}_LastUpdated\" value=\"AQIDBAUGBwg=\"", body);
        Assert.Contains("value=\"1 January 2027\"", body);
        Assert.Equal(2, CountOf(body, "handler=SaveRevisionDates"));
        Assert.Contains("revision-dates.js", body);
        Assert.Contains("/js/date-picker.js", body);
        Assert.Equal(6, CountOf(body, "data-module=\"app-date-picker\""));
        Assert.Contains("data-module=\"app-date-picker\" data-date-picker-label=\"Choose next author review date for all sections\"", body);
        Assert.Contains("data-module=\"app-date-picker\" data-date-picker-label=\"Choose next VA review date for 1. Summary\"", body);
    }

    [Fact]
    public async Task EditProfileAllRevisionDates_ShowsTheValuesAsText_WithNoSaveOrSetForAll_WhenReadOnly()
    {
        var body = await GetAsync("EditProfileAllRevisionDates", Profile(canEdit: false));

        Assert.DoesNotContain("Set For All Sections:", body);
        Assert.DoesNotContain("handler=SaveRevisionDates", body);
        Assert.Contains("app-revision-dates-readonly", body);
        Assert.Contains("Every year", body);
        Assert.Contains("Complete", body);
        Assert.Contains("1 January 2027", body);
        Assert.DoesNotContain("data-module=\"app-date-picker\"", body);
        Assert.DoesNotContain("<select", body);
    }

    // The legacy SectionPagination floated Previous to the left and Next to the right of the section, on every tab.
    [Theory]
    [InlineData("EditProfileQuestions")]
    [InlineData("EditProfileReferences")]
    [InlineData("EditProfileFurtherInformation")]
    [InlineData("EditProfileReviewComments")]
    [InlineData("EditProfileContributions")]
    [InlineData("EditProfileAllRevisionDates")]
    public async Task TabPages_PutThePreviousAndNextLinksInTheCornersOfTheSection(string page)
    {
        var body = await GetAsync(page, Profile());

        var wrapper = body.IndexOf("<div class=\"app-section-pagination\">", StringComparison.Ordinal);

        Assert.True(wrapper >= 0, "The pagination should sit in the wrapper that spreads Previous and Next to the corners.");
        Assert.True(body.IndexOf("<nav class=\"govuk-pagination govuk-pagination--block", wrapper, StringComparison.Ordinal) > wrapper);
    }

    // Only the Questions tab of the legacy page had this paragraph, under the pagination.
    [Fact]
    public async Task EditProfileQuestions_ShowsTheStaticContentStatement_UnderThePagination()
    {
        var body = await GetAsync("EditProfileQuestions", Profile());

        var pagination = body.IndexOf("aria-label=\"Section pagination\"", StringComparison.Ordinal);
        var statement = body.IndexOf(StaticContentStatement, StringComparison.Ordinal);

        Assert.True(pagination >= 0);
        Assert.True(statement > pagination, "The statement should follow the pagination.");
    }

    [Theory]
    [InlineData("EditProfileReferences")]
    [InlineData("EditProfileFurtherInformation")]
    [InlineData("EditProfileReviewComments")]
    [InlineData("EditProfileContributions")]
    [InlineData("EditProfileAllRevisionDates")]
    public async Task OtherTabPages_DoNotShowTheStaticContentStatement(string page)
    {
        var body = await GetAsync(page, Profile());

        Assert.DoesNotContain("constitutes static information", body);
    }

    private const string StaticContentStatement =
        "The content in a number of questions constitutes static information, or is no longer deemed critical, and, to minimise the "
        + "resource requirements of D2R2, is not scheduled to be updated. Please see the D2R2 quality statement for a list of these questions.";

    private static int CountOf(string text, string value)
    {
        var count = 0;
        var index = text.IndexOf(value, StringComparison.Ordinal);

        while (index >= 0)
        {
            count++;
            index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal);
        }

        return count;
    }
}
