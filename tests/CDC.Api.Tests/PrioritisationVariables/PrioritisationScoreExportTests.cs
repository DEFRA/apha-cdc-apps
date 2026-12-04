using CDC.Api.Domain.Common;
using CDC.Api.Domain.Entities;
using CDC.Api.Features.DiseaseRanking.Interfaces;
using CDC.Api.Features.PrioritisationVariables;
using CDC.Api.Features.PrioritisationVariables.Commands;
using CDC.Api.Features.PrioritisationVariables.Interfaces;
using CDC.Api.Features.PrioritisationVariables.Queries;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using DocumentFormat.OpenXml.Validation;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CDC.Api.Tests.PrioritisationVariables;

public class PrioritisationScoreExportTests
{
    private static readonly Guid WelfareId = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid OtherCategoryId = Guid.Parse("10000000-0000-0000-0000-000000000002");
    private static readonly Guid CommonQuestionId = Guid.Parse("20000000-0000-0000-0000-000000000001");
    private static readonly Guid WelfareQuestionId = Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid ProfileId = Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static readonly Guid PublishedVersionId = Guid.Parse("40000000-0000-0000-0000-000000000001");
    private static readonly Guid ScenarioVersionId = Guid.Parse("40000000-0000-0000-0000-000000000002");
    private static readonly Guid CattleId = Guid.Parse("50000000-0000-0000-0000-000000000001");

    private readonly Mock<IPrioritisationVariablesRepository> repository = new(MockBehavior.Strict);
    private readonly Mock<IDiseaseRankingRepository> rankingRepository = new(MockBehavior.Strict);

    [Fact]
    public async Task PrioritiseDraftProfilesCommandHandler_RecalculatesTheDraftProfiles()
    {
        repository.Setup(repo => repo.PrioritiseDraftProfilesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(3);

        var result = await new PrioritiseDraftProfilesCommandHandler(repository.Object, NullLogger<PrioritiseDraftProfilesCommandHandler>.Instance)
            .Handle(new PrioritiseDraftProfilesCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        repository.Verify(repo => repo.PrioritiseDraftProfilesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RecalculatePrioritisationScoresCommandHandler_RecalculatesTheScores()
    {
        repository.Setup(repo => repo.RecalculatePrioritisationScoresAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var result = await new RecalculatePrioritisationScoresCommandHandler(repository.Object, NullLogger<RecalculatePrioritisationScoresCommandHandler>.Instance)
            .Handle(new RecalculatePrioritisationScoresCommand(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        repository.Verify(repo => repo.RecalculatePrioritisationScoresAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ExportCategoryScoreData_WritesTheLegacyColumnsAndOneRowPerVersionAndSpecies()
    {
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(CreateScoreData());

        var result = await CreateHandler().Handle(new ExportCategoryScoreDataQuery(WelfareId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Welfare.xlsx");
        var rows = ReadRows(result.Value.Content);
        rows.Should().HaveCount(3);
        rows[0].Should().Equal(
            "Disease / Issue", "Version number", "Profiled species", "Published / Draft", "Profile status", "Standard / Scenario",
            "Zoonotic (2.1)", "Welfare impact (6.1)", "Weighted score for 6.1", "Normalised score");
        rows[1].Should().Equal("Bovine TB", "v1.0", "Cattle", "Published", "Live", "Standard", "Yes", "High", "30", "75");
        rows[2].Should().Equal("Bovine TB (Vaccination)", "v0.1", "Cattle", "Draft", "Live", "Scenario", "", "", "", "");
    }

    [Fact]
    public async Task ExportCategoryScoreData_ColoursEveryHeaderWithTheCategoryColour()
    {
        var data = CreateScoreData() with { Categories = [new ScoreDataCategory(WelfareId, "Post mitigation risk")] };
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(data);

        var result = await CreateHandler().Handle(new ExportCategoryScoreDataQuery(WelfareId), CancellationToken.None);

        var headers = ReadHeaderFormats(result.Value.Content);
        headers.Should().OnlyContain(format => format.Fill == "FF000000" && format.Font == "FFFFFFFF" && format.Bold);
    }

    [Fact]
    public async Task ExportCategoryScoreData_ReturnsNotFound_ForAnUnknownCategory()
    {
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(CreateScoreData());

        var result = await CreateHandler().Handle(new ExportCategoryScoreDataQuery(Guid.NewGuid()), CancellationToken.None);

        result.Status.Should().Be(ResultStatus.NotFound);
    }

    [Fact]
    public async Task ExportNormalisedScores_RanksStandardVersionsOnlyAndLeavesUnrankedCategoriesBlank()
    {
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(CreateScoreData());
        rankingRepository.Setup(repo => repo.GetRankedProfilesAsync(null, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new RankedProfile
            {
                ProfileId = ProfileId,
                SpeciesId = CattleId,
                ProfileTitle = "Bovine TB",
                SpeciesName = "Cattle",
                IsExotic = false,
                IsAwaitingValidation = false,
                AnimalWelfareRank = 75,
                AnimalWelfareProfileVersionId = PublishedVersionId
            }
        ]);

        var result = await CreateHandler().Handle(new ExportNormalisedScoresQuery(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("NormalisedScoreSummary.xlsx");
        var rows = ReadRows(result.Value.Content);
        string.Join("|", rows[0]).Should().Contain("Welfare normalised score|Welfare rank|Other normalised score|Other rank");
        rows[1].TakeLast(6).Should().Equal("75", "1", "", "", "1", "1");
        rows[2].TakeLast(6).Should().Equal("", "", "", "", "", "");
    }

    [Fact]
    public async Task ExportNormalisedScores_ColoursTheHeadersByCategoryAndKeepsTheTotalsGrey()
    {
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(CreateScoreData());
        rankingRepository.Setup(repo => repo.GetRankedProfilesAsync(null, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var result = await CreateHandler().Handle(new ExportNormalisedScoresQuery(), CancellationToken.None);

        var colours = ReadHeaderFormats(result.Value.Content).Select(format => format.Fill).ToList();
        const string green = "FFC1FFC1";
        const string olive = "FF666600";
        const string grey = "FFC8C8C8";
        colours.Should().Equal([.. Enumerable.Repeat(grey, 7), green, green, olive, olive, grey, grey]);
    }

    [Fact]
    public async Task Export_StoresFormulaLookingCellsAsPlainTextAndStripsMarkup()
    {
        var data = CreateScoreData() with
        {
            Profiles = [new ScoreDataProfile(ProfileId, "=HYPERLINK(\"x\") <i>TB</i> &amp;", "Live")]
        };
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(data);

        var result = await CreateHandler().Handle(new ExportCategoryScoreDataQuery(WelfareId), CancellationToken.None);

        ReadRows(result.Value.Content)[1][0].Should().Be("=HYPERLINK(\"x\") TB &");
        ReadCell(result.Value.Content, "A2", cell => cell.CellFormula).Should().BeNull();
        ReadCell(result.Value.Content, "A2", cell => cell.DataType!.Value).Should().Be(CellValues.InlineString);
    }

    [Fact]
    public async Task Export_KeepsItalicsAndDropsOtherMarkup_InTitles()
    {
        var data = CreateScoreData() with
        {
            Profiles = [new ScoreDataProfile(ProfileId, "Bovine <em>Brucella</em> <b>abortus</b> &amp; <script>x</script>", "Live")]
        };
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(data);

        var result = await CreateHandler().Handle(new ExportCategoryScoreDataQuery(WelfareId), CancellationToken.None);

        ReadRows(result.Value.Content)[1][0].Should().Be("Bovine Brucella abortus & x");
        var italic = ReadCell(result.Value.Content, "A2", cell => cell.InlineString!.Elements<Run>()
            .Where(run => run.RunProperties?.GetFirstChild<Italic>() is not null)
            .Select(run => run.Text!.Text)
            .ToList());
        italic.Should().Equal("Brucella");
    }

    [Fact]
    public async Task Export_BottomAlignsEveryCellAsTheLegacyTableCellsWere()
    {
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(CreateScoreData());

        var result = await CreateHandler().Handle(new ExportCategoryScoreDataQuery(WelfareId), CancellationToken.None);

        using var document = OpenWorkbook(result.Value.Content);
        var formats = document.WorkbookPart!.WorkbookStylesPart!.Stylesheet!.CellFormats!.Elements<CellFormat>().ToList();
        var cells = ReadWorksheet(document).Descendants<Cell>().ToList();
        cells.Should().NotBeEmpty();
        cells.Should().OnlyContain(cell => formats[(int)cell.StyleIndex!.Value].Alignment!.Vertical!.Value == VerticalAlignmentValues.Bottom);
    }

    [Fact]
    public async Task Export_ProducesAWorkbookExcelOpensWithoutAFormatWarning()
    {
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(CreateScoreData());

        var result = await CreateHandler().Handle(new ExportCategoryScoreDataQuery(WelfareId), CancellationToken.None);

        // An .xlsx file is a zip package, which starts with "PK"; the legacy export was an HTML page behind an .xls name.
        result.Value.Content.Take(2).Should().Equal((byte)'P', (byte)'K');
        result.Value.FileName.Should().EndWith(".xlsx");
        ReadCell(result.Value.Content, "A1", cell => cell.InlineString!.InnerText).Should().Be("Disease / Issue");
    }

    [Fact]
    public async Task Export_ProducesAWorkbookThatPassesTheOpenXmlSchemaValidation()
    {
        var data = CreateScoreData() with
        {
            Profiles = [new ScoreDataProfile(ProfileId, "Bovine <i>TB</i>", "Live")]
        };
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(data);
        rankingRepository.Setup(repo => repo.GetRankedProfilesAsync(null, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var category = await CreateHandler().Handle(new ExportCategoryScoreDataQuery(WelfareId), CancellationToken.None);
        var summary = await CreateHandler().Handle(new ExportNormalisedScoresQuery(), CancellationToken.None);

        // A schema error is what makes Excel offer to "repair" a file, which is the same kind of warning this export had before.
        foreach (var content in new[] { category.Value.Content, summary.Value.Content })
        {
            using var document = OpenWorkbook(content);
            new OpenXmlValidator(FileFormatVersions.Office2019).Validate(document)
                .Select(error => $"{error.Path?.XPath}: {error.Description}")
                .Should().BeEmpty();
        }
    }

    [Fact]
    public async Task Export_DropsCharactersXmlCannotHold_AndCapsTextAtTheExcelCellLimit()
    {
        var data = CreateScoreData() with
        {
            Profiles = [new ScoreDataProfile(ProfileId, "Bovine\u0001 TB", "Live")],
            CommonAnswers = [new ScoreDataCommonAnswer(CommonQuestionId, PublishedVersionId, new string('x', 40000))]
        };
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(data);

        var result = await CreateHandler().Handle(new ExportCategoryScoreDataQuery(WelfareId), CancellationToken.None);

        var rows = ReadRows(result.Value.Content);
        rows[1][0].Should().Be("Bovine TB");
        rows[1][6].Should().HaveLength(32767);
    }

    [Fact]
    public async Task ExportNormalisedScores_GivesTheTwoCombinedRankingColumnsTheWiderLegacyWidthAndANote()
    {
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(CreateScoreData());
        rankingRepository.Setup(repo => repo.GetRankedProfilesAsync(null, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var result = await CreateHandler().Handle(new ExportNormalisedScoresQuery(), CancellationToken.None);

        using var document = OpenWorkbook(result.Value.Content);
        var columns = ReadWorksheet(document).GetFirstChild<Columns>()!.Elements<Column>().ToList();
        columns.Take(columns.Count - 2).Should().OnlyContain(column => column.Width!.Value == 10.71);
        columns.TakeLast(2).Should().OnlyContain(column => column.Width!.Value == 16.43);
        ReadCell(result.Value.Content, "M1", cell => cell.InlineString!.InnerText).Should().Contain("(calculated by adding scores");
    }

    [Fact]
    public async Task ExportNormalisedScores_RanksEveryKnownCategoryAndLeavesOthersBlank()
    {
        var data = CreateScoreData() with
        {
            Categories =
            [
                new ScoreDataCategory(Guid.NewGuid(), "International trade"),
                new ScoreDataCategory(Guid.NewGuid(), "Public health"),
                new ScoreDataCategory(Guid.NewGuid(), "Welfare"),
                new ScoreDataCategory(Guid.NewGuid(), "Wider society"),
                new ScoreDataCategory(Guid.NewGuid(), "Post mitigation risk"),
                new ScoreDataCategory(Guid.NewGuid(), "Unmapped")
            ]
        };
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(data);
        rankingRepository.Setup(repo => repo.GetRankedProfilesAsync(null, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new RankedProfile
            {
                ProfileId = ProfileId,
                SpeciesId = CattleId,
                ProfileTitle = "Bovine TB",
                SpeciesName = "Cattle",
                IsExotic = false,
                IsAwaitingValidation = false,
                InternationalTradeRank = 10,
                InternationalTradeProfileVersionId = PublishedVersionId,
                PublicHealthRank = 20,
                PublicHealthProfileVersionId = PublishedVersionId,
                AnimalWelfareRank = 30,
                AnimalWelfareProfileVersionId = PublishedVersionId,
                WiderSocietyRank = 40,
                WiderSocietyProfileVersionId = PublishedVersionId,
                RiskRank = 50,
                RiskProfileVersionId = PublishedVersionId
            }
        ]);

        var result = await CreateHandler().Handle(new ExportNormalisedScoresQuery(), CancellationToken.None);

        var rows = ReadRows(result.Value.Content);
        rows[1].Skip(6 + 1).Take(12).Should().Equal("", "1", "", "1", "", "1", "", "1", "", "1", "", "");
    }

    [Fact]
    public async Task ExportCategoryScoreData_UsesADefaultFileName_WhenTheCategoryNameHasNoSafeCharacters()
    {
        var data = CreateScoreData() with { Categories = [new ScoreDataCategory(WelfareId, "***")] };
        repository.Setup(repo => repo.GetScoreDataAsync(It.IsAny<CancellationToken>())).ReturnsAsync(data);

        var result = await CreateHandler().Handle(new ExportCategoryScoreDataQuery(WelfareId), CancellationToken.None);

        result.Value.FileName.Should().Be("ScoreData.xlsx");
    }

    private ExportPrioritisationScoresQueryHandler CreateHandler() => new(repository.Object, rankingRepository.Object);

    private static SpreadsheetDocument OpenWorkbook(byte[] content) => SpreadsheetDocument.Open(new MemoryStream(content), false);

    private static Worksheet ReadWorksheet(SpreadsheetDocument document) => document.WorkbookPart!.WorksheetParts.First().Worksheet!;

    private static T ReadCell<T>(byte[] content, string reference, Func<Cell, T> read)
    {
        using var document = OpenWorkbook(content);

        return read(ReadWorksheet(document).Descendants<Cell>().Single(cell => cell.CellReference?.Value == reference));
    }

    private sealed record HeaderFormat(string Fill, string Font, bool Bold);

    private static List<HeaderFormat> ReadHeaderFormats(byte[] content)
    {
        using var document = OpenWorkbook(content);
        var stylesheet = document.WorkbookPart!.WorkbookStylesPart!.Stylesheet!;
        var formats = stylesheet.CellFormats!.Elements<CellFormat>().ToList();
        var fills = stylesheet.Fills!.Elements<Fill>().ToList();
        var fonts = stylesheet.Fonts!.Elements<Font>().ToList();
        var headerRow = ReadWorksheet(document).GetFirstChild<SheetData>()!.Elements<Row>().First();

        return
        [
            .. headerRow.Elements<Cell>().Select(cell =>
            {
                var format = formats[(int)cell.StyleIndex!.Value];
                var font = fonts[(int)format.FontId!.Value];

                return new HeaderFormat(
                    fills[(int)format.FillId!.Value].PatternFill!.ForegroundColor!.Rgb!.Value!,
                    font.Color!.Rgb!.Value!,
                    font.Bold is not null);
            })
        ];
    }

    private static List<List<string>> ReadRows(byte[] content)
    {
        using var document = OpenWorkbook(content);

        return
        [
            .. ReadWorksheet(document).GetFirstChild<SheetData>()!.Elements<Row>()
                .Select(row => row.Elements<Cell>().Select(cell => cell.InlineString?.InnerText ?? string.Empty).ToList())
        ];
    }

    private static PrioritisationScoreData CreateScoreData() => new()
    {
        CommonQuestions = [new ScoreDataCommonQuestion(CommonQuestionId, "2.1", "Zoonotic")],
        Categories = [new ScoreDataCategory(WelfareId, "Welfare"), new ScoreDataCategory(OtherCategoryId, "Other")],
        PrioritisationQuestions = [new ScoreDataPrioritisationQuestion(WelfareQuestionId, WelfareId, "6.1", "Welfare impact", IsPerSpecies: true)],
        Profiles = [new ScoreDataProfile(ProfileId, "Bovine TB", "Live")],
        ProfileVersions =
        [
            new ScoreDataProfileVersion(PublishedVersionId, ProfileId, "Current situation", "v1.0", "Published", IsScenario: false),
            new ScoreDataProfileVersion(ScenarioVersionId, ProfileId, "Vaccination", "v0.1", "Draft", IsScenario: true)
        ],
        ProfiledSpecies =
        [
            new ScoreDataProfiledSpecies(CattleId, PublishedVersionId, "Cattle"),
            new ScoreDataProfiledSpecies(CattleId, ScenarioVersionId, "Cattle")
        ],
        CommonAnswers = [new ScoreDataCommonAnswer(CommonQuestionId, PublishedVersionId, "Yes")],
        PrioritisationAnswers = [new ScoreDataPrioritisationAnswer(WelfareQuestionId, PublishedVersionId, CattleId, "High", Score: 3, Weighting: 10)],
        NormalisedScores = [new ScoreDataNormalisedScore(PublishedVersionId, CattleId, WelfareId, Score: 30, Rank: 75)]
    };
}
