namespace CDC.Web.Models;

/// <summary>Screen reader description for a sortable column header link, since the link role hides the header's <c>aria-sort</c>.</summary>
public static class SortAnnouncement
{
    /// <summary>Gets the text a sortable header link is described by, so it is read when the link has focus but is not part of the header's name for its data cells.</summary>
    /// <param name="ariaSort">The header's <c>aria-sort</c> value.</param>
    /// <returns>Text describing the current sort and the action of the link.</returns>
    public static string For(string? ariaSort) => ariaSort switch
    {
        "ascending" => "Sorted ascending, activate to sort descending",
        "descending" => "Sorted descending, activate to sort ascending",
        _ => "Sortable, activate to sort ascending"
    };
}
