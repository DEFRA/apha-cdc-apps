-- Flags the users the legacy site created, before they sign in to the new site, so that they are on the Maintain global users /
-- Maintain external users lists from the start rather than after their first sign-in.
--
-- 0086 only flagged users who had already signed in to the new site ([SsoUserIdInt] or [SsoUserIdExt] set). A user who only ever used
-- the legacy site has neither, so was left with IsInternal = 0 and IsExternal = 0 - and a legacy external user was missing from the
-- External users list until they first signed in through CIDM.
--
-- The legacy site told the two kinds of user apart by [User].[SsoUserId]:
--
--   [SsoUserId] IS NOT NULL   an external (SSO) user. They sign in with the id, and legacy refuses them a global role.
--   [SsoUserId] IS NULL       an internal user. They sign in with a Windows DOMAIN\username (spgUserAuthorisation @UserName).
--
-- so this sets:
--
--   IsExternal = 1   where [SsoUserId] IS NOT NULL (legacy external) or [SsoUserIdExt] IS NOT NULL (signed in through CIDM).
--   IsInternal = 1   where [SsoUserId] IS NULL and [SsoUserIdExt] IS NULL and the user is not the user management system account.
--                    A user who first signed in through CIDM has no legacy [SsoUserId] either, which is why [SsoUserIdExt] is checked:
--                    the legacy rule alone would call that external user internal. (A user already linked to an Entra ID
--                    identity, [SsoUserIdInt], was flagged by 0086 and is left alone.)
--
-- A flag is only ever set here, never cleared, so running it again changes nothing that is already right, and a user flagged by 0086
-- or by a sign-in keeps the flag. It changes no other column and no procedure. Run it once per environment, after 0084 to 0086. The
-- result sets at the end list how many users each flag now covers and the users it left unflagged or flagged both ways, to check.
--
-- QUOTED_IDENTIFIER must be ON because [User] has filtered unique indexes, and sqlcmd runs with it OFF unless -I is given.
SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO

-- External first, so the internal rule below can see the result.
UPDATE [User]
SET
	[IsExternal] = 1
WHERE
	([SsoUserId] IS NOT NULL OR [SsoUserIdExt] IS NOT NULL)
	AND [IsExternal] = 0

GO

UPDATE [User]
SET
	[IsInternal] = 1
WHERE
	[SsoUserId] IS NULL
	AND [SsoUserIdExt] IS NULL
	AND [IsUserManagementSystem] = 0
	AND [IsInternal] = 0

GO

-- Check 1: how many users carry each flag.
SELECT
	COUNT(*) AS [Users],
	SUM(CASE WHEN [IsInternal] = 1 THEN 1 ELSE 0 END) AS [Internal],
	SUM(CASE WHEN [IsExternal] = 1 THEN 1 ELSE 0 END) AS [External],
	SUM(CASE WHEN [IsInternal] = 1 AND [IsExternal] = 1 THEN 1 ELSE 0 END) AS [Both],
	SUM(CASE WHEN [IsInternal] = 0 AND [IsExternal] = 0 THEN 1 ELSE 0 END) AS [Neither]
FROM
	[User]

-- Check 2: users flagged both ways. Expected only for an internal profile editor who also signs in through CIDM.
SELECT
	[Id], [UserName], [IsProfileEditor], [IsPolicyProfileUser], [SsoUserId], [SsoUserIdInt], [SsoUserIdExt]
FROM
	[User]
WHERE
	[IsInternal] = 1 AND [IsExternal] = 1
ORDER BY
	[UserName]

-- Check 3: users flagged neither way. Expected only for the user management system account.
SELECT
	[Id], [UserName], [IsUserManagementSystem], [SsoUserId], [SsoUserIdInt], [SsoUserIdExt]
FROM
	[User]
WHERE
	[IsInternal] = 0 AND [IsExternal] = 0
ORDER BY
	[UserName]

GO
