using CDC.Api.Application;
using CDC.Api.Features.ReviewNotifications;
using CDC.Api.Features.ReviewNotifications.Dtos;
using CDC.Api.Features.ReviewNotifications.Interfaces;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace CDC.Api.Tests.ReviewNotifications;

public class ReviewNotificationsJobTests
{
    private readonly Mock<IReviewNotificationsRepository> repository = new();
    private readonly Mock<IEmailSender> sender = new();
    private readonly Mock<ILogger<ReviewNotificationsJob>> logger = new();

    public ReviewNotificationsJobTests() =>
        logger.Setup(log => log.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

    private readonly ReviewNotificationsOptions options = new();

    private ReviewNotificationsJob CreateJob() => new(
        repository.Object,
        sender.Object,
        Options.Create(options),
        Options.Create(new AppOptions { BaseUrl = "https://d2r2.example.test/" }),
        TimeProvider.System,
        logger.Object);

    private static ReviewDueUser User(string name, string email)
    {
        var due = new ReviewItem(DateTime.Today.AddDays(-1), "Active");

        return new(
            Guid.NewGuid(),
            name,
            email,
            [new ReviewDueProfile(Guid.NewGuid(), Guid.NewGuid(), "Anthrax", null, "1.0", [new ReviewDueSection(1, "Intro", due, due, due)])]);
    }

    [Fact]
    public async Task RunAsync_SendsToTestRecipient_WhenConfigured()
    {
        options.TestRecipient = "tester@example.test";
        repository.Setup(r => r.GetUsersDueReviewAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User("Ann", "ann@example.test")]);

        await CreateJob().RunAsync(CancellationToken.None);

        sender.Verify(s => s.SendAsync(It.Is<EmailMessage>(m => m.ToAddress == "tester@example.test" && m.ToName == "Ann"), It.IsAny<CancellationToken>()), Times.Once);
        sender.Verify(s => s.SendAsync(It.Is<EmailMessage>(m => m.ToAddress == "ann@example.test"), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_ListsAllThreeReviewTypes()
    {
        repository.Setup(r => r.GetUsersDueReviewAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User("Ann", "ann@example.test")]);
        EmailMessage? message = null;
        sender.Setup(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((m, _) => message = m);

        await CreateJob().RunAsync(CancellationToken.None);

        message!.Body.Should().Contain("VA review").And.Contain("policy review").And.Contain("author review");
    }

    [Fact]
    public async Task RunAsync_LogsReminderSentAndCompletion_WhenProcessingSucceeds()
    {
        repository.Setup(r => r.GetUsersDueReviewAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User("Ann", "ann@example.test")]);

        await CreateJob().RunAsync(CancellationToken.None);

        VerifyLogged(LogLevel.Information, Times.Exactly(3));
        VerifyErrorLogged(Times.Never());
    }

    [Fact]
    public async Task RunAsync_SendsNothing_WhenNoReviewsDue()
    {
        repository.Setup(r => r.GetUsersDueReviewAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var result = await CreateJob().RunAsync(CancellationToken.None);

        result.Should().BeTrue();
        sender.Verify(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_SendsOneEmailPerDueUser()
    {
        repository.Setup(r => r.GetUsersDueReviewAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User("Ann", "ann@example.test"), User("Bob", "bob@example.test")]);

        var result = await CreateJob().RunAsync(CancellationToken.None);

        result.Should().BeTrue();
        sender.Verify(s => s.SendAsync(It.Is<EmailMessage>(m => m.ToAddress == "ann@example.test" && m.Subject == ReviewEmailComposer.Subject), It.IsAny<CancellationToken>()), Times.Once);
        sender.Verify(s => s.SendAsync(It.Is<EmailMessage>(m => m.ToAddress == "bob@example.test"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RunAsync_ContinuesAndReturnsFalse_WhenOneSendFails()
    {
        repository.Setup(r => r.GetUsersDueReviewAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User("Ann", "ann@example.test"), User("Bob", "bob@example.test")]);
        sender.Setup(s => s.SendAsync(It.Is<EmailMessage>(m => m.ToAddress == "ann@example.test"), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("boom"));

        var result = await CreateJob().RunAsync(CancellationToken.None);

        result.Should().BeFalse();
        sender.Verify(s => s.SendAsync(It.Is<EmailMessage>(m => m.ToAddress == "bob@example.test"), It.IsAny<CancellationToken>()), Times.Once);
        VerifyErrorLogged(Times.Once());
    }

    [Fact]
    public async Task RunAsync_ReturnsFalse_AndSendsNothing_WhenLookupFails()
    {
        repository.Setup(r => r.GetUsersDueReviewAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database down"));

        var result = await CreateJob().RunAsync(CancellationToken.None);

        result.Should().BeFalse();
        sender.Verify(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyErrorLogged(Times.Once());
    }

    [Fact]
    public async Task RunAsync_Propagates_WhenCancelled()
    {
        repository.Setup(r => r.GetUsersDueReviewAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User("Ann", "ann@example.test")]);
        sender.Setup(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new OperationCanceledException());

        var act = () => CreateJob().RunAsync(CancellationToken.None);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task RunAsync_AC7_SendsNothing_WhenTheUserHasOnlyCompletedReviews()
    {
        var complete = new ReviewItem(DateTime.Today.AddDays(-1), "Complete");
        var user = new ReviewDueUser(
            Guid.NewGuid(), "Ann", "ann@example.test",
            [new ReviewDueProfile(Guid.NewGuid(), Guid.NewGuid(), "Anthrax", null, "1.0",
                [new ReviewDueSection(1, "Intro", complete, complete, complete)])]);

        repository.Setup(r => r.GetUsersDueReviewAsync(It.IsAny<CancellationToken>())).ReturnsAsync([user]);

        var result = await CreateJob().RunAsync(CancellationToken.None);

        result.Should().BeTrue();
        sender.Verify(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_UsesConfiguredSupportMailbox()
    {
        options.SupportMailbox = "support@example.test";
        repository.Setup(r => r.GetUsersDueReviewAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([User("Ann", "ann@example.test")]);
        EmailMessage? message = null;
        sender.Setup(s => s.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((m, _) => message = m);

        await CreateJob().RunAsync(CancellationToken.None);

        message!.Body.Should().Contain("support@example.test");
    }

    private void VerifyErrorLogged(Times times) => VerifyLogged(LogLevel.Error, times);

#pragma warning disable CA1873 // Mock verification expressions are not logging calls
    private void VerifyLogged(LogLevel level, Times times) =>
        logger.Verify(
            log => log.Log(
                level,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);
#pragma warning restore CA1873
}
