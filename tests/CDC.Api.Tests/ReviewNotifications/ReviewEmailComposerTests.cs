using CDC.Api.Features.ReviewNotifications;
using CDC.Api.Features.ReviewNotifications.Dtos;
using FluentAssertions;

namespace CDC.Api.Tests.ReviewNotifications;

public class ReviewEmailComposerTests
{
    private static readonly DateTime Today = new(2026, 10, 20);
    private static readonly ReviewItem None = new(null, null);

    private static string Options(string url = "https://d2r2.example.test/") => url;

    private static ReviewDueUser UserWith(string name, string? scenario, ReviewDueSection section, bool hasPublishedVersion = true) => new(
        Guid.NewGuid(),
        name,
        "reviewer@example.test",
        [new ReviewDueProfile(Guid.NewGuid(), Guid.NewGuid(), "Anthrax", scenario, "2.1", [section], hasPublishedVersion)]);

    private static ReviewDueSection Section(ReviewItem author, ReviewItem? technical = null, ReviewItem? policy = null, int number = 3, string name = "Transmission") =>
        new(number, name, author, technical ?? None, policy ?? None);

    private static string Body(ReviewDueUser user, string? url = null) => ReviewEmailComposer.Compose(user, Today, url ?? Options())!.Body;

    [Fact]
    public void Compose_AddressesTheReviewerWithTheUnchangedSubject()
    {
        var message = ReviewEmailComposer.Compose(UserWith("Ann Reviewer", null, Section(new ReviewItem(Today, "Active"))), Today, Options())!;

        message.ToAddress.Should().Be("reviewer@example.test");
        message.ToName.Should().Be("Ann Reviewer");
        message.Subject.Should().Be("D2R2 - Profile review request");
    }

    [Fact]
    public void Compose_PutsSummaryAndHomeLinkFirst_AndInstructionsLast()
    {
        var body = Body(UserWith("Ann", null, Section(new ReviewItem(Today, "Active"))));

        body.Should().StartWith("# Profile reviews to action\n\nYou have 1 due soon review across 1 profile.\n\n[Open D2R2](https://d2r2.example.test/)\n\n---\n\n# Anthrax - version 2.1 (draft)");
        body.IndexOf("## How to update a review", StringComparison.Ordinal).Should().BeGreaterThan(body.IndexOf("# Anthrax - version", StringComparison.Ordinal));
        body.Should().EndWith("D2R2 mailbox:\nD2R2@defra.gov.uk");
    }

    [Fact]
    public void Compose_SummarisesOverdueAndDueSoonAcrossProfiles_WithoutCountsInHeadings()
    {
        var overdue = Section(new ReviewItem(Today.AddDays(-1), "Active"), number: 1);
        var dueSoon = Section(new ReviewItem(Today.AddDays(2), "Active"), new ReviewItem(Today.AddDays(3), "Active"), number: 2);
        var template = UserWith("Ann", null, overdue).Profiles[0];
        var user = UserWith("Ann", null, overdue) with
        {
            Profiles = [template, template with { Title = "Brucellosis", Sections = [dueSoon] }]
        };

        var body = Body(user);

        body.Should().StartWith("# Profile reviews to action\n\nYou have 1 overdue and 2 due soon reviews across 2 profiles.")
            .And.NotContain("Overdue: 1").And.NotContain("Due soon: 2");
    }

    [Fact]
    public void Compose_WritesEachReviewAsAHeadingWithItsDate_ThenTheReviewAndStatus()
    {
        var section = Section(new ReviewItem(Today, "Active"), policy: new ReviewItem(Today.AddDays(-2), "Active"), number: 3, name: "Case definition");

        var body = Body(UserWith("Ann", null, section));

        body.Should().Contain("## 3 Case definition - 18 October 2026\n\nPolicy review: overdue\n\n")
            .And.Contain("## 3 Case definition - 20 October 2026\n\nAuthor review: due soon\n\n");
    }

    [Fact]
    public void Compose_ListsEachProfilesReviewsBySectionNumber_WithoutBulletsOrEmphasisMarkup()
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active"), number: 7, name: "Treatment"));
        var profile = user.Profiles[0];
        user = user with
        {
            Profiles = [profile with { Sections = [Section(new ReviewItem(Today, "Active"), number: 7, name: "Treatment"), Section(new ReviewItem(Today, "Active"), number: 2, name: "Aetiology")] }]
        };

        var body = Body(user);

        body.IndexOf("## 2 Aetiology", StringComparison.Ordinal).Should().BeLessThan(body.IndexOf("## 7 Treatment", StringComparison.Ordinal));
        body.Should().NotContain("**").And.NotContain("\n* ").And.NotContain("Overdue:").And.NotContain("Due soon:");
    }

    [Fact]
    public void Compose_ShowsEachProfilesCountOfOverdueAndDueSoonReviews()
    {
        var overdue = Section(new ReviewItem(Today.AddDays(-1), "Active"), new ReviewItem(Today.AddDays(-2), "Active"), number: 1);
        var dueSoon = Section(new ReviewItem(Today.AddDays(2), "Active"), number: 2);
        var user = UserWith("Ann", null, overdue);
        var template = user.Profiles[0];
        user = user with { Profiles = [template with { Sections = [overdue, dueSoon] }, template with { Title = "Brucellosis", Sections = [dueSoon] }] };

        var body = Body(user);

        body.Should().Contain("# Anthrax - version 2.1 (draft)").And.Contain("2 overdue, 1 due soon\n\n")
            .And.Contain("# Brucellosis - version 2.1 (draft)").And.Contain("\n1 due soon\n\n");
    }

    [Fact]
    public void Compose_SeparatesEachProfileWithARule()
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active")));
        var template = user.Profiles[0];
        user = user with { Profiles = [template, template with { Title = "Brucellosis" }] };

        var body = Body(user);

        body.Should().Contain("---\n\n# Anthrax - version").And.Contain("---\n\n# Brucellosis - version");
    }

    [Fact]
    public void Compose_ShowsTheSetStatusStep_OnlyToProfileEditors()
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active")));

        var editorBody = Body(user with { IsProfileEditor = true });
        editorBody.Should().Contain("2. Find the section and review type.\n3. Set the status to Complete using the drop-down list.\n\nIf you have");

        var otherBody = Body(user);
        otherBody.Should().Contain("1. Open the revision dates").And.Contain("2. Find the section and review type.\n\nIf you have");
        otherBody.Should().NotContain("3. ").And.NotContain("Set the status to Complete");
    }

    [Fact]
    public void Compose_LinksProfileToItsRevisionDatesAndComparison()
    {
        var profileId = Guid.NewGuid();
        var user = new ReviewDueUser(Guid.NewGuid(), "Ann", "a@example.test",
            [new ReviewDueProfile(profileId, Guid.NewGuid(), "Anthrax", null, "2.1", [Section(new ReviewItem(Today, "Active"))], true)]);

        Body(user)
            .Should().Contain($"[Open the revision dates for this profile](https://d2r2.example.test/SurveillanceProfiles/EditProfileAllRevisionDates/{profileId})")
            .And.Contain($"[Download the changes since the published version (PDF)](https://d2r2.example.test/DiseaseProfiles/CompareVersions?handler=Review&profileId={profileId})");
    }

    [Fact]
    public void Compose_OmitsComparisonLink_WhenTheProfileHasNoPublishedVersion()
    {
        Body(UserWith("Ann", null, Section(new ReviewItem(Today, "Active")), hasPublishedVersion: false)).Should().NotContain("CompareVersions");
    }

    [Fact]
    public void Compose_StripsHtmlFromProfileTitles()
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active")));
        user = user with { Profiles = [user.Profiles[0] with { Title = "<p>Goat Pox</p>" }] };

        Body(user).Should().Contain("# Goat Pox - version 2.1 (draft)");
    }

    [Fact]
    public void Compose_OrdersProfilesByTheirCleanedTitle()
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active")));
        var template = user.Profiles[0];
        user = user with
        {
            Profiles = [template with { Title = "<p>Z test clone</p>" }, template with { Title = "<p>Z test</p>" }]
        };

        var body = Body(user);

        body.IndexOf("# Z test - version", StringComparison.Ordinal)
            .Should().BeLessThan(body.IndexOf("# Z test clone - version", StringComparison.Ordinal));
    }

    [Fact]
    public void Compose_IncludesScenarioTitle_WhenPresent()
    {
        Body(UserWith("Ann", "Scenario A", Section(new ReviewItem(Today, "Active")))).Should().Contain("Anthrax (Scenario A) - version 2.1 (draft)");
    }

    [Fact]
    public void Compose_ExcludesCompletedReviews_FromListAndCounts()
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active"), policy: new ReviewItem(Today.AddDays(-3), "Complete")));

        var body = Body(user);

        body.Should().Contain("You have 1 due soon review")
            .And.NotContain("Policy review");
    }

    [Fact]
    public void Compose_ReturnsNull_WhenNothingIsDueOrOverdue()
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today.AddDays(-3), "Complete"), new ReviewItem(Today.AddDays(14), "Active"), new ReviewItem(null, "Active")));

        ReviewEmailComposer.Compose(user, Today, Options()).Should().BeNull();
    }

    [Theory]
    [InlineData("Active", -1, "overdue", "19 October 2026")]
    [InlineData("Proposed", -30, "overdue", "20 September 2026")]
    [InlineData("Active", 5, "due soon", "25 October 2026")]
    [InlineData("Proposed", 13, "due soon", "2 November 2026")]
    public void Compose_StatesWhetherEachReviewIsOverdueOrDueSoon(string status, int daysFromToday, string expectedStatus, string expectedDate)
    {
        var body = Body(UserWith("Ann", null, Section(new ReviewItem(Today.AddDays(daysFromToday), status))));

        body.Should().Contain($"## 3 Transmission - {expectedDate}\n\nAuthor review: {expectedStatus}");
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData("Active", 14)]
    public void Compose_LeavesOutReviews_WithNoStatusOrOutsideTheTwoWeekWindow(string? status, int daysFromToday)
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active"), new ReviewItem(Today.AddDays(daysFromToday), status)));

        Body(user).Should().NotContain("VA review");
    }

    [Fact]
    public void Compose_StripsMarkupFromUserSuppliedText()
    {
        var user = UserWith("<b>Ann</b> [x](http://evil.test)", null, Section(new ReviewItem(Today, "Active")));

        ReviewEmailComposer.Compose(user, Today, Options())!.ToName.Should().NotContainAny("<", ">", "[", "]");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("javascript:alert(1)")]
    public void Compose_OmitsLinks_WhenUrlMissingOrUnsafe(string url)
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active")));

        Body(user, url).Should().NotContain("Open D2R2").And.NotContain("http");
    }

    [Fact]
    public void Compose_RemovesLiteralLeadingBullets_FromProfileTitles()
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active")));
        user = user with { Profiles = [user.Profiles[0] with { Title = "<p>&bull; Goat Pox</p>" }] };

        Body(user).Should().Contain("# Goat Pox - version 2.1 (draft)")
            .And.NotContain("&bull;").And.NotContain("• Goat Pox");
    }

    [Fact]
    public void Compose_RemovesLiteralLeadingBullets_FromSectionNames()
    {
        var section = Section(new ReviewItem(Today, "Active"), number: 3, name: "• Case definition");

        var body = Body(UserWith("Ann", null, section));

        body.Should().Contain("## 3 Case definition - 20 October 2026")
            .And.NotContain("3 • Case definition")
            .And.NotContain("3 · Case definition");
    }

    [Theory]
    [InlineData("**Case** definition")]
    [InlineData("Case *definition*")]
    [InlineData("Case definition*")]
    public void Compose_StripsAsterisksFromSectionNames(string sectionName)
    {
        var section = Section(new ReviewItem(Today, "Active"), number: 3, name: sectionName);

        var body = Body(UserWith("Ann", null, section));

        body.Should().Contain("## 3 Case definition - 20 October 2026").And.NotContain("*");
    }

    [Theory]
    [InlineData("<p>&#8226; Goat Pox</p>")]
    [InlineData("<ul><li>● Goat Pox</li></ul>")]
    [InlineData("- Goat Pox")]
    [InlineData("– Goat Pox")]
    [InlineData("&amp;bull; Goat Pox")]
    public void Compose_RemovesAllLeadingListMarkers_FromProfileTitles(string title)
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active")));
        user = user with { Profiles = [user.Profiles[0] with { Title = title }] };

        var body = Body(user);

        body.Should().Contain("# Goat Pox - version 2.1 (draft)")
            .And.NotContain("# • Goat Pox")
            .And.NotContain("# ● Goat Pox")
            .And.NotContain("# - Goat Pox")
            .And.NotContain("# – Goat Pox");
    }

    [Fact]
    public void Compose_IncludesSupportMailbox_WithoutAddingGreeting()
    {
        var body = Body(UserWith("Ann", null, Section(new ReviewItem(Today, "Active"))));

        body.Should().StartWith("# Profile reviews to action")
            .And.Contain("D2R2 mailbox:\nD2R2@defra.gov.uk")
            .And.NotContain("Dear");
    }

    [Theory]
    [InlineData("\uf0b7 Goat Pox")]
    [InlineData("&#x2022; Goat Pox")]
    [InlineData("&amp;bull; Goat Pox")]
    [InlineData("<ul><li><b>•</b> Goat Pox</li></ul>")]
    public void Compose_RemovesUnicodeAndEncodedListMarkers_FromProfileTitles(string title)
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active")));
        user = user with { Profiles = [user.Profiles[0] with { Title = title }] };

        Body(user).Should().Contain("# Goat Pox - version 2.1 (draft)");
    }

    [Fact]
    public void Compose_MatchesTheAgreedReminderLayout()
    {
        var user = new ReviewDueUser(
            Guid.NewGuid(),
            "Jane Smith",
            "jane@example.test",
            [
                new ReviewDueProfile(
                    Guid.NewGuid(), Guid.NewGuid(), "Anthrax", "Cattle", "1.2",
                    [Section(None, technical: None, policy: new ReviewItem(Today.AddDays(-20), "Active"), number: 3, name: "Case definition")],
                    true),
                new ReviewDueProfile(
                    Guid.NewGuid(), Guid.NewGuid(), "Brucellosis", null, "2.0",
                    [Section(None, technical: new ReviewItem(Today.AddDays(2), "Active"), number: 4, name: "Diagnosis")],
                    false)
            ]);

        var body = Body(user);

        body.Should().StartWith("# Profile reviews to action\n\nYou have 1 overdue and 1 due soon reviews across 2 profiles.");
        body.Should().Contain("[Open D2R2](https://d2r2.example.test/)");
        body.Should().Contain("# Anthrax (Cattle) - version 1.2 (draft)");
        body.Should().Contain("[Open the revision dates for this profile]");
        body.Should().Contain("[Download the changes since the published version (PDF)]");
        body.Should().Contain("# Brucellosis - version 2.0 (draft)");
        body.Should().Contain("## 3 Case definition - 30 September 2026\n\nPolicy review: overdue");
        body.Should().Contain("## 4 Diagnosis - 22 October 2026\n\nVA review: due soon");
        body.Should().Contain("## How to update a review");
        body.Should().Contain("D2R2 mailbox:\nD2R2@defra.gov.uk");
        body.Should().NotContain("Dear");
    }

    [Theory]
    [InlineData("<p>• • Goat Pox</p>")]
    [InlineData("<ul><li>•</li><li>• Goat Pox</li></ul>")]
    [InlineData("* * Goat Pox")]
    public void Compose_GoatPoxIsOneBoldNotifyHeadingWithNoBullet(string title)
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active")));
        user = user with { Profiles = [user.Profiles[0] with { Title = title, Version = "0.16" }] };

        var body = Body(user);

        body.Should().Contain("# Goat Pox - version 0.16 (draft)")
            .And.NotContain("# • • Goat Pox")
            .And.NotContain("# * * Goat Pox")
            .And.NotContain("\n* Goat Pox")
            .And.NotContain("**Goat Pox");
    }

    [Fact]
    public void Compose_AC1_PutsSummaryAndLinksBeforeProfileAndInstructionsLast()
    {
        var profileId = Guid.NewGuid();
        var user = new ReviewDueUser(Guid.NewGuid(), "Ann", "ann@example.test",
            [new ReviewDueProfile(profileId, Guid.NewGuid(), "Anthrax", null, "2.1", [Section(new ReviewItem(Today, "Active"))], true)]);

        var body = Body(user);
        var summary = body.IndexOf("You have", StringComparison.Ordinal);
        var openD2r2 = body.IndexOf("[Open D2R2]", StringComparison.Ordinal);
        var profileTitle = body.IndexOf("# Anthrax", StringComparison.Ordinal);
        var revisionLink = body.IndexOf("[Open the revision dates for this profile]", StringComparison.Ordinal);
        var instructions = body.IndexOf("## How to update a review", StringComparison.Ordinal);

        summary.Should().BeGreaterThanOrEqualTo(0);
        openD2r2.Should().BeGreaterThan(summary);
        profileTitle.Should().BeGreaterThan(openD2r2);
        revisionLink.Should().BeGreaterThan(profileTitle);
        instructions.Should().BeGreaterThan(revisionLink);
    }

    [Fact]
    public void Compose_RemovesAProfileTitleThatContainsOnlyAListMarker()
    {
        var user = UserWith("Ann", null, Section(new ReviewItem(Today, "Active")));
        user = user with { Profiles = [user.Profiles[0] with { Title = "<p>&bull;</p>" }] };

        var body = Body(user);

        body.Should().Contain("# version 2.1 (draft)").And.NotContain("&bull;").And.NotContain("•");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<p>&bull;</p>")]
    public void Clean_ReturnsEmpty_WhenNoVisibleTextRemains(string? value)
    {
        NotifyMarkdown.Clean(value!).Should().BeEmpty();
    }

    [Theory]
    [InlineData("○ Goat Pox")]
    [InlineData("◦ Goat Pox")]
    [InlineData("▪ Goat Pox")]
    [InlineData("▫ Goat Pox")]
    [InlineData("■ Goat Pox")]
    [InlineData("□ Goat Pox")]
    [InlineData("‣ Goat Pox")]
    [InlineData("∙ Goat Pox")]
    [InlineData("· Goat Pox")]
    [InlineData("⁃ Goat Pox")]
    [InlineData("⁕ Goat Pox")]
    public void Clean_RemovesEverySupportedLeadingBulletMarker(string value)
    {
        NotifyMarkdown.Clean(value).Should().Be("Goat Pox");
    }
}
