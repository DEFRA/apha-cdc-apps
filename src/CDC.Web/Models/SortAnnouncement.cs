namespace CDC.Web.Models;

/// <summary>Screen reader text for a sortable column header link, since the link role hides the header's <c>aria-sort</c>.</summary>
public static class SortAnnouncement
{
    /// <summary>Gets the visually hidden text to place after a sortable header link's label.</summary>
    /// <param name="ariaSort">The header's <c>aria-sort</c> value.</param>
    /// <returns>Text describing the current sort and the action of the link.</returns>
    public static string For(string? ariaSort) => ariaSort switch
    {
        "ascending" => " (sorted ascending, activate to sort descending)",
        "descending" => " (sorted descending, activate to sort ascending)",
        _ => " (sortable, activate to sort ascending)"
    };
}
