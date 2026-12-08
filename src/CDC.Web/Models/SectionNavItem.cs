namespace CDC.Web.Models;

/// <summary>One entry in a page's section sub-navigation list or previous/next pagination link.</summary>
/// <param name="IsValid">
/// Whether the section has passed validation, shown as a green tick/red cross before the title.
/// <see langword="null"/> when the page does not track validation status, in which case no icon
/// is shown.
/// </param>
/// <param name="SectionId">
/// The section's id, posted by the entry when the list submits a form (see <see cref="SectionNavSubmit"/>); not needed for a plain link.
/// </param>
public sealed record SectionNavItem(int Number, string Title, string? Url, bool IsCurrent = false, bool? IsValid = null, Guid? SectionId = null);

/// <summary>
/// Makes a section list or pagination post a page's form before it moves to another section, as the legacy Questions page saved the
/// section's answers first, instead of following a link that would discard them.
/// </summary>
/// <param name="FormId">The id of the form that holds the answers; each entry is a submit button associated with it.</param>
/// <param name="Url">Where each entry posts to; the section chosen is posted as <see cref="TargetSectionField"/>.</param>
public sealed record SectionNavSubmit(string FormId, string Url)
{
    /// <summary>The name of the form field that carries the section chosen.</summary>
    public const string TargetSectionField = "targetSection";
}

/// <summary>Data needed to render the shared <c>_SectionSubnav</c> partial.</summary>
/// <param name="AriaLabel">The navigation landmark's accessible name.</param>
/// <param name="Items">The sections to list, in display order.</param>
/// <param name="Submit">When set, each entry posts the page's form instead of being a link.</param>
public sealed record SectionSubnavViewModel(string AriaLabel, IReadOnlyList<SectionNavItem> Items, SectionNavSubmit? Submit = null);

/// <summary>Data needed to render the shared <c>_SectionPagination</c> partial.</summary>
/// <param name="Previous">The previous section's link.</param>
/// <param name="Next">The next section's link.</param>
/// <param name="Submit">When set, each link posts the page's form instead of being a link.</param>
public sealed record SectionPaginationViewModel(SectionNavItem? Previous, SectionNavItem? Next, SectionNavSubmit? Submit = null);
