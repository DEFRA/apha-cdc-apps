namespace CDC.Common.Validation;

/// <summary>
/// The format an email address a person types in must have. It follows the syntax of RFC 5321 and RFC 5322 for the addresses real mailboxes
/// have, in the way GOV.UK Notify checks them, rather than the framework's check that there is one "@" in the middle: the local part is
/// ASCII letters, digits and the characters RFC 5322 allows unquoted, with no leading, trailing or doubled dot and at most 64 characters;
/// the domain is dot-separated labels of letters, digits and hyphens (none starting or ending with a hyphen, none over 63 characters)
/// ending in a top-level label of at least two letters (or a punycode label), so a bare host such as "name@gmail" is refused; and the
/// whole address is at most 254 characters. Spaces anywhere, quoted local parts and address literals such as "name@[10.0.0.1]" are refused.
/// </summary>
/// <remarks>
/// The address is checked exactly as given, so a caller that accepts spaces round it trims them first, as GOV.UK pattern guidance asks.
/// </remarks>
public static class EmailAddressFormat
{
    /// <summary>The message to show when an address is not in the correct format, worded as the GOV.UK Design System asks.</summary>
    public const string ErrorMessage = "Enter an email address in the correct format, like name@example.com";

    /// <summary>The longest an email address can be.</summary>
    public const int MaxLength = 254;

    private const int MaxLocalPartLength = 64;
    private const int MaxLabelLength = 63;
    private const int MinTopLevelLabelLength = 2;
    private const string PunycodePrefix = "xn--";

    // The characters RFC 5322 allows in an unquoted local part, besides letters, digits and the dot between words.
    private const string LocalPartSymbols = "!#$%&'*+/=?^_`{|}~-";

    /// <summary>Gets whether <paramref name="emailAddress"/> is in the correct format.</summary>
    /// <param name="emailAddress">The address, exactly as it is to be used.</param>
    /// <returns><see langword="true"/> when it is; <see langword="false"/> when it is empty, malformed or too long.</returns>
    public static bool IsValid(string? emailAddress)
    {
        if (string.IsNullOrEmpty(emailAddress) || emailAddress.Length > MaxLength)
        {
            return false;
        }

        var separator = emailAddress.IndexOf('@', StringComparison.Ordinal);

        return separator > 0
            && separator == emailAddress.LastIndexOf('@')
            && IsValidLocalPart(emailAddress.AsSpan(0, separator))
            && IsValidDomain(emailAddress[(separator + 1)..]);
    }

    private static bool IsValidLocalPart(ReadOnlySpan<char> localPart)
    {
        if (localPart.Length > MaxLocalPartLength || localPart[0] == '.' || localPart[^1] == '.')
        {
            return false;
        }

        var previousWasDot = false;

        foreach (var character in localPart)
        {
            var isDot = character == '.';

            if ((isDot && previousWasDot) || (!isDot && !IsLocalPartCharacter(character)))
            {
                return false;
            }

            previousWasDot = isDot;
        }

        return true;
    }

    private static bool IsLocalPartCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || LocalPartSymbols.Contains(character, StringComparison.Ordinal);

    private static bool IsValidDomain(string domain)
    {
        var labels = domain.Split('.');

        return labels.Length >= 2
            && labels.All(IsValidLabel)
            && IsValidTopLevelLabel(labels[^1]);
    }

    private static bool IsValidLabel(string label) =>
        label.Length is > 0 and <= MaxLabelLength
        && label[0] != '-'
        && label[^1] != '-'
        && label.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

    // A real top-level domain is letters, or punycode for an internationalised one; a number or a bare "c" is not one.
    private static bool IsValidTopLevelLabel(string label) =>
        (label.Length >= MinTopLevelLabelLength && label.All(char.IsAsciiLetter))
        || (label.StartsWith(PunycodePrefix, StringComparison.OrdinalIgnoreCase) && label.Length > PunycodePrefix.Length);
}
