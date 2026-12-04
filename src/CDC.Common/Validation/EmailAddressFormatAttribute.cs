using System.ComponentModel.DataAnnotations;

namespace CDC.Common.Validation;

/// <summary>
/// Requires a typed-in email address to be in the correct format (<see cref="EmailAddressFormat"/>). Spaces round the address are
/// ignored, as GOV.UK guidance asks, because the page trims them before it is used. A blank value is left to <c>[Required]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class EmailAddressFormatAttribute : ValidationAttribute
{
    /// <summary>Initialises a new instance of the <see cref="EmailAddressFormatAttribute"/> class with the GOV.UK wording.</summary>
    public EmailAddressFormatAttribute()
        : base(EmailAddressFormat.ErrorMessage)
    {
    }

    /// <inheritdoc />
    public override bool IsValid(object? value) => value switch
    {
        null => true,
        string text => string.IsNullOrWhiteSpace(text) || EmailAddressFormat.IsValid(text.Trim()),
        _ => false
    };
}
