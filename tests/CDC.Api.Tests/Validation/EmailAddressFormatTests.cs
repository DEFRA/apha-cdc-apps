using CDC.Common.Validation;
using FluentAssertions;

namespace CDC.Api.Tests.Validation;

public class EmailAddressFormatTests
{
    [Theory]
    [InlineData("name@example.com")]
    [InlineData("Name.Surname@Example.Co.UK")]
    [InlineData("first.last+tag@sub.example.org")]
    [InlineData("o'brien@example.com")]
    [InlineData("under_score@example.com")]
    [InlineData("a@b.co")]
    [InlineData("jane@example.test")]
    [InlineData("name@my-company.com")]
    [InlineData("name@123.example.com")]
    [InlineData("name@example.xn--p1ai")]
    [InlineData("!#$%&'*+/=?^_`{|}~-@example.com")]
    public void IsValid_AcceptsAnAddressWithTheSyntaxOfARealMailbox(string emailAddress) =>
        EmailAddressFormat.IsValid(emailAddress).Should().BeTrue();

    [Theory]
    [InlineData("john smith@gmail.com", "a space in the local part")]
    [InlineData("john smith@gmail", "a space and no top-level domain")]
    [InlineData("name@gmail", "no top-level domain")]
    [InlineData("name@gmail.", "an empty top-level domain")]
    [InlineData("name@.com", "an empty domain label")]
    [InlineData("name@gmail..com", "an empty domain label in the middle")]
    [InlineData("name@gmail.c", "a one-letter top-level domain")]
    [InlineData("name@gmail.123", "a numeric top-level domain")]
    [InlineData("name@-example.com", "a label starting with a hyphen")]
    [InlineData("name@example-.com", "a label ending with a hyphen")]
    [InlineData("name@exa mple.com", "a space in the domain")]
    [InlineData("name@exa_mple.com", "an underscore in the domain")]
    [InlineData("name@localhost", "a host with no dot")]
    [InlineData("name@[10.0.0.1]", "an address literal")]
    [InlineData("name@@gmail.com", "two @ signs")]
    [InlineData("na@me@gmail.com", "an @ in the local part")]
    [InlineData("@gmail.com", "no local part")]
    [InlineData("name@", "no domain")]
    [InlineData("name", "no @")]
    [InlineData(".name@example.com", "a leading dot")]
    [InlineData("name.@example.com", "a trailing dot")]
    [InlineData("na..me@example.com", "a doubled dot")]
    [InlineData("\"john smith\"@example.com", "a quoted local part")]
    [InlineData("na(me)@example.com", "a comment")]
    [InlineData("name,other@example.com", "a comma")]
    [InlineData("name<other>@example.com", "angle brackets")]
    [InlineData("jos\u00E9@example.com", "a non-ASCII local part")]
    [InlineData(" name@example.com", "a leading space")]
    [InlineData("name@example.com ", "a trailing space")]
    [InlineData("name@example.com\n", "a line break")]
    [InlineData("name@example.com\u00A0", "a non-breaking space")]
    [InlineData("", "nothing")]
    [InlineData(null, "null")]
    public void IsValid_RefusesAnAddressThatIsNotInTheCorrectFormat(string? emailAddress, string reason)
    {
        _ = reason;

        EmailAddressFormat.IsValid(emailAddress).Should().BeFalse();
    }

    [Fact]
    public void IsValid_AcceptsTheLongestLocalPartAndRefusesOneCharacterMore()
    {
        EmailAddressFormat.IsValid(new string('a', 64) + "@example.com").Should().BeTrue();
        EmailAddressFormat.IsValid(new string('a', 65) + "@example.com").Should().BeFalse();
    }

    [Fact]
    public void IsValid_AcceptsTheLongestDomainLabelAndRefusesOneCharacterMore()
    {
        EmailAddressFormat.IsValid("name@" + new string('a', 63) + ".com").Should().BeTrue();
        EmailAddressFormat.IsValid("name@" + new string('a', 64) + ".com").Should().BeFalse();
    }

    [Fact]
    public void IsValid_AcceptsTheLongestAddressAndRefusesOneCharacterMore()
    {
        // 64 + "@" + (63 + 63 + 57 + 3 characters in four labels, with three dots) = 254, the limit.
        var domain = string.Join('.', new string('b', 63), new string('c', 63), new string('d', 57), "com");
        var address = new string('a', 64) + "@" + domain;

        address.Length.Should().Be(EmailAddressFormat.MaxLength);
        EmailAddressFormat.IsValid(address).Should().BeTrue();
        EmailAddressFormat.IsValid(address + "m").Should().BeFalse();
    }

    [Fact]
    public void ErrorMessage_IsTheGovUkWording() =>
        EmailAddressFormat.ErrorMessage.Should().Be("Enter an email address in the correct format, like name@example.com");

    [Theory]
    [InlineData("name@example.com", true)]
    [InlineData("  name@example.com  ", true)]
    [InlineData("john smith@gmail.com", false)]
    [InlineData("name@gmail", false)]
    [InlineData(42, false)]
    public void Attribute_JudgesTheTrimmedText(object value, bool expected) =>
        new EmailAddressFormatAttribute().IsValid(value).Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Attribute_LeavesABlankValueToRequired(object? value) =>
        new EmailAddressFormatAttribute().IsValid(value).Should().BeTrue();

    [Fact]
    public void Attribute_UsesTheGovUkWordingByDefault() =>
        new EmailAddressFormatAttribute().FormatErrorMessage("EmailAddress").Should().Be(EmailAddressFormat.ErrorMessage);
}
