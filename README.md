# D2R2 (Disease Briefing, Decisions Support, Risk Assessment & Ranking)

D2R2 is an internal APHA (Animal and Plant Health Agency, part of Defra) web application used to author,
review, version-control and publish structured animal disease surveillance profiles. Each profile records
how a disease is monitored, ranked by risk, and reviewed over time, and is used by veterinary and policy
professionals both inside APHA (internal users) and outside it (external contributors/reviewers).

This repo is the re-platform of the legacy `SurveillanceProfiles` (ASP.NET Web Forms) application onto
modern .NET, running on AWS ECS Fargate.

## Tech stack

- .NET 10 / ASP.NET Core MVC (Razor views)
- Single portal for both internal (Microsoft Entra ID, future work) and external (GOV.UK One Login via
  DEFRA CIDM / OIDC, implemented) users. External users sign in via the CIDM OIDC integration (see
  "CIDM authentication" section below); the internal-user path remains a placeholder pending Entra ID
  integration.

## Project structure

```
CDC.slnx                  # solution file
src/
  CDC.Web/                 # presentation layer - MVC controllers, Razor views, wwwroot
  CDC.Api/                 # business logic + database access (REST API, called by CDC.Web)
```

Both projects use the same feature-folder convention: feature-specific code lives under `Features/<Name>/`
(in `CDC.Web`, each feature folder has its own controller and `Views/` subfolder; in `CDC.Api`, its own
Minimal API endpoint-mapping class), instead of the default flat `Controllers/`/`Endpoints/` split.
Cross-cutting concerns that aren't tied to one feature (the typed `HttpClient` in `CDC.Web`, the DB
connection factory and startup checks in `CDC.Api`) live under `Infrastructure/` instead:

```
src/CDC.Api/
  Features/
    Health/              # HealthEndpoints, DatabaseHealthCheck, ReadinessKeyFilter
  Infrastructure/         # StartupChecks, IDbConnectionFactory, SqlConnectionFactory
  Program.cs
```

## Getting started

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
# restore local dev tools (Husky.Net, used for the pre-commit hook)
dotnet tool restore

# build everything
dotnet build CDC.slnx

# run the web app
dotnet run --project src/CDC.Web/CDC.Web.csproj
```

## CIDM authentication (CDC.Web - external users)

External users sign in via [DEFRA Customer Identity (CIDM)](https://www.gov.uk/using-your-gov-uk-one-login),
using OpenID Connect. Internal users sign in via Microsoft Entra ID.

Configuration is supplied via `IConfiguration` - never hardcoded or committed to source control. Both
`CDC.Web`'s CIDM and Entra ID options are validated on startup (`ValidateOnStart`), so the app will refuse
to start at all - with an `OptionsValidationException` listing every missing key - until all of the below
are set:

| Config key           | Purpose                                    |
| -------------------- | ------------------------------------------- |
| `Cidm:Address`       | CIDM/IdP Hub base address                   |
| `Cidm:Policy`        | B2C policy name for the target environment  |
| `Cidm:ClientId`      | OIDC client ID                              |
| `Cidm:ClientSecret`  | OIDC client secret                          |
| `Cidm:ServiceId`     | DEFRA-specific `serviceId` authorize param  |
| `Entra:TenantId`     | Entra ID tenant (directory) ID              |
| `Entra:ClientId`     | Entra ID app registration client ID         |
| `Entra:ClientSecret` | Entra ID app registration client secret     |

For local development, set the external (CIDM) values via `dotnet user-secrets` in `CDC.Web` and keep the
shared Entra values in one place only. `dotnet user-secrets` is project-scoped, so `CDC.Web` and `CDC.Api`
do not share the same secret store. If you want a single source for the Entra app registration, set the
`Entra__TenantId`, `Entra__ClientId` and `Entra__ClientSecret` environment variables once for the user or
container/host environment and remove the duplicate project-scoped values. The app reads those values from
`IConfiguration` automatically.

If you don't have real CIDM/Entra ID app registrations to hand, any non-empty placeholder values are enough
to satisfy startup validation and run the app locally - sign-in itself just won't complete against a real
identity provider:

```powershell
cd src/CDC.Web
dotnet user-secrets set "Cidm:Address" "https://<cidm-tenant>.b2clogin.com/<tenant>.onmicrosoft.com"
dotnet user-secrets set "Cidm:Policy" "<policy-name>"
dotnet user-secrets set "Cidm:ClientId" "<client-id>"
dotnet user-secrets set "Cidm:ClientSecret" "<client-secret>"
dotnet user-secrets set "Cidm:ServiceId" "<service-id>"
```

## Review-due email notifications (CDC.Api)

A scheduled job emails each subscribed user one reminder listing the profile sections due for review
(ported from the legacy `ReviewEmailService`). Email is sent through [GOV.UK Notify](https://www.notifications.service.gov.uk)
by `NotifyEmailSender`. The job runs from the same image as the API: passing `review-notifications` as the
first argument runs it once and exits instead of starting Kestrel. In AWS it runs as an EventBridge
Scheduler-triggered ECS Scheduled Task. Code lives in `src/CDC.Api/Features/ReviewNotifications/`.

Users are selected by the database views `vwReviewEmailUsers`, `vwReviewEmailProfiles` and
`vwReviewEmailProfileSections`, which apply the two-week reminder window and the subscription, Draft-state
and not-Complete filters. As in the legacy service, every selected user is emailed, and the email lists
all three review types (technical, policy, author) for their sections; no role check is applied.

### Configuration

Bound from `CDC.Api` configuration. Set secrets with `dotnet user-secrets` (or `Notification__ApiKey` etc. as
environment variables); never commit them.

| Config key                              | Purpose                                                                                  |
| --------------------------------------- | ----------------------------------------------------------------------------------------- |
| `Notification:Enabled`                        | `true` in `appsettings.json`; set `false` to switch sending off (every send then throws)  |
| `Notification:ApiKey`                         | Notify API key (`{name}-{service id}-{secret}`). Use a **team-only or test key** locally |
| `Notification:BaseUrl`                        | Defaults to `https://api.notifications.service.gov.uk`                                    |
| `Notification:TemplateId`                     | Review reminder template; `appsettings.json` sets it, with `((name))`, `((subject))` and `((body))` personalisation |
| `App:BaseUrl`                           | Address D2R2 is opened at, linked from the emails; reminders omit the link when empty    |
| `ReviewNotifications:SupportMailbox`    | Contact address shown in the email                                                       |
| `ReviewNotifications:TestRecipient`     | Testing only. When set, every reminder goes to this address instead of the user's own    |

The job also needs the `Database:*` settings described in `StartupChecks` (host, name, and user/password
or `Database:IntegratedSecurity` for LocalDB) and `HealthCheck:ReadinessKey`, as for the API itself.

> Sending is on by default, but nothing is sent without `Notification:ApiKey`, which only comes from a user secret or an
> environment variable. Until it is set, every send fails.

### Testing it locally

1. Create a Notify service (or ask the team for one), add a **team and guest list** or **test** API key, and
   create the email template(s) with the placeholders above.
2. Set the config:

   ```powershell
   cd src/CDC.Api
   dotnet user-secrets set "Notification:Enabled" "true"
   dotnet user-secrets set "Notification:ApiKey" "<team-only-or-test-key>"
   dotnet user-secrets set "Notification:TemplateId" "<template-id>"
   dotnet user-secrets set "ReviewNotifications:TestRecipient" "<your-email-address>"
   ```

   With `TestRecipient` set, every reminder is sent to that address instead of the user's own (the job logs a
   warning when it is active), so real users are never emailed. Leave it unset in deployed environments. A
   team-only Notify key additionally restricts delivery to addresses on your Notify team/guest list, so add
   your address there too.
3. Make sure the target database has a user who is subscribed to reminders and has a Draft profile section
   with a review date inside the two-week window, and a profile role listed under the matching
   `ReviewerGroups` entry.
4. Run the job once from the repo root:

   ```powershell
   dotnet run --project src/CDC.Api/CDC.Api.csproj -- review-notifications
   ```

5. Check the output. The log shows `ReminderSent` per user and a final `JobCompleted` with sent/failed
   counts. The process exit code is `0` when every due reminder was sent and `1` if any failed (also when a
   reviewer group is not configured). `echo $LASTEXITCODE` shows it in PowerShell. Check the recipient's
   inbox and the Notify dashboard for delivery status.

If no review is due the job logs that and sends nothing. Failure causes: a malformed `Notification:ApiKey`,
`Notification:Enabled` left `false`, or Notify rejecting the template or recipient (the log includes Notify's error
message but never the recipient address).

### Automated tests

These need no Notify key or database. Run from the repo root. The coverage gate (90% line) applies to the
whole suite, so a filtered run needs it switched off with `/p:Threshold=0` or it fails despite every test
passing:

```powershell
dotnet test tests/CDC.Api.Tests --filter "FullyQualifiedName~ReviewNotifications" /p:Threshold=0
```

## External user login instructions (CDC.Api)

On *Maintain external users*, which lists the users flagged `IsExternal` (set when a user is added there and when an external user
signs in through CIDM, so a user added there is listed straight away; scripts `0084` to `0086`), an external user shows **Send instructions** until the email is sent, then
**Sent**. The email goes through the same GOV.UK Notify sender as the review reminders, to the address saved on the
user. It uses the Notify template `8c79693e-ad6e-4bc1-9b86-0b656b55b7de` (fixed in code, the same in every
environment), which holds the subject and all the text and takes two placeholders: `((name))`, the user's full name, and
`((AppUrl))`, the external sign-in link: `App:BaseUrl` plus `Account/Login`, so it goes straight to the CIDM sign-in
(`App:BaseUrl` is required: without a valid web address nothing is sent). `ReviewNotifications:TestRecipient` redirects
it as it does the reminders. A user is marked as sent only once
Notify accepts the email, and changing their saved email address brings **Send instructions** back and unlinks their
CIDM account (so the next sign-in links the new one by email). Existing users show
**Sent**. This needs script `0082-AddUserLoginInstructionsSent.sql` (see `src/CDC.Database`) to be run first.

## Session timeout (CDC.Web)

A signed-in session - an internal (Entra ID) or an external (CIDM) user's alike - ends after a period with no activity, as
the legacy application's 20-minute session did. Any request to CDC.Web is activity and renews the session (the sign-in
cookie is re-issued at most once every twentieth of the timeout); asking how long a session has left is not, so it can never
keep an idle session alive. Five minutes before a session ends, the user is asked "Extend session?"; once it has ended, a
"Session expired" dialog sends them back through sign-in to the page they were on. The dialogs are built into every page
that has a signed-in user (`_SessionTimeout.cshtml`, `wwwroot/js/session-timeout.js`, `SessionController`).

Both settings are optional - the defaults reproduce the legacy behaviour - and are validated on startup, so the app will not
start with values that would end a session without a user being able to respond to the warning:

| Config key                           | Default    | Purpose                                                                                                             |
| ------------------------------------ | ---------- | ------------------------------------------------------------------------------------------------------------------- |
| `SessionTimeout:IdleTimeout`         | `00:20:00` | How long a session may sit idle before the user has to sign in again (the lifetime of both sign-in cookies)         |
| `SessionTimeout:WarningBeforeExpiry` | `00:05:00` | How long before the session ends the user is asked whether to extend it: at least 20 seconds, shorter than the idle timeout |

## Load testing (CDC.Web)

`LoadTesting` lets a load test, or a developer, reach every page without signing in through Entra ID or CIDM. While it is on,
**Continue as internal user** (`/Account/LoginInternal`) and **Continue as external user** (`/Account/Login`) do not go to the
identity provider. Both send the user to the **Load test login** page (`/Account/LoadTestLogin`), which asks who to sign in as: a
"Login as" textbox for an email address, with a **Login** button below it. The email address is required. Login signs in the
user who holds it, for the journey that was chosen, and goes to the page that was asked for or else that journey's home page. A
request for a page that needs a user is sent to the same page and returned to the page afterwards, and sign-out ends only the local
session. The page says when no user, more than one user, or a user who could not take that journey holds the address.

CDC.Api looks the user up by email address (`POST /api/users/internal/lookup` or `POST /api/users/external/lookup`, read-only) and the
user is signed in with the claims a real sign-in would have given them, so their roles are what their `[dbo].[User]` row says: an
internal user's two flags, and an external user's roles per profile. Change a role in the row and the user's next sign-in picks it
up. Nothing is created, linked or recorded, so a user who has never signed in for real can be signed in as, but only a row that holds
an email address can be found (an internal user's address is recorded by their first real Entra ID sign-in). An internal journey takes
any user who is not an external user. An external journey takes an external user, or an internal profile editor who has signed in
through Entra ID, as a real CIDM sign-in does.

It is a deliberate hole in authentication, so it is off unless switched on, refused where it must not run, and time-boxed.
Set it with environment variables on the task (or `dotnet user-secrets` / the git-ignored `src/CDC.Web/appsettings.Development.json`
locally) and never commit it - a test fails if a committed `appsettings.json`, Dockerfile, workflow or launch profile mentions it:

| Config key                     | Default | Purpose                                                                                                                                                         |
| ------------------------------ | ------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `LoadTesting:Enabled`          | `false` | Switches the bypass on. A task definition that leaves it out, or passes it blank, runs with it off, so only an environment that needs it (DEV) sets it            |
| `LoadTesting:ExpiresAtUtc`     | none    | When it switches itself off, ISO 8601 (`2026-11-12T18:00:00Z`). At most 7 days ahead; required when `Deployment:Environment` is set. After it, sign-in goes to the identity providers again and sessions it created end on their next request |
| `LoadTesting:CutoffDate`       | `2027-01-31` | Hard stop, set in `appsettings.json` for every environment: from then on LoadTesting is off whatever `Enabled` says, with no 7-day limit. An ISO 8601 date (`2026-12-31`) still allows the whole of that day, UTC, and stops at the following midnight; a date and time (`2026-12-31T18:00:00Z`) stops at that moment. A value that is not an ISO 8601 date keeps LoadTesting off. Once past, the app starts with LoadTesting off (no bypass, banner, `9500` or `LoadTesting=true` tag) and logs warning `9505` if `Enabled` is still true; if it passes while the app runs, it stops as at the end of `ExpiresAtUtc` |
| `Deployment:Environment`       | none    | Optional: `DEV`, `TEST`, `PRE-PROD` or `PROD`. When a task definition sets it, startup fails if LoadTesting is on in `PROD` or any other deployment; the tasks all run as `Production`, so only this label can tell the environments apart |

The user is chosen on the login page, so no user is configured. The earlier one-click version's `LoadTesting:InternalUserName`,
`InternalSsoUserId`, `ExternalUserEmail` and `ExternalSsoUserId` are no longer read, and can be removed.

Startup fails if it is on while `Deployment:Environment` names `PROD` or a deployment other than `DEV`, `TEST` and `PRE-PROD`, or
with `Deployment:Environment` set and no expiry. `Deployment:Environment` itself is optional, so a task definition that leaves it out
is not checked against any deployment and needs no expiry. While it is on, the app logs warning
`9500` at startup, tags every log event `LoadTesting=true`, logs each sign-in (`9501`) by opaque user id (never the email address),
and shows a banner on every page.

Around the app (not in this repo): limit the environment's ingress (WAF or security group) to the load generator and named
testers, because while it is on every visitor can sign in as any user whose email address they know and nobody has to sign in as
themselves; alarm on log event `9500` and page if it appears in `PROD`; make the pipeline reject `LoadTesting__*` in the `PROD` task
definition (the app can refuse `PROD` only where `Deployment__Environment` says so); and use masked or synthetic data. A load script signs in with a GET of `/Account/LoadTestLogin?kind=internal` (or
`kind=external`), which sets the antiforgery cookie and carries the token in the form, then a POST to `/Account/LoadTestLogin` of
`__RequestVerificationToken`, `Kind`, `EmailAddress` and optionally `ReturnUrl`, with the cookies kept; a `302` is a sign-in. Everything
it writes is recorded against the users it signs in as.

## Stored report regeneration (CDC.Web, one-off)

The disease profile reports stored in `[ProfileVersionReport]` that the legacy site generated (TallPDF) hold its old links: the
front page prints the legacy reports address and the section links point at the legacy `*.aspx` pages. A one-off run of the CDC.Web
task replaces them with reports generated now, exactly as the **Regenerate report** link of the Profile reports page does, and then
exits without serving requests (`Features/ReportRegeneration`). It covers the current version of every profile and scenario: as in
legacy, CDC.Api stores reports only for a current version, so a superseded version's reports keep their old links. A report this
application generated (headless Chromium, `/Producer (Skia/PDF ...)`) is left alone, so a run that failed part-way can be started
again and picks up only what is left. Reports are generated one at a time, so run it outside working hours.

| Config key                              | Default | Purpose                                                                                                   |
| --------------------------------------- | ------- | --------------------------------------------------------------------------------------------------------- |
| `StoredReportRegeneration:Mode`         | `Off`   | `DryRun` lists the reports to regenerate (log event `9607`) and changes nothing; `Regenerate` regenerates and stores them. Any other value stops startup |
| `StoredReportRegeneration:ActingUserId` | none    | The `[User].Id` of a profile editor: the reports are regenerated as that user, who CDC.Api checks and records |

Set them only as overrides of a one-off task (`aws ecs run-task` with the CDC.Web task definition and `containerOverrides`
`environment` of `StoredReportRegeneration__Mode` and `StoredReportRegeneration__ActingUserId`; a one-time EventBridge Scheduler
schedule can start it overnight), never on the service. Do a `DryRun` first and compare its count with the `Regenerate` rows of
`src/CDC.Database/Queries/ListStoredProfileReportsWithOldLinks.sql`. The run logs `9600` when it starts, `9608` for each report
regenerated, errors as `9603`, `9604`, `9609` and `9610`, and a summary `9601`; it exits `0` when every report was dealt with, `1`
when any failed (run it again) and `2` when `ActingUserId` is missing. Locally:
`dotnet run --project src/CDC.Web -- StoredReportRegeneration:Mode=DryRun StoredReportRegeneration:ActingUserId=<user id>`.

The reports users uploaded on the Static reports page were made outside D2R2 and cannot be regenerated:
`src/CDC.Database/Queries/ListUploadedReportsWithOldLinks.sql` lists the ones to update by hand and re-upload.


## Spell check (CDC.Web)

The "Spell check" button of a profile text field - a text or long-text answer on Edit Profile Questions, the user guidance on
Edit questions and guidance, a source of further information, a review comment - opens a dialog that replaces the legacy
RadSpell one. It stops at each misspelt word, in its context and with the dictionary's suggestions, and offers Ignore, Ignore
All, Add Custom, Change, Change All, Undo and Close, as the legacy dialog did. A check that runs to the end applies its changes;
closing part-way asks whether to apply them. A page with a Spell check button includes `_SpellCheckDialog.cshtml` and
`wwwroot/js/spell-check.js`.

The dictionary is on the server, so the check does not depend on the browser. `SpellCheckController` (`/SpellCheck/Check`,
`/SpellCheck/Suggest` and `/SpellCheck/AddCustomWord`; JSON, for signed-in users, with the antiforgery token in a header) checks
words against an American English (`en_US`, as the legacy control was set to) Hunspell dictionary embedded in CDC.Web and read
with WeCantSpell.Hunspell. The words added with Add Custom are the legacy `SpellCustomWord` table, reached through CDC.Api
(`GET` and `POST /api/spell-check/custom-words`): anyone signed in has the custom words, and, as in legacy, only a profile
editor, or a contributor or reviewer of any profile, may add one.

WeCantSpell.Hunspell is tri-licensed (MPL 1.1, GPL 2.0 or LGPL 2.1, at the user's choice), and the MPL is the one that suits this
app. The dictionary is derived from SCOWL, and its licence, `src/CDC.Web/Infrastructure/SpellCheck/Dictionaries/en_US.license.txt`,
is published with the app. There are no configuration keys; to check another language, embed its `.aff` and `.dic` files in place
of `en_US.*` (the resource names are in `HunspellWordList`).

## Microsoft Graph (CDC.Web)

`CDC.Graph` is a shared client for Microsoft Graph using the app's own identity (client credentials, no
signed-in user). It requests a token from `https://login.microsoftonline.com/<tenant-id>/oauth2/v2.0/token`
once, caches it in memory, renews it shortly before it expires, and attaches it to every Graph call, so
feature code only asks for data: inject `IGraphClient`. It is registered in `CDC.Web` with
`AddGraphClient()`; `CDC.Api` does not use Graph and holds no Entra or Graph secret.

Today it serves the Maintain global users page, matching the user on `onPremisesSamAccountName` or `employeeId`. The lookup reads the
user from Graph first and sends the email address Graph holds to CDC.Api: when exactly one user record already holds that address,
whatever its username, the form opens for that record (as for an existing user) and saving updates it, so a new record is created only
when no record holds the address. The lookup of a user who is not yet in the system pre-fills the full name from Graph, and if Graph is
off, fails, or finds zero or several matches the lookup goes by the username alone and the name is typed in. Saving a global user,
whether adding or editing, is different: the page reads the user's email address and object id from Graph and the API records both,
with `IsInternal`, on every save. An add that finds a record holding the address updates that record (keeping its stored username)
instead of creating another. Both values are mandatory, so the save is refused with a message, and nothing is written, when Graph is
unavailable or finds no single match, no email address or no usable object id, when the directory account is already linked to another
user, when more than one user record holds the email address, when an edit's address belongs to a different record than the one
being edited, or when the record found is an SSO or user management system account (the API's 400).

| Config key           | Purpose                                                          |
| -------------------- | ---------------------------------------------------------------- |
| `Entra:TenantId`     | Shared Entra ID tenant ID for the app registration used by sign-in and Graph |
| `Entra:ClientId`     | Shared Entra app registration client ID                                         |
| `Entra:ClientSecret` | Shared Entra app registration secret used for both sign-in and Graph           |

The app registration needs the **Application** permission `User.Read.All` with admin consent. Graph reuses the same Entra app registration as the internal sign-in flow, so keep only one secret in local user-secrets / environment variables. Locally:

```powershell
cd src/CDC.Web
dotnet user-secrets set "Entra:TenantId" "<tenant-id>"
dotnet user-secrets set "Entra:ClientId" "<client-id>"
dotnet user-secrets set "Entra:ClientSecret" "<shared-client-secret>"
```

## Code style & pre-commit checks

Formatting and code-style rules are defined in `.editorconfig`; Roslyn analyzers are enabled for every
project via `Directory.Build.props`. A Husky.Net git hook runs `dotnet format --verify-no-changes` against
staged `.cs` files before each commit - if it fails, run `dotnet format` to auto-fix, then re-stage and
commit again.

## Logging & correlation IDs

Both `CDC.Web` and `CDC.Api` log structured JSON to the console only (no file sinks) via Serilog, using
`CompactJsonFormatter`. Locally, that means one JSON object per line in the terminal running `dotnet run`;
in a deployed environment, the same stdout stream is what the container's log driver ships onward - just
follow whatever your environment tails (e.g. `docker logs -f <container>` locally, or the container
platform's own log viewer/tail command elsewhere).

Each log line includes `MachineName`, `EnvironmentName`, and - for anything logged during a request -
`CorrelationId`. To follow a single request end-to-end, filter/grep the log stream for its `CorrelationId`
value.

**Correlation IDs are automatic, not manual.** `CorrelationIdMiddlewareExtensions.UseCorrelationId()`
(in `CDC.Common`, registered in both `Program.cs` files before `UseSerilogRequestLogging()`) reads the
`X-Correlation-Id` request header; if it is missing or not a well-formed GUID, a new one is generated. No
caller is required to supply one, but a caller (e.g. an upstream service, or a manual `curl`/Postman
request) can supply their own GUID to make a request traceable under a known value. The ID is:

- pushed into the Serilog `LogContext` for the lifetime of the request, so every log line carries it,
- echoed back on the response's `X-Correlation-Id` header, and
- forwarded automatically from `CDC.Web` to `CDC.Api` by `CorrelationIdDelegatingHandler`, attached to the
  typed `HttpClient` used for `IApiClient` - so one user action produces the same `CorrelationId` in both
  services' logs.

### Example: logging from application code

Inject `ILogger<T>` and log with a structured message template - never string interpolation - so the
values stay queryable as real JSON fields rather than being flattened into the message text:

```csharp
public sealed class SpeciesService(ISpeciesRepository repository, ILogger<SpeciesService> logger)
{
    public async Task<Result<Species>> UpdateAnswerDataAsync(Guid speciesId, SpeciesAnswerData data)
    {
        logger.LogInformation("Updating species {SpeciesId} with {FieldCount} answered fields", speciesId, data.Fields.Count);

        var result = await repository.UpdateAnswerDataAsync(speciesId, data);

        if (result.IsFailure)
        {
            logger.LogWarning("Species {SpeciesId} update rejected: {Reason}", speciesId, result.Error);
        }

        return result;
    }
}
```

Because `CorrelationId` is already in the Serilog `LogContext` for the current request (see above), both
log lines above are automatically enriched with it - no need to pass it around manually. The resulting
CloudWatch Logs Insights query to see everything that happened for one update, across both log lines:

```
fields @timestamp, CorrelationId, SpeciesId, @message
| filter SpeciesId = "â€¦"
| sort @timestamp asc
```

