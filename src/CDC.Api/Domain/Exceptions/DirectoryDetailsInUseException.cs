namespace CDC.Api.Domain.Exceptions;

/// <summary>
/// Thrown when <c>spiGlobalUser</c> refuses a save because the directory email address, or the directory account the object id
/// identifies, is already recorded for another user. Surfaces as HTTP 400.
/// </summary>
public sealed class DirectoryDetailsInUseException : Exception
{
    /// <summary>Initialises a new instance of the <see cref="DirectoryDetailsInUseException"/> class.</summary>
    public DirectoryDetailsInUseException()
        : base("The user's directory details are already recorded for another user.")
    {
    }

    /// <summary>Initialises a new instance of the <see cref="DirectoryDetailsInUseException"/> class.</summary>
    /// <param name="message">Description of the conflict.</param>
    public DirectoryDetailsInUseException(string message)
        : base(message)
    {
    }

    /// <summary>Initialises a new instance of the <see cref="DirectoryDetailsInUseException"/> class.</summary>
    /// <param name="message">Description of the conflict.</param>
    /// <param name="innerException">The underlying cause.</param>
    public DirectoryDetailsInUseException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
