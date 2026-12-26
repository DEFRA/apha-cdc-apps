/****** Lists the reports and user manuals users uploaded (Help and Support > Static reports, held in [StaticReportVersion]) that hold the
        old (legacy) links, for the business to update by hand. Read-only: it changes nothing, so it is safe to run against production at any time.
        Run with: sqlcmd -S <server> -d <database> -E -s "|" -W -i ListUploadedReportsWithOldLinks.sql -o UploadedReports.csv
        (or SSMS "Open File" + Execute, then "Save Results As" CSV).

        These PDFs were made outside D2R2, so they cannot be regenerated. For each one marked "Update and re-upload":
          1. download it (DownloadPage, or the Static reports page), 2. replace the old links with the current ones in the source document
          and save it as PDF again, 3. upload it on the Static reports page with exactly the same Title, as a report or a user manual as
          before (IsUserManual) and with the same public setting (IsPublic). The upload becomes the current version and the old one moves to
          the history, as any re-upload does.

        What can be found: a PDF keeps its clickable links (link annotations) uncompressed, so an old address behind a link is found here.
        It cannot be found when the PDF packs its objects into compressed object streams (LinksSearchable = 0), and an address printed only as
        text, not as a link, is never found (page text is compressed). Those are marked "Open and check".

        Action (current versions only; superseded versions are only in the history list and are reported for information):
          Update and re-upload - an old address was found.
          Open and check       - the links could not be searched; open the PDF and look for old addresses.
          None found           - no old address behind a link.
          Superseded           - not the current version of the document. ******/
SET NOCOUNT ON;

-- The addresses the old links point at, each matched as written here in lower case and in upper case. Add any other old address
-- before running.
DECLARE @OldLink TABLE ([Pattern] varchar(200) NOT NULL PRIMARY KEY);
INSERT INTO @OldLink ([Pattern])
VALUES
	('vla51'),                    -- legacy site, e.g. http://vla51/SurveillanceProfiles/ProfileReports.aspx
	('vla65'),
	('vla71live'),
	('vla.gov.uk'),               -- e.g. legacy InternalHomePageUrlForReports, http://apha-007.cvlnt.vla.gov.uk/surveillanceprofiles/Home.aspx
	('vla.defra.gov.uk'),
	('dawheass01'),
	('gb12qbo580defx7'),
	('defraweb'),                 -- other retired internal sites
	('teamsites'),
	('.aspx');                    -- any legacy Web Forms page

-- Each PDF is searched once, into this table, before the results are joined and sorted: searched in the final query, SQL Server may
-- search a PDF again for every comparison of the sort.
CREATE TABLE #Checked
(
	[Id] uniqueidentifier NOT NULL PRIMARY KEY,
	[FileSizeBytes] bigint NOT NULL,
	[LinksSearchable] bit NOT NULL,
	[OldLinksFound] varchar(max) NULL
);

INSERT INTO #Checked ([Id], [FileSizeBytes], [LinksSearchable], [OldLinksFound])
SELECT
	[srv].[Id],
	DATALENGTH([srv].[PdfData]),
	-- Searched as bytes: a case-insensitive text search of every PDF is about twenty times slower.
	CASE WHEN CHARINDEX(CAST('/ObjStm' AS varbinary(max)), [pdf].[Bytes]) > 0 THEN 0 ELSE 1 END,
	[found].[OldLinksFound]
FROM
	[dbo].[StaticReportVersion] AS [srv]
	CROSS APPLY (SELECT CAST([srv].[PdfData] AS varbinary(max)) AS [Bytes]) AS [pdf]
	CROSS APPLY
	(
		-- No WITHIN GROUP: the database runs at compatibility level 100, which rejects it.
		SELECT STRING_AGG(CAST([ol].[Pattern] AS varchar(max)), ', ') AS [OldLinksFound]
		FROM @OldLink AS [ol]
		WHERE
			CHARINDEX(CAST(LOWER([ol].[Pattern]) AS varbinary(max)), [pdf].[Bytes]) > 0 OR
			CHARINDEX(CAST(UPPER([ol].[Pattern]) AS varbinary(max)), [pdf].[Bytes]) > 0
	) AS [found];

SELECT
	[srv].[StaticReportId],
	[srv].[Id] AS [StaticReportVersionId],
	[srv].[Title],
	[sr].[IsUserManual],
	[srv].[VersionMajor] AS [Version],
	[srv].[EffectiveDateFrom] AS [UploadedOn],
	[srv].[EffectiveDateTo] AS [SupersededOn],
	CAST(CASE WHEN [srv].[EffectiveDateTo] IS NULL THEN 1 ELSE 0 END AS bit) AS [IsCurrentVersion],
	[srv].[IsPublic],
	[c].[FileSizeBytes],
	[c].[LinksSearchable],
	ISNULL([c].[OldLinksFound], '') AS [OldLinksFound],
	CASE
		WHEN [srv].[EffectiveDateTo] IS NOT NULL THEN 'Superseded'
		WHEN [c].[OldLinksFound] IS NOT NULL THEN 'Update and re-upload'
		WHEN [c].[LinksSearchable] = 0 THEN 'Open and check'
		ELSE 'None found'
	END AS [Action],
	CONCAT('/static-reports/versions/', LOWER(CONVERT(varchar(36), [srv].[Id])), '/document?download=true') AS [DownloadPage]
FROM
	#Checked AS [c]
	INNER JOIN [dbo].[StaticReportVersion] AS [srv] ON [srv].[Id] = [c].[Id]
	INNER JOIN [dbo].[StaticReport] AS [sr] ON [sr].[Id] = [srv].[StaticReportId]
ORDER BY
	CASE
		WHEN [srv].[EffectiveDateTo] IS NOT NULL THEN 4
		WHEN [c].[OldLinksFound] IS NOT NULL THEN 1
		WHEN [c].[LinksSearchable] = 0 THEN 2
		ELSE 3
	END,
	[sr].[IsUserManual],
	[srv].[Title],
	[srv].[VersionMajor] DESC;

DROP TABLE #Checked;
