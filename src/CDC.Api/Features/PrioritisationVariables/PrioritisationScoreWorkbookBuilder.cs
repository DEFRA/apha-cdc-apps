using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using CDC.Api.Domain.Entities;
using CDC.Api.Features.DiseaseRanking;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace CDC.Api.Features.PrioritisationVariables;

/// <summary>
/// Builds the "Export score data" and "Export normalised scores (all categories)" Excel files. Ports the legacy
/// <c>MaintainPrioritisationVariables.BuildScoreDataTable</c> and <c>BuildSummaryDataTable</c>, which wrote the same
/// columns, rows and category header colours. The legacy page served an HTML table named .xls, which current Excel
/// opens only after a "file format and extension don't match" warning, so these are real .xlsx workbooks.
/// </summary>
internal static partial class PrioritisationScoreWorkbookBuilder
{
    /// <summary>The content type of an .xlsx workbook.</summary>
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>The summary export's file name.</summary>
    public const string NormalisedScoresFileName = "NormalisedScoreSummary.xlsx";

    private const string General = "general";
    private const string PostMitigationRisk = "post mitigation risk";

    // Excel stores at most this many characters in a cell and reports a damaged file for more.
    private const int MaxCellLength = 32767;

    // Legacy cell widths, in pixels.
    private const double CellWidth = 80;
    private const double TotalCellWidth = 120;

    // Font sizes in points; sizes are compared within a tolerance, not exactly.
    private const double BodyFontSize = 10;
    private const double NoteFontSize = 9;
    private const double FontSizeTolerance = 0.01;

    private const string CombinedRfiTitle = "Ranking of combined RFI scores ";

    private const string CombinedRfiNote =
        "(calculated by adding scores for public health, welfare, wider society and international trade and then ranking this overall total)";

    private const string CombinedRfiPlusRiskTitle = "Ranking of combined RFI scores plus post mitigation risk score ";

    private const string CombinedRfiPlusRiskNote =
        "(calculated by adding scores for public health, welfare, wider society, international trade and post mitigation risk and then ranking this overall total)";

    private static readonly string[] ProfileHeaders =
        ["Disease / Issue", "Version number", "Profiled species", "Published / Draft", "Profile status", "Standard / Scenario"];

    /// <summary>Builds the score data for one category, or returns <see langword="null"/> when the category does not exist.</summary>
    /// <param name="data">The score data.</param>
    /// <param name="categoryId">The category to export.</param>
    /// <returns>The Excel file, or <see langword="null"/>.</returns>
    public static PrioritisationWorkbookExport? BuildCategoryScoreData(PrioritisationScoreData data, Guid categoryId)
    {
        var category = data.Categories.FirstOrDefault(candidate => candidate.Id == categoryId);

        if (category is null)
        {
            return null;
        }

        var questions = data.PrioritisationQuestions.Where(question => question.CategoryId == categoryId).ToList();
        var style = category.Name.ToLowerInvariant();
        var rows = new List<List<string>>();

        var header = ProfileHeaders.Select(text => new HeaderCell(text, style)).ToList();
        header.AddRange(data.CommonQuestions.Select(question => new HeaderCell(QuestionHeader(question.Name, question.DisplayQuestionNumber), style)));

        foreach (var question in questions)
        {
            header.Add(new HeaderCell(QuestionHeader(question.Name, question.DisplayQuestionNumber), style));
            header.Add(new HeaderCell($"Weighted score for {question.DisplayQuestionNumber}", style));
        }

        header.Add(new HeaderCell("Normalised score", style));

        foreach (var row in BuildRows(data))
        {
            var cells = BuildProfileCells(data, row);

            foreach (var question in questions)
            {
                var speciesId = question.IsPerSpecies ? row.SpeciesId : Guid.Empty;
                var answer = data.PrioritisationAnswers.FirstOrDefault(candidate =>
                    candidate.QuestionId == question.Id && candidate.ProfileVersionId == row.Version.Id && candidate.SpeciesId == speciesId);

                cells.Add(answer?.Answer ?? string.Empty);
                cells.Add(answer is null ? string.Empty : Format(answer.WeightedScore));
            }

            cells.Add(FormatNormalisedScore(data, row, categoryId));
            rows.Add(cells);
        }

        return new PrioritisationWorkbookExport(BuildFileName(category.Name), WriteWorkbook(header, rows));
    }

    /// <summary>Builds the normalised score and rank of every category, plus the combined RFI rankings.</summary>
    /// <param name="data">The score data.</param>
    /// <param name="rankedProfiles">Every ranked profile, as read for the disease ranking reports.</param>
    /// <returns>The Excel file.</returns>
    public static PrioritisationWorkbookExport BuildNormalisedScores(PrioritisationScoreData data, IReadOnlyList<RankedProfile> rankedProfiles)
    {
        var rows = new List<List<string>>();

        var header = ProfileHeaders.Select(text => new HeaderCell(text, General)).ToList();
        header.AddRange(data.CommonQuestions.Select(question => new HeaderCell(QuestionHeader(question.Name, question.DisplayQuestionNumber), General)));

        foreach (var categoryName in data.Categories.Select(category => category.Name))
        {
            header.Add(new HeaderCell($"{categoryName} normalised score", categoryName.ToLowerInvariant()));
            header.Add(new HeaderCell($"{categoryName} rank", categoryName.ToLowerInvariant()));
        }

        header.Add(new HeaderCell(CombinedRfiTitle, General, CombinedRfiNote, TotalCellWidth));
        header.Add(new HeaderCell(CombinedRfiPlusRiskTitle, General, CombinedRfiPlusRiskNote, TotalCellWidth));

        var categoryRanks = data.Categories.ToDictionary(category => category.Id, category => BuildCategoryRanks(category.Name, rankedProfiles));
        var totalRanks = BuildTotalRanks(rankedProfiles, RankCategory.Total);
        var totalIncludingRiskRanks = BuildTotalRanks(rankedProfiles, RankCategory.TotalIncludingRisk);

        foreach (var row in BuildRows(data))
        {
            var cells = BuildProfileCells(data, row);

            foreach (var categoryId in data.Categories.Select(category => category.Id))
            {
                cells.Add(FormatNormalisedScore(data, row, categoryId));

                // Scenarios are never ranked, and the legacy rank lists only cover the reasons for intervention and risk.
                var ranks = categoryRanks[categoryId];
                cells.Add(!row.Version.IsScenario && ranks is not null
                    ? FormatRank(ranks.GetValueOrDefault((row.Version.Id, row.SpeciesId)))
                    : string.Empty);
            }

            cells.Add(row.Version.IsScenario ? string.Empty : FormatRank(totalRanks.GetValueOrDefault((row.ProfileId, row.SpeciesId))));
            cells.Add(row.Version.IsScenario ? string.Empty : FormatRank(totalIncludingRiskRanks.GetValueOrDefault((row.ProfileId, row.SpeciesId))));
            rows.Add(cells);
        }

        return new PrioritisationWorkbookExport(NormalisedScoresFileName, WriteWorkbook(header, rows));
    }

    /// <summary>
    /// One row per profile, profiled species and version holding that species - the legacy
    /// <c>GetProfileSpeciesList</c> / <c>GetProfileVersionListBySpeciesId</c> loops.
    /// </summary>
    private static IEnumerable<ExportRow> BuildRows(PrioritisationScoreData data)
    {
        foreach (var profile in data.Profiles)
        {
            var versions = data.ProfileVersions.Where(version => version.ProfileId == profile.Id).ToList();
            var speciesByVersion = versions.ToDictionary(
                version => version.Id,
                version => data.ProfiledSpecies.Where(species => species.ProfileVersionId == version.Id).ToList());
            var speciesIds = versions.SelectMany(version => speciesByVersion[version.Id]).Select(species => species.SpeciesId).Distinct();

            foreach (var speciesId in speciesIds)
            {
                foreach (var version in versions)
                {
                    var species = speciesByVersion[version.Id].FirstOrDefault(candidate => candidate.SpeciesId == speciesId);

                    if (species is not null)
                    {
                        yield return new ExportRow(profile, version, speciesId, species.Name);
                    }
                }
            }
        }
    }

    private static List<string> BuildProfileCells(PrioritisationScoreData data, ExportRow row)
    {
        var cells = new List<string>
        {
            row.Version.IsScenario ? $"{row.Profile.Title} ({row.Version.ScenarioTitle})" : row.Profile.Title,
            row.Version.DisplayVersionNumber,
            row.SpeciesName,
            row.Version.State,
            row.Profile.StatusName,
            row.Version.IsScenario ? "Scenario" : "Standard"
        };

        foreach (var question in data.CommonQuestions)
        {
            var answer = data.CommonAnswers.FirstOrDefault(candidate =>
                candidate.QuestionId == question.Id && candidate.ProfileVersionId == row.Version.Id);
            cells.Add(answer?.Answer ?? string.Empty);
        }

        return cells;
    }

    private static string FormatNormalisedScore(PrioritisationScoreData data, ExportRow row, Guid categoryId)
    {
        var score = data.NormalisedScores.FirstOrDefault(candidate =>
            candidate.ProfileVersionId == row.Version.Id && candidate.SpeciesId == row.SpeciesId && candidate.CategoryId == categoryId);

        return score is null ? string.Empty : Format(score.Rank);
    }

    /// <summary>Ranks one category's diseases with an impact, keyed by the version the rank was read from and the species.</summary>
    private static Dictionary<(Guid ProfileVersionId, Guid SpeciesId), int>? BuildCategoryRanks(string categoryName, IReadOnlyList<RankedProfile> rankedProfiles)
    {
        (RankCategory Category, Func<RankedProfile, Guid?> VersionId)? mapping = categoryName.ToLowerInvariant() switch
        {
            "international trade" => (RankCategory.InternationalTrade, profile => profile.InternationalTradeProfileVersionId),
            "public health" => (RankCategory.PublicHealth, profile => profile.PublicHealthProfileVersionId),
            "welfare" => (RankCategory.AnimalWelfare, profile => profile.AnimalWelfareProfileVersionId),
            "wider society" => (RankCategory.WiderSociety, profile => profile.WiderSocietyProfileVersionId),
            "post mitigation risk" => (RankCategory.Risk, profile => profile.RiskProfileVersionId),
            _ => null
        };

        if (mapping is not { } known)
        {
            return null;
        }

        var (items, sources) = CreateItems(rankedProfiles);
        var ranked = RankListOperations.WithImpact(RankListOperations.GetFilteredSortedList(items, null, known.Category), known.Category);
        RankListOperations.CalculateRankPosition(ranked, known.Category);

        var positions = new Dictionary<(Guid, Guid), int>();

        foreach (var item in ranked)
        {
            var source = sources[item];

            if (known.VersionId(source) is { } profileVersionId)
            {
                positions.TryAdd((profileVersionId, source.SpeciesId), item.RankPosition);
            }
        }

        return positions;
    }

    /// <summary>Ranks every disease by a combined total, keyed by profile and species.</summary>
    private static Dictionary<(Guid ProfileId, Guid SpeciesId), int> BuildTotalRanks(IReadOnlyList<RankedProfile> rankedProfiles, RankCategory category)
    {
        var (items, sources) = CreateItems(rankedProfiles);
        var ranked = RankListOperations.GetFilteredSortedList(items, null, category);
        RankListOperations.CalculateRankPosition(ranked, category);

        var positions = new Dictionary<(Guid, Guid), int>();

        foreach (var item in ranked)
        {
            positions.TryAdd((item.ProfileId, sources[item].SpeciesId), item.RankPosition);
        }

        return positions;
    }

    // Rank positions are written onto the items, so every ranking gets fresh ones, as the legacy code re-read the list each time.
    private static (List<RankItem> Items, Dictionary<RankItem, RankedProfile> Sources) CreateItems(IReadOnlyList<RankedProfile> rankedProfiles)
    {
        var sources = rankedProfiles.ToDictionary(profile => new RankItem(profile), profile => profile);

        return ([.. sources.Keys], sources);
    }

    private static string QuestionHeader(string name, string displayQuestionNumber) => $"{name} ({displayQuestionNumber})";

    private static string FormatRank(int rank) => rank > 0 ? Format(rank) : string.Empty;

    private static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    // Writes a real .xlsx workbook; the cells are inline text, so Excel never evaluates one as a formula, whatever it starts with.
    private static byte[] WriteWorkbook(IReadOnlyList<HeaderCell> header, List<List<string>> rows)
    {
        var headerFormats = header
            .Select(headerCell => (Back: BackColor(headerCell.Style), White: headerCell.Style == PostMitigationRisk))
            .Distinct()
            .ToList();

        using var stream = new MemoryStream();

        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.AddNewPart<WorkbookStylesPart>().Stylesheet = CreateStylesheet(headerFormats);

            var sheetData = new SheetData();
            var headerRow = new Row { RowIndex = 1U };

            for (var column = 0; column < header.Count; column++)
            {
                var headerCell = header[column];
                var white = headerCell.Style == PostMitigationRisk;
                var runs = ParseRuns(headerCell.Text, bold: true, white, size: BodyFontSize);

                if (headerCell.Note is not null)
                {
                    runs.Add(new TextRun(Truncate(WebUtility.HtmlDecode(headerCell.Note)), Italic: false, Bold: true, Size: NoteFontSize, white));
                }

                var style = (uint)(headerFormats.IndexOf((BackColor(headerCell.Style), white)) + 1);
                headerRow.AppendChild(CreateCell(column + 1, 1, style, runs));
            }

            sheetData.AppendChild(headerRow);

            for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                var row = new Row { RowIndex = (uint)(rowIndex + 2) };

                for (var column = 0; column < rows[rowIndex].Count; column++)
                {
                    row.AppendChild(CreateCell(column + 1, rowIndex + 2, 0U, ParseRuns(rows[rowIndex][column], bold: false, white: false, size: BodyFontSize)));
                }

                sheetData.AppendChild(row);
            }

            var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
            worksheetPart.Worksheet = new Worksheet(CreateColumns(header), sheetData);
            workbookPart.Workbook = WithChild(
                new Workbook(),
                WithChild(new Sheets(), new Sheet { Id = workbookPart.GetIdOfPart(worksheetPart), SheetId = 1U, Name = "Sheet1" }));
        }

        return stream.ToArray();
    }

    // OpenXmlElement is itself an IEnumerable<OpenXmlElement>, so one child passed to a constructor or Append also fits the sequence overload.
    private static T WithChild<T>(T parent, OpenXmlElement child)
        where T : OpenXmlCompositeElement
    {
        parent.AppendChild(child);

        return parent;
    }

    // Fonts 1 and 2 are the bold header fonts (black, white); fill 2 onwards are the header colours; format 0 is a body cell, then one per header colour.
    private static Stylesheet CreateStylesheet(List<(string Back, bool White)> headerFormats)
    {
        var fonts = new Fonts(CreateFont(bold: false, white: false), CreateFont(bold: true, white: false), CreateFont(bold: true, white: true));
        var fills = new Fills(
            WithChild(new Fill(), new PatternFill { PatternType = PatternValues.None }),
            WithChild(new Fill(), new PatternFill { PatternType = PatternValues.Gray125 }));
        var formats = WithChild(new CellFormats(), CreateFormat(fontId: 0U, fillId: 0U, wrap: false));

        foreach (var (back, white) in headerFormats)
        {
            fills.AppendChild(WithChild(new Fill(), new PatternFill(new ForegroundColor { Rgb = back }, new BackgroundColor { Indexed = 64U }) { PatternType = PatternValues.Solid }));
            formats.AppendChild(CreateFormat(white ? 2U : 1U, (uint)(fills.ChildElements.Count - 1), wrap: true));
        }

        // Thin black borders round every cell, as the legacy table had.
        var borders = new Borders(
            new Border(new LeftBorder(), new RightBorder(), new TopBorder(), new BottomBorder(), new DiagonalBorder()),
            new Border(
                ThinBorder<LeftBorder>(),
                ThinBorder<RightBorder>(),
                ThinBorder<TopBorder>(),
                ThinBorder<BottomBorder>(),
                new DiagonalBorder()));

        return new Stylesheet(
            fonts,
            fills,
            borders,
            WithChild(new CellStyleFormats(), new CellFormat()),
            formats,
            WithChild(new CellStyles(), new CellStyle { Name = "Normal", FormatId = 0U, BuiltinId = 0U }));
    }

    private static T ThinBorder<T>()
        where T : BorderPropertiesType, new() =>
        WithChild(new T { Style = BorderStyleValues.Thin }, new Color { Auto = true });

    private static Font CreateFont(bool bold, bool white)
    {
        var font = new Font();

        if (bold)
        {
            font.AppendChild(new Bold());
        }

        font.Append(new FontSize { Val = BodyFontSize }, new Color { Rgb = white ? "FFFFFFFF" : "FF000000" }, new FontName { Val = "Arial" });

        return font;
    }

    // Cells are bottom aligned, as the legacy table cells were; only the header wraps.
    private static CellFormat CreateFormat(uint fontId, uint fillId, bool wrap) =>
        WithChild(
            new CellFormat
            {
                FontId = fontId,
                FillId = fillId,
                BorderId = 1U,
                ApplyFont = true,
                ApplyFill = true,
                ApplyBorder = true,
                ApplyAlignment = true
            },
            new Alignment { Vertical = VerticalAlignmentValues.Bottom, WrapText = wrap });

    private static Columns CreateColumns(IReadOnlyList<HeaderCell> header)
    {
        var columns = new Columns();

        for (var column = 0; column < header.Count; column++)
        {
            // Excel's column width is in characters of the default font, about 7 pixels each, plus 5 pixels of padding.
            columns.AppendChild(new Column { Min = (uint)(column + 1), Max = (uint)(column + 1), Width = Math.Round((header[column].Width - 5) / 7, 2), CustomWidth = true });
        }

        return columns;
    }

    private static Cell CreateCell(int column, int row, uint style, List<TextRun> runs)
    {
        var cell = new Cell { CellReference = $"{ColumnName(column)}{row}", StyleIndex = style };
        var text = runs.Where(run => run.Text.Length > 0).ToList();

        if (text.Count == 0)
        {
            return cell;
        }

        // Plain text keeps the font of the cell format; text with italics or a smaller note needs its own font in every run.
        var inline = new InlineString();

        if (text.Count == 1 && !text[0].Italic && Math.Abs(text[0].Size - BodyFontSize) < FontSizeTolerance)
        {
            inline.AppendChild(new Text(text[0].Text) { Space = SpaceProcessingModeValues.Preserve });
        }
        else
        {
            foreach (var run in text)
            {
                inline.AppendChild(CreateRun(run));
            }
        }

        cell.DataType = CellValues.InlineString;
        cell.InlineString = inline;

        return cell;
    }

    private static Run CreateRun(TextRun run)
    {
        var properties = new RunProperties();

        if (run.Bold)
        {
            properties.AppendChild(new Bold());
        }

        if (run.Italic)
        {
            properties.AppendChild(new Italic());
        }

        properties.Append(new FontSize { Val = run.Size }, new Color { Rgb = run.White ? "FFFFFFFF" : "FF000000" }, new RunFont { Val = "Arial" });

        return new Run(properties, new Text(run.Text) { Space = SpaceProcessingModeValues.Preserve });
    }

    private static string ColumnName(int column)
    {
        var name = new StringBuilder();

        for (var number = column; number > 0; number = (number - 1) / 26)
        {
            name.Insert(0, (char)('A' + ((number - 1) % 26)));
        }

        return name.ToString();
    }

    // Titles, species and question names are stored with italic markup, which the legacy cells showed; any other markup is dropped.
    private static List<TextRun> ParseRuns(string value, bool bold, bool white, double size)
    {
        var runs = new List<TextRun>();
        var italic = false;
        var position = 0;

        foreach (var tag in MarkupRegex().Matches(value).Cast<Match>())
        {
            runs.Add(new TextRun(WebUtility.HtmlDecode(value[position..tag.Index]), italic, bold, size, white));
            position = tag.Index + tag.Length;

            var italicTag = ItalicTagRegex().Match(tag.Value);

            if (italicTag.Success)
            {
                italic = italicTag.Groups[1].Length == 0;
            }
        }

        runs.Add(new TextRun(WebUtility.HtmlDecode(value[position..]), italic, bold, size, white));

        // Excel rejects control characters XML cannot hold, and text longer than a cell can store.
        var remaining = MaxCellLength;

        for (var index = 0; index < runs.Count; index++)
        {
            var text = Truncate(runs[index].Text, remaining);
            remaining -= text.Length;
            runs[index] = runs[index] with { Text = text };
        }

        return runs;
    }

    private static string Truncate(string text, int maxLength = MaxCellLength)
    {
        var clean = new string([.. text.Where(character => XmlConvert.IsXmlChar(character) || char.IsSurrogate(character))]);

        return clean.Length > maxLength ? clean[..maxLength] : clean;
    }
    // The legacy category header colours.
    private static string BackColor(string style) => style switch
    {
        "international trade" => "FFFFFFBD",
        "wider society" => "FF99CCFF",
        "welfare" => "FFC1FFC1",
        "public health" => "FFFF99CC",
        PostMitigationRisk => "FF000000",
        General => "FFC8C8C8",
        _ => "FF666600"
    };

    private static string BuildFileName(string categoryName)
    {
        var safeName = new string([.. categoryName.Where(character => char.IsLetterOrDigit(character) || character is ' ' or '-' or '_')]).Trim();

        return $"{(safeName.Length == 0 ? "ScoreData" : safeName)}.xlsx";
    }

    [GeneratedRegex("<.*?>", RegexOptions.Singleline)]
    private static partial Regex MarkupRegex();

    [GeneratedRegex(@"^<(/?)(?:em|i)\s*>$", RegexOptions.IgnoreCase)]
    private static partial Regex ItalicTagRegex();

    private sealed record HeaderCell(string Text, string Style, string? Note = null, double Width = CellWidth);

    private sealed record TextRun(string Text, bool Italic, bool Bold, double Size, bool White);

    private sealed record ExportRow(ScoreDataProfile Profile, ScoreDataProfileVersion Version, Guid SpeciesId, string SpeciesName)
    {
        public Guid ProfileId => Profile.Id;
    }
}
