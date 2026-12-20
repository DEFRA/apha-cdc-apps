using System.Data;
using CDC.Api.Infrastructure;
using CDC.Api.Infrastructure.Repositories;
using CDC.Api.Tests.Fakes;
using FluentAssertions;

namespace CDC.Api.Tests.ReviewNotifications;

public sealed class ReviewNotificationsRepositoryTests : IDisposable
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid VersionId = Guid.NewGuid();

    private readonly FakeDbConnection connection = new();

    public void Dispose() => connection.Dispose();

    private ReviewNotificationsRepository CreateRepository() => new(new StubConnectionFactory(connection));

    private void ScriptUsers(params object?[][] rows) => connection.Script(
        ReviewNotificationsRepository.UsersQuery,
        new FakeCommandScript { ResultSets = [new FakeResultSet(["Id", "FullName", "EmailAddress", "IsProfileEditor"], rows)] });

    private void ScriptProfiles(params object?[][] rows) => connection.Script(
        ReviewNotificationsRepository.ProfilesQuery,
        new FakeCommandScript
        {
            ResultSets =
            [
                new FakeResultSet(["UserId", "ProfileVersionId", "ProfileTitle", "ScenarioTitle", "VersionMajor", "VersionMinor", "HasPublishedVersion"], rows)
            ]
        });

    private void ScriptSections(params object?[][] rows) => connection.Script(
        ReviewNotificationsRepository.SectionsQuery,
        new FakeCommandScript
        {
            ResultSets =
            [
                new FakeResultSet(
                    [
                        "UserId", "ProfileVersionId", "ShortName", "SectionNumber", "TechnicalReviewStatus",
                        "PolicyReviewStatus", "AuthorReviewStatus", "NextTechnicalReview", "NextPolicyReview", "NextAuthorReview"
                    ],
                    rows)
            ]
        });

    [Fact]
    public async Task GetUsersDueReviewAsync_ReturnsEmpty_WhenNoUsersDue()
    {
        ScriptUsers();
        ScriptProfiles();
        ScriptSections();

        var result = await CreateRepository().GetUsersDueReviewAsync(CancellationToken.None);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetUsersDueReviewAsync_GroupsProfilesAndSectionsPerUser()
    {
        var due = new DateTime(2026, 10, 25);
        ScriptUsers([UserId, "Ann Reviewer", "ann@example.test", true]);
        ScriptProfiles(
            [UserId, VersionId, "Anthrax", null, (byte)2, (byte)1, true],
            [Guid.NewGuid(), Guid.NewGuid(), "Other user's profile", null, (byte)1, (byte)0, false]);
        ScriptSections(
            [UserId, VersionId, "Second", 2, "Active", null, null, due, null, null],
            [UserId, VersionId, "First", 1, null, "Proposed", "Complete", null, due, due]);

        var result = await CreateRepository().GetUsersDueReviewAsync(CancellationToken.None);

        var user = result.Should().ContainSingle().Subject;
        user.FullName.Should().Be("Ann Reviewer");
        user.EmailAddress.Should().Be("ann@example.test");
        user.IsProfileEditor.Should().BeTrue();
        var profile = user.Profiles.Should().ContainSingle().Subject;
        profile.Title.Should().Be("Anthrax");
        profile.Version.Should().Be("2.1");
        profile.HasPublishedVersion.Should().BeTrue();
        profile.Sections.Select(s => s.Name).Should().Equal("First", "Second");
        profile.Sections[0].Policy.Should().Be(new Features.ReviewNotifications.Dtos.ReviewItem(due, "Proposed"));
        profile.Sections[0].Author.Status.Should().Be("Complete");
        profile.Sections[1].Technical.NextReview.Should().Be(due);
    }

    [Fact]
    public async Task GetUsersDueReviewAsync_OmitsUsersWithNoSections()
    {
        ScriptUsers([UserId, "Ann", "ann@example.test", false]);
        ScriptProfiles([UserId, VersionId, "Anthrax", "Scenario", (byte)1, (byte)0, false]);
        ScriptSections();

        var result = await CreateRepository().GetUsersDueReviewAsync(CancellationToken.None);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetUsersDueReviewAsync_KeepsOnlyTheReviewTheRoleOwns()
    {
        var due = new DateTime(2026, 10, 25);
        ScriptUsers([UserId, "Ann", "ann@example.test", false]);
        connection.Script(
            ReviewNotificationsRepository.ProfilesQuery,
            new FakeCommandScript
            {
                ResultSets =
                [
                    new FakeResultSet(
                        ["UserId", "ProfileVersionId", "ProfileTitle", "ScenarioTitle", "VersionMajor", "VersionMinor", "HasPublishedVersion", "RoleName"],
                        [[UserId, VersionId, "Anthrax", null, (byte)1, (byte)0, true, "Policy reviewer"]])
                ]
            });
        ScriptSections([UserId, VersionId, "Case definition", 3, "Active", "Active", "Active", due, due, due]);

        var result = await CreateRepository().GetUsersDueReviewAsync(CancellationToken.None);

        var section = result.Single().Profiles.Single().Sections.Single();
        section.Policy.Should().Be(new Features.ReviewNotifications.Dtos.ReviewItem(due, "Active"));
        section.Technical.Should().Be(new Features.ReviewNotifications.Dtos.ReviewItem(null, null));
        section.Author.Should().Be(new Features.ReviewNotifications.Dtos.ReviewItem(null, null));
    }

    [Theory]
    [InlineData("Technical reviewer", true, false, false)]
    [InlineData("VA reviewer", false, true, false)]
    [InlineData("Policy reviewer", false, false, true)]
    [InlineData("Unknown reviewer", true, true, true)]
    public async Task GetUsersDueReviewAsync_FiltersReviewsByProfileRole(
        string roleName,
        bool includeAuthor,
        bool includeVa,
        bool includePolicy)
    {
        var due = new DateTime(2026, 10, 25);
        ScriptUsers([UserId, "Ann", "ann@example.test", false]);
        connection.Script(
            ReviewNotificationsRepository.ProfilesQuery,
            new FakeCommandScript
            {
                ResultSets =
                [
                    new FakeResultSet(
                        ["UserId", "ProfileVersionId", "ProfileTitle", "ScenarioTitle", "VersionMajor", "VersionMinor", "HasPublishedVersion", "RoleName"],
                        [[UserId, VersionId, "Anthrax", null, (byte)1, (byte)0, true, roleName]])
                ]
            });
        ScriptSections([UserId, VersionId, "Case definition", 3, "Active", "Active", "Active", due, due, due]);

        var result = await CreateRepository().GetUsersDueReviewAsync(CancellationToken.None);

        var section = result.Single().Profiles.Single().Sections.Single();
        section.Author.NextReview.HasValue.Should().Be(includeAuthor);
        section.Technical.NextReview.HasValue.Should().Be(includeVa);
        section.Policy.NextReview.HasValue.Should().Be(includePolicy);
    }

    [Fact]
    public void UsersQuery_ExcludesUnsubscribedUsers()
    {
        ReviewNotificationsRepository.UsersQuery.Should().Contain("SubscribedToReviewEmails = 1");
    }

    private sealed class StubConnectionFactory(FakeDbConnection connection) : IDbConnectionFactory
    {
        public IDbConnection CreateConnection() => connection;
    }
}
