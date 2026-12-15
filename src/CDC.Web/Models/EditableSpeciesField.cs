namespace CDC.Web.Models;

/// <summary>One selectable option for an editable list/multi-value-list field.</summary>
public sealed record EditableFieldOptionView(Guid Id, string Text, bool IsChecked);

/// <summary>One editable field rendered under a question on the species data edit form.</summary>
public sealed record EditableFieldView(
    Guid FieldId,
    string Label,
    string DataTypeName,
    bool? BooleanValue,
    string? TextValue,
    IReadOnlyList<EditableFieldOptionView> Options,
    string? ErrorMessage = null);

/// <summary>One question with its editable fields, for the species data edit form.</summary>
public sealed record EditableQuestionView(string Number, string Text, IReadOnlyList<EditableFieldView> Fields)
{
    /// <summary>Gets a value indicating whether any field of the question failed validation on save.</summary>
    public bool HasError => Fields.Any(item => item.ErrorMessage is not null);
}

/// <summary>One validation failure on the species data edit form, linked to the field it concerns.</summary>
public sealed record SpeciesValidationError(Guid FieldId, string Href, string Message);
