-- Maintain global users lists the internal users: those linked to an Entra ID identity ([SsoUserIdInt] set) or flagged as internal
-- ([IsInternal] = 1, 0084). A global user added on the screen is flagged at once, so is listed before their first Entra ID sign-in, and a
-- user whose global role is revoked stays on the list with no role.
--
--   spgaInternalUser   Was [SsoUserIdInt] IS NOT NULL (0083). Same columns and order as before.
--
-- The legacy spgaGlobalUser (users holding a global role) is not changed: the legacy site and the Disease Reviews author list still call it.
--
-- Needs 0083 and 0084 (and 0085/0086 so that the flag is set). QUOTED_IDENTIFIER and ANSI_NULLS must be ON because [User] has filtered unique
-- indexes, and sqlcmd runs with QUOTED_IDENTIFIER OFF unless -I is given. CREATE OR ALTER keeps the existing EXECUTE permissions.
--
-- Safe to re-run. Run it before deploying the CDC.Api that lists Global users with spgaInternalUser.
SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO

CREATE OR ALTER PROCEDURE [dbo].[spgaInternalUser]
AS
BEGIN
	SET NOCOUNT ON;

	SELECT
		[Id],
		[UserName],
		[FullName],
		[Organisation],
		[SubscribedToReviewEmails],
		[IsProfileEditor],
		[IsPolicyProfileUser],
		[LastUpdated]
	FROM
		[User]
	WHERE
		[SsoUserIdInt] IS NOT NULL
		OR [IsInternal] = 1
	ORDER BY
		[FullName]
END

GO
