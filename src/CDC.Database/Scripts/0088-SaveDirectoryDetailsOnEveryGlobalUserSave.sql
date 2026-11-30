-- Maintain global users > Add and Edit: the user's email address, directory object id and internal flag are always written.
--
--   spiGlobalUser    Until now only an Add that created a brand-new row recorded @EmailAddress and @SsoUserIdInt (and left either
--                    out when another user already held it), and an Edit never wrote them. Now, whenever they are supplied, an
--                    existing user's [EmailAddress] and [SsoUserIdInt] are updated as well, and @IsInternal = 1 sets [IsInternal]
--                    for a new row and an existing one alike. A value that another user already holds is refused with an error
--                    instead of being skipped, so a save that succeeds has recorded all three:
--                      There is already a user with the specified email address
--                      The directory account is already linked to another user
--                    The CDC.Api now supplies all three on every save (they are mandatory on the Global users page). The legacy
--                    site supplies none of them, so its saves are unchanged: a NULL leaves the stored value alone.
--
-- QUOTED_IDENTIFIER and ANSI_NULLS must be ON when the procedure is created because [User] has filtered unique indexes (error 1934
-- otherwise), and sqlcmd runs with QUOTED_IDENTIFIER OFF unless -I is given. CREATE OR ALTER keeps the existing EXECUTE permissions.
--
-- Needs 0084 (the [IsInternal] column). Safe to re-run. Run it before deploying the CDC.Api that requires the directory details.
SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO

CREATE OR ALTER PROCEDURE [dbo].[spiGlobalUser]
        @UserId uniqueidentifier,
        @UserName varchar(50),
        @FullName varchar(100),
        @Organisation varchar(100),
        @SubscribedToReviewEmails bit,
        @IsProfileEditor bit,
        @IsPolicyProfileUser bit,
        @LastUpdated timestamp,
        @NewLastUpdated timestamp OUTPUT,
        @EmailAddress varchar(50) = NULL,
        @SsoUserIdInt uniqueidentifier = NULL,
        @IsInternal bit = 0
AS
BEGIN
        SET NOCOUNT ON;

        IF @IsProfileEditor = @IsPolicyProfileUser BEGIN
                RAISERROR('You cannot set the Profile Editor flag and the Policy Profile User flag to the same setting', 16, 1)
                RETURN
        END

        SET @EmailAddress = NULLIF(LTRIM(RTRIM(@EmailAddress)), '')

        DECLARE @IsExistingUser bit = CASE WHEN EXISTS (SELECT [Id] FROM [User] WHERE [Id] = @UserId) THEN 1 ELSE 0 END

        IF @IsExistingUser = 1 AND NOT EXISTS (SELECT [Id] FROM [User] WHERE [Id] = @UserId AND [LastUpdated] = @LastUpdated) BEGIN
                RAISERROR('The User information has been edited by another user', 16, 1)
                RETURN
        END

        IF @IsExistingUser = 0 AND EXISTS (SELECT [Id] FROM [User] WHERE [UserName] = @UserName) BEGIN
                RAISERROR('There is already a user with the specified username', 16, 1)
                RETURN
        END

        IF @EmailAddress IS NOT NULL AND EXISTS (SELECT 1 FROM [User] WHERE [EmailAddress] = @EmailAddress AND [Id] <> @UserId) BEGIN
                RAISERROR('There is already a user with the specified email address', 16, 1)
                RETURN
        END

        IF @SsoUserIdInt IS NOT NULL AND EXISTS (SELECT 1 FROM [User] WHERE [SsoUserIdInt] = @SsoUserIdInt AND [Id] <> @UserId) BEGIN
                RAISERROR('The directory account is already linked to another user', 16, 1)
                RETURN
        END

        IF @IsExistingUser = 1 BEGIN

                -- A supplied email address or object id replaces the stored one, a NULL keeps it, and the flag is only ever set.
                UPDATE [User]
                SET
                        [UserName] = @UserName,
                        [FullName] = @FullName,
                        [Organisation] = @Organisation,
                        [SubscribedToReviewEmails] = @SubscribedToReviewEmails,
                        [IsProfileEditor] = @IsProfileEditor,
                        [IsPolicyProfileUser] = @IsPolicyProfileUser,
                        [EmailAddress] = ISNULL(@EmailAddress, [EmailAddress]),
                        [SsoUserIdInt] = ISNULL(@SsoUserIdInt, [SsoUserIdInt]),
                        [IsInternal] = CASE WHEN @IsInternal = 1 THEN 1 ELSE [IsInternal] END
                WHERE
                        [Id] = @UserId

        END ELSE BEGIN

                INSERT INTO [User]
                        (
                        [Id],
                        [UserName],
                        [FullName],
                        [Organisation],
                        [SubscribedToReviewEmails],
                        [IsProfileEditor],
                        [IsPolicyProfileUser],
                        [EmailAddress],
                        [SsoUserIdInt],
                        [IsInternal]
                        )
                VALUES
                        (
                        @UserId,
                        @UserName,
                        @FullName,
                        @Organisation,
                        @SubscribedToReviewEmails,
                        @IsProfileEditor,
                        @IsPolicyProfileUser,
                        @EmailAddress,
                        @SsoUserIdInt,
                        ISNULL(@IsInternal, 0)
                        )
        END

        SELECT
                @NewLastUpdated = [LastUpdated]
        FROM
                [User]
        WHERE
                [Id] = @UserId
END
GO
