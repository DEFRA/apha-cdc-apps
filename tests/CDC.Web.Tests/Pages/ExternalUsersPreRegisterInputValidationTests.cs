using System.ComponentModel.DataAnnotations;
using CDC.Web.Pages.UserAdmin;

namespace CDC.Web.Tests.Pages;

// Runs the pre-registration form's own validation, as model binding does, so the email address rule is covered as the user meets it.
public class ExternalUsersPreRegisterInputValidationTests
{
    private const string EmailError = "Enter an email address in the correct format, like name@example.com";

    private static List<ValidationResult> Validate(string emailAddress)
    {
        var input = new ExternalUsersModel.PreRegisterInput { FullName = "Jane Doe", EmailAddress = emailAddress, Organisation = "Org" };
        var results = new List<ValidationResult>();

        Validator.TryValidateObject(input, new ValidationContext(input), results, validateAllProperties: true);

        return results;
    }

    [Theory]
    [InlineData("jane@example.test")]
    [InlineData("jane.doe+reviews@example.co.uk")]
    [InlineData(" jane@example.test ")]
    public void EmailAddress_IsAccepted_WhenItIsInTheCorrectFormat_EvenWithSpacesRoundIt(string emailAddress) =>
        Assert.Empty(Validate(emailAddress));

    [Theory]
    [InlineData("john smith@gmail.com")]
    [InlineData("john smith@gmail")]
    [InlineData("name@gmail")]
    [InlineData("name@gmail.")]
    [InlineData("name@.com")]
    [InlineData("@gmail.com")]
    [InlineData("name@@gmail.com")]
    [InlineData("not-an-email")]
    public void EmailAddress_IsRefusedWithTheGovUkMessage_WhenItIsNotInTheCorrectFormat(string emailAddress)
    {
        var error = Assert.Single(Validate(emailAddress));

        Assert.Equal(EmailError, error.ErrorMessage);
        Assert.Equal([nameof(ExternalUsersModel.PreRegisterInput.EmailAddress)], error.MemberNames);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmailAddress_AsksForTheAddress_NotItsFormat_WhenItIsBlank(string emailAddress)
    {
        var error = Assert.Single(Validate(emailAddress));

        Assert.Equal("Enter the email address", error.ErrorMessage);
    }

    [Fact]
    public void EmailAddress_IsRefusedWhenOverFiftyCharacters_TheLengthOfTheColumn()
    {
        var emailAddress = new string('a', 45) + "@example.com";

        var error = Assert.Single(Validate(emailAddress));

        Assert.Equal("The email address must be 50 characters or fewer", error.ErrorMessage);
    }
}
