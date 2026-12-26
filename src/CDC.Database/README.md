# CDC.Database scripts

Numbered SQL scripts for changes to the shared Surveillance Profiles database, applied manually
(no migration tool) since the volume of new changes here is still small. Each script is run once
per environment, in order, via `sqlcmd` (or SSMS "Open File" + Execute) against that environment's
connection - the same script, unedited, every time.

```powershell
sqlcmd -S <server> -d <database> -i Scripts\0056-AddSsoUserIdExtToUser.sql
```

## Queries

`Queries` holds read-only reports for the business, which change nothing and are not tracked below; run them whenever they are needed,
in any environment, and save the result as CSV (`-s "|" -W -o <file>`, or SSMS "Save Results As").

| Query | Lists |
|---|---|
| `ListStoredProfileReportsWithOldLinks.sql` | Every disease profile report stored in `[ProfileVersionReport]`, who generated it (legacy TallPDF or this application) and the action: `Regenerate` (current version: the Regenerate link, or the one-off job in the main README), `Cannot regenerate (superseded)`, `Review profile answers` or `None` |
| `ListUploadedReportsWithOldLinks.sql` | Every uploaded static report and user manual version (`[StaticReportVersion]`) with an old address behind a link (`Update and re-upload`), or whose links could not be searched (`Open and check`) |

Both search the PDF bytes for the old addresses listed at the top of the script, which can be added to. Only the links (annotations) of a
PDF can be searched: page text is compressed. A legacy-generated profile report is listed as needing regeneration whether or not a link
was found, because its front page prints the old reports address as text. On a copy of the UAT database (1,578 stored reports, 65 uploaded
versions, compatibility level 100) they took 34 and 2 seconds.

## Applied-to tracker

There is no journal table, so track what has been run here:

| Script | Local | Dev | Test | Prod |
|---|---|---|---|---|
| 0056-AddSsoUserIdExtToUser.sql | Y | | | |
| 0057-CreateSpgUserByEmailAddress.sql | Y | | | |
| 0058-CreateSpuUserSsoUserIdExt.sql | Y | | | |
| 0059-CreateSpiExternalUser.sql | Y | | | |
| 0060-AddSsoUserIdIntToUser.sql | Y | | | |
| 0061-CreateSpuUserSsoUserIdInt.sql | Y | | | |
| 0062-ExtendSpgUserAuthorisationForSsoColumns.sql | Y | | | |
| 0063-AlterSpuSpeciesSequenceNumberForAuditTrail.sql | Y | | | |
| 0064-CreateSppSpecies.sql | | | | |
| 0065-CreateSpdSpecies.sql | | | | |
| 0066-AlterSpuSpeciesSequenceNumberForSequenceGaps.sql | Y | | | |
| 0067-ResequenceSpeciesAlphabetically.sql | | | | |
| 0068-CreateSpgDiseaseRankingFilters.sql | Y | | | |
| 0069-CreateSpgDiseaseRankingFilterDetail.sql | Y | | | |
| 0070-SeedD2R2QualityStatement.sql (needs `-v PdfPath="<pdf path>"`) | Y | | | |
| 0071-FixSpiSpdGlobalUserQuotedIdentifier.sql | Y | | | |
| 0072-FixSpiProfileContributorQuotedIdentifier.sql | Y | | | |
| 0073-CreateSpiInternalUser.sql | Y | | | |
| 0074-CreateSpgActingUser.sql | Y | | | |
| 0075-CreateSpiExternalUserPreRegistration.sql | Y | | | |
| 0076-AlterSpgUserByEmailAddressReturnSsoUserIdInt.sql | | | | |
| 0077-CreateSpuUserEmailAddress.sql | | | | |
| 0078-SpeedUpSpgReferenceValueByTable.sql | Y | | | |
| 0079-SpeedUpSpgaProfileSpeciesSort.sql | Y | | | |
| 0080-IndexProfileVersionCloneAndDelete.sql | Y | | | |
| 0081-SpeedUpPrioritisationScore.sql (run after 0080) | Y | | | |
| 0082-AddUserLoginInstructionsSent.sql (run before deploying the CDC.Api that sends external user login instructions) | Y | | | |
| 0083-AddDirectoryDetailsToSpiGlobalUser.sql (run before deploying the CDC.Api that records the directory email and object id) | | | | |
| 0083-CreateUserListProcedures.sql (run before deploying the CDC.Api that lists Global and External users by `SsoUserIdInt` / `SsoUserIdExt`) | Y | | | |
| 0084-AddIsInternalIsExternalToUser.sql (run 0084, 0085 and 0086 together, in this order) | Y | | | |
| 0085-MaintainIsInternalIsExternalInUserProcedures.sql (run before deploying the CDC.Api that sets `IsInternal` when a global user is added; needs 0082) | Y | | | |
| 0086-BackfillIsInternalIsExternalOnUser.sql (one-time update of the users that exist) | Y | | | |
| 0087-ListInternalUsersByIsInternal.sql (optional: CDC.Api no longer calls `spgaInternalUser`; needs 0083 to 0086) | | | | |
| 0088-SaveDirectoryDetailsOnEveryGlobalUserSave.sql (run before deploying the CDC.Api that requires the email address and object id when a global user is added or edited; needs 0084) | Y | | | |
| 0089-BackfillIsInternalIsExternalFromLegacyUsers.sql (one-time update: flags the legacy users who have not signed in yet; run after 0084 to 0086) | | | | |

The original 0057/0062/0063 scripts (`spgUserBySsoUserIdExt`, `spgUserBySsoUserIdInt`,
`spgUserByUserName`) were deleted and the rest renumbered - those procedures were superseded by
the `spgUserAuthorisation` consolidation (now 0062) and were never called by any application code.

0078 and 0079 are performance-only changes to procedures and a table the legacy site shares: the rows,
columns and order they return are unchanged (checked against the original procedures on the local
database), so they are safe for the legacy site and can be run before or after CDC.Api is deployed;
without them CDC.Api returns the same data, only slower (validating a profile version, building a
report and every Search took several seconds). 0078 builds an index on
`ProfileVersionFieldValue([ListValue])` (about 800,000 rows), which takes a few seconds; it is not a filtered index because
the legacy procedures that write that table run with `QUOTED_IDENTIFIER OFF`, which a filtered index rejects (error 1934).

0080 and 0081 are performance-only as well, and like 0078/0079 can be run before or after CDC.Api is deployed (CDC.Api calls
the same procedures with the same parameters; without the scripts it is only slower - cloning a profile or scenario, creating
or deleting a draft version took 3 to 9 seconds, publishing a version or prioritising a draft 2 to 3). 0080 only adds indexes:
on `ProfileVersionFieldValue` one on `[ProfileVersionQuestionRowId]` and one on `([ProfileVersionId], [SpeciesId])` that replaces
the single-column `[ProfileVersionId]` index, none of them filtered (for the reason above), plus ones on `ProfileVersionNote` and
`ReviewComment`. It takes about 8 seconds, during which writes to those tables wait, so run it when nobody is saving a profile.
0081 adds the table `PrioritisationScoreBasis` and changes three procedures: `sppPrioritisationScore` still rebuilds
`PrioritisationScore` with the original statements the first time it runs after the script and whenever the prioritisation
variables (weightings, scores, ranking range) have changed since, and otherwise recalculates only the versions whose prioritisation
data was rebuilt or deleted, which leaves the table exactly as a full rebuild would; `sppPrioritisationCalculation` and
`spdProfileVersionSpecies` write the same rows as before and invalidate the version's scores. The first publish or prioritisation
after 0081 therefore still takes the 1.5 seconds of a full rebuild once. Run 0080 before 0081.

0083 only adds procedures, so the legacy site and the previous CDC.Api are unaffected, but the CDC.Api that calls them needs it. It
lists Global users as the users with `[SsoUserIdInt]` set (`spgaInternalUser`) and External users as the users with `[SsoUserIdExt]`
set (`spgaExternalUserMaintenance`, which also returns their profile access, and `spuExternalUserSubscribedToReviewEmails`, which
saves the review email subscription by `[Id]`). The legacy `spgaGlobalUser` (users holding a global role) and `spgaSsoUserMaintenance`
(users with the legacy `[SsoUserId]`) are not changed; CDC.Api still calls `spgaGlobalUser` for the Disease Reviews author list. A
user is listed only once the column is filled in, that is after their first Entra ID or CIDM sign-in, so an external user pre-registered
on Maintain external users, or a global user added on Maintain global users, is not listed until they have signed in. 0085 changes the
External users list to the `IsExternal` flag, which lists a user added there straight away.

0084 to 0086 add `[User].[IsInternal]` and `[User].[IsExternal]` (`bit NOT NULL`, default 0), so that a user is listed by what the user is
rather than by whether they have signed in yet. Run them together, in order, once per environment, before deploying the CDC.Api that passes
`@IsInternal`; 0082 must already have been run. 0084 adds the columns, which the legacy site never names, so it is unaffected. 0085 changes
the procedures that decide the flags: `spiExternalUserPreRegistration` (Maintain external users, Add) creates the user with `IsExternal = 1`;
`spgaExternalUserMaintenance` and `spuExternalUserSubscribedToReviewEmails` use `IsExternal = 1` in place of `[SsoUserIdExt]` set, so an
added external user is listed at once and can be given profile access and sent the login instructions before signing in; `spiGlobalUser`
takes an optional `@IsInternal` (Maintain global users, Add from the lookup, passes 1 for a new user and for an existing one given a global
role; an edit passes 0, which never clears the flag, and the legacy site passes nothing) and repeats the directory parameters of
`0083-AddDirectoryDetailsToSpiGlobalUser.sql`, so that script is not needed first; and the sign-in procedures that record `[SsoUserIdExt]`
(`spuUserSsoUserIdExt`, `spiExternalUser`) or `[SsoUserIdInt]` (`spuUserSsoUserIdInt`, `spiInternalUser`) set the matching flag with it. 0086 is
the one-time update of the users that exist: `IsInternal = 1` where `[SsoUserIdInt]` is not null and `IsExternal = 1` where `[SsoUserIdExt]`
is not null. Until it has run the External users list is empty. The Global users list (`spgaInternalUser`) is unchanged and still lists the
users with `[SsoUserIdInt]` set. An external user the legacy site registered (legacy `[SsoUserId]` set) is not flagged until they first sign in
through CIDM (0089 flags those before they sign in).

0087 changes `spgaInternalUser` to list the internal users: `[SsoUserIdInt]` set or `IsInternal = 1`. CDC.Api no longer calls it:
Maintain global users lists the users holding a global role (`spgaGlobalUser`), as legacy did, so a global user added there is listed
straight away and a user whose global role is deleted (revoked) drops off the list. Nothing creates a role-less user row any more (a
user with no row signs in with limited access), so there is no list of role-less users to maintain. 0087 does not need to be run for
this; `spgaGlobalUser` is not changed and CDC.Api also calls it for the Disease Reviews author list.

0088 re-creates `spiGlobalUser` so that Maintain global users writes the user's email address, directory (Entra ID) object id and `IsInternal`
on every Add and every Edit, whether the user is a new row or an existing one. Before it only an Add that created a new row recorded the email
address and object id (and left either out when another user already held it), and an Edit never wrote them. Now a supplied `@EmailAddress`
or `@SsoUserIdInt` replaces the stored value, a NULL keeps it, and `@IsInternal = 1` sets the flag, which is never cleared. An email address or
object id that another user already holds is refused with an error (`There is already a user with the specified email address`, `The directory
account is already linked to another user`) instead of being skipped, so a save that succeeds has recorded all three. CDC.Api now requires the
directory email address and object id on every save and passes `@IsInternal = 1`. It also looks the email address up first (the existing
`spgUserByEmailAddress`, no script needed) and saves an Add against the one user record that already holds it, so `spiGlobalUser` only
sees a held email address when the caller really is a different record (an Edit of another record, or a race). The legacy site passes none
of the three, so its saves are unchanged. Run it before deploying that CDC.Api; it needs 0084 for the `[IsInternal]` column.

0089 flags the users the legacy site created, before they sign in, so a legacy external user is on the External users list from the start
(0086 left them out until their first CIDM sign-in). The legacy site told the kinds apart by `[SsoUserId]`: set means an external (SSO) user,
null means an internal (Windows) user. So `IsExternal = 1` where `[SsoUserId]` or `[SsoUserIdExt]` is not null, and `IsInternal = 1` where
both are null (a user who first signed in through CIDM has no `[SsoUserId]`, so `[SsoUserIdExt]` is checked too) and the user is not the user
management system account. Flags are only set, never cleared, and nothing else changes. It ends with three result sets to check: the counts
per flag, the users flagged both ways (expected: internal profile editors who also use CIDM) and the users flagged neither way (expected: the
user management system account). Run it once per environment, after 0084 to 0086.

If this grows to the point where manually tracking applied scripts becomes error-prone, introduce
a proper migration tool (e.g. DbUp) pointed at this same `Scripts` folder rather than changing how
scripts are authored.
