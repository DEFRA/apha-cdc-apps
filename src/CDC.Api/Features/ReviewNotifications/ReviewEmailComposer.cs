using System.Globalization;
using System.Text;
using CDC.Api.Features.ReviewNotifications.Dtos;
using CDC.Api.Features.ReviewNotifications.Interfaces;
using static CDC.Api.Features.ReviewNotifications.NotifyMarkdown;

namespace CDC.Api.Features.ReviewNotifications;

/// <summary>
/// Builds the <c>((body))</c> of the review reminder as GOV.UK Notify markdown, following the legacy D2R2
/// <c>ReviewEmail</c>. The Notify template holds the greeting, the instructions and the support mailbox. Notify cannot
/// show tables, so each legacy table row is a bullet. The comparison report is a link that CDC.Web generates, not an attachment.
/// </summary>
public static class ReviewEmailComposer
{
    /// <summary>Subject line, unchanged from the legacy email.</summary>
    public const string Subject = "D2R2 - Profile review request";

    /// <summary>CDC.Web page that lists every revision date of a profile.</summary>
    internal const string RevisionDatesPath = "/SurveillanceProfiles/EditProfileAllRevisionDates";

    /// <summary>CDC.Web handler that builds the draft-against-published comparison PDF when the link is opened.</summary>
    internal const string ComparisonPath = "/DiseaseProfiles/CompareVersions";

    private const int ReminderWindowDays = 14;

    private const string DateFormat = "d MMMM yyyy";

    /// <summary>Composes the reminder for one user.</summary>
    /// <param name="user">The user and their due profile sections.</param>
    /// <param name="now">The current date and time, used to decide which reviews are due or overdue.</param>
    /// <param name="homePageUrl">The address D2R2 is opened at (<c>App:BaseUrl</c>); links are omitted when it is empty or not a web address.</param>
    /// <param name="supportMailbox">Mailbox shown to recipients who need help or did not expect the email.</param>
    /// <returns>The message, or <see langword="null"/> when the user has no overdue or due soon review of their own.</returns>
    public static EmailMessage? Compose(ReviewDueUser user, DateTime now, string homePageUrl, string supportMailbox = "D2R2@defra.gov.uk")
    {
        var hasHomePage = TryGetWebUri(homePageUrl, out var homePage);
        var baseUri = hasHomePage ? homePage : null;

        // Sorted on the cleaned title: the stored HTML tags would otherwise decide the order.
        var profiles = user.Profiles
            .Select(p => (Profile: p, Reviews: CollectReviews(p, now)))
            .Where(x => x.Reviews.Count > 0)
            .OrderBy(x => Clean(x.Profile.Title), StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (profiles.Count == 0)
        {
            return null;
        }

        var allReviews = profiles.SelectMany(x => x.Reviews).ToList();
        var body = new StringBuilder();

        body.Append("# Profile reviews to action\n\n")
            .Append(Summary(allReviews.Count(r => r.Overdue), allReviews.Count(r => !r.Overdue), profiles.Count)).Append("\n\n");

        if (baseUri is not null)
        {
            body.Append("[Open D2R2](").Append(baseUri.AbsoluteUri).Append(")\n\n");
        }

        foreach (var (profile, reviews) in profiles)
        {
            AppendProfile(body, profile, reviews, baseUri);
        }

        AppendInstructions(body, supportMailbox, user.IsProfileEditor);

        return new EmailMessage(user.EmailAddress, Clean(user.FullName), Subject, body.ToString().TrimEnd());
    }

    private static string Summary(int overdue, int dueSoon, int profiles)
    {
        var parts = new List<string>();
        if (overdue > 0)
        {
            parts.Add($"{overdue} overdue");
        }

        if (dueSoon > 0)
        {
            parts.Add($"{dueSoon} due soon");
        }

        var total = overdue + dueSoon;
        var noun = total == 1 ? "review" : "reviews";

        return $"You have {string.Join(" and ", parts)} {noun}" +
               $" across {profiles} {(profiles == 1 ? "profile" : "profiles")}.";
    }

    private static void AppendProfile(StringBuilder body, ReviewDueProfile profile, List<DueReview> reviews, Uri? baseUri)
    {
        var title = Clean(string.IsNullOrEmpty(profile.ScenarioTitle)
            ? $"{profile.Title} - version {profile.Version} (draft)"
            : $"{profile.Title} ({profile.ScenarioTitle}) - version {profile.Version} (draft)");

        body.Append("## ").Append(title).Append("\n\n");

        if (baseUri is not null && profile.ProfileId != Guid.Empty)
        {
            var reviewDates = new Uri(baseUri, $"{RevisionDatesPath}/{profile.ProfileId}");
            body.Append("[Open the revision dates for this profile](").Append(reviewDates.AbsoluteUri).Append(")\n");

            if (profile.HasPublishedVersion)
            {
                var comparison = new Uri(baseUri, $"{ComparisonPath}?handler=Review&profileId={profile.ProfileId}");
                body.Append("[Download the changes since the published version (PDF)](").Append(comparison.AbsoluteUri).Append(")\n");
            }

            body.Append('\n');
        }

        AppendGroup(body, "Overdue:", reviews.Where(r => r.Overdue));
        AppendGroup(body, "Due soon:", reviews.Where(r => !r.Overdue));
    }

    private static void AppendGroup(StringBuilder body, string heading, IEnumerable<DueReview> reviews)
    {
        var list = reviews.ToList();
        if (list.Count == 0)
        {
            return;
        }

        body.Append(heading).Append("\n\n");

        foreach (var review in list)
        {
            // Clean removes '*' from stored text, so a section name cannot open or close the emphasis.
            body.Append("* **").Append(review.Number.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Clean(review.Name))
                .Append("** - ").Append(review.Type).Append(" review, *due ")
                .Append(review.Date.ToString(DateFormat, CultureInfo.InvariantCulture)).Append("*\n");
        }

        body.Append('\n');
    }

    // Only a profile editor can change a review's status, so step 3 is left out for everyone else.
    private static void AppendInstructions(StringBuilder body, string supportMailbox, bool canSetStatus)
    {
        body.Append("---\n\n")
            .Append("## How to update a review\n\n")
            .Append("After completing an author, veterinary adviser (VA) or policy review:\n\n")
            .Append("1. Open the revision dates using the link under the profile name. Or find the profile on the search page, select the Browse link and then the revision dates tab.\n")
            .Append("2. Find the section and review type.\n");

        if (canSetStatus)
        {
            body.Append("3. Set the status to Complete using the drop-down list.\n");
        }

        body.Append('\n')
            .Append("If you have a problem accessing the D2R2 application, or are not sure why you have received this email, please contact us by emailing the D2R2 mailbox:\n")
            .Append(supportMailbox);
    }

    private static List<DueReview> CollectReviews(ReviewDueProfile profile, DateTime now) =>
        profile.Sections
            .SelectMany(s => new[]
            {
                // Same order as the legacy table columns.
                ToDueReview(s, "VA", s.Technical, now),
                ToDueReview(s, "policy", s.Policy, now),
                ToDueReview(s, "author", s.Author, now)
            })
            .OfType<DueReview>()
            .OrderBy(r => r.Number)
            .ToList();

    // Complete reviews, undated reviews and reviews outside the window are not reminders.
    private static DueReview? ToDueReview(ReviewDueSection section, string type, ReviewItem item, DateTime now)
    {
        if (item.NextReview is not { } date || item.Status is null || item.Status == "Complete" || date >= now.AddDays(ReminderWindowDays))
        {
            return null;
        }

        return new DueReview(section.Number, section.Name, type, date, date.Date < now.Date);
    }

    private sealed record DueReview(int Number, string Name, string Type, DateTime Date, bool Overdue);
}
