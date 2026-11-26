using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Application.CalculationTemplates;

/// <summary>Meldungen der Maske «Kalkulationsschema», die Validator und Tests gemeinsam verwenden.</summary>
public static class CalculationTemplateRules
{
    public const string NameRequiredMessage = "Die Bezeichnung ist erforderlich.";

    public const string CarrierTypeInvalidMessage = "Der Verkehrsträger ist ungültig.";

    public const string LineDescriptionRequiredMessage = "Die Bezeichnung der Zeile ist erforderlich.";

    public const string LineSortOrderMessage = "Die Sortierung der Zeile muss eine ganze Zahl von 0 bis 997 sein.";

    public const string LinePriceMessage = "Der Preis darf höchstens vier Nachkommastellen haben.";

    public const string LineDuplicateMessage = "Dieselbe Zeile ist mehr als einmal angegeben.";
}

/// <summary>
/// Prüft den Inhalt der Maske «Kalkulationsschema». Die Feldnamen der Meldungen beginnen bei den
/// Befehlen mit «Data.», z. B. «Data.Name» oder «Data.Lines[0].Description».
/// </summary>
public sealed class CalculationTemplateInputValidator : AbstractValidator<CalculationTemplateInput>
{
    public CalculationTemplateInputValidator()
    {
        RuleFor(input => input.Name)
            .NotEmpty().WithMessage(CalculationTemplateRules.NameRequiredMessage)
            .MaximumLength(CalculationTemplate.NameMaxLength);
        RuleFor(input => input.CarrierTypeNumber)
            .GreaterThanOrEqualTo(0).WithMessage(CalculationTemplateRules.CarrierTypeInvalidMessage);

        RuleFor(input => input.Lines)
            .Must(HaveDistinctIds).WithMessage(CalculationTemplateRules.LineDuplicateMessage);
        RuleForEach(input => input.Lines).NotNull().ChildRules(line =>
        {
            line.RuleFor(entry => entry.SortOrder)
                .InclusiveBetween(0, CalculationTemplateLine.SortOrderMax)
                .WithMessage(CalculationTemplateRules.LineSortOrderMessage);
            line.RuleFor(entry => entry.Description)
                .NotEmpty().WithMessage(CalculationTemplateRules.LineDescriptionRequiredMessage)
                .MaximumLength(CalculationTemplateLine.DescriptionMaxLength);
            line.RuleFor(entry => entry.CalcCode).MaximumLength(CalculationTemplateLine.CalcCodeMaxLength);
            line.RuleFor(entry => entry.Price)
                .Must(CalculationTemplateLine.IsValidPrice).WithMessage(CalculationTemplateRules.LinePriceMessage);
            line.RuleFor(entry => entry.SalesPrice)
                .Must(CalculationTemplateLine.IsValidPrice).WithMessage(CalculationTemplateRules.LinePriceMessage);
        });
    }

    private static bool HaveDistinctIds(IReadOnlyList<CalculationTemplateLineInput>? lines)
    {
        var seen = new HashSet<Guid>();
        foreach (var line in lines ?? [])
        {
            if (line?.Id is { } id && !seen.Add(id))
            {
                return false;
            }
        }

        return true;
    }
}

internal static class CalculationTemplateSupport
{
    /// <summary>Name für Audit-Einträge, wenn kein Benutzer angemeldet ist (z. B. Hintergrundjob).</summary>
    public const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static string ActorName(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static ConflictError ChangedByAnotherUser() =>
        new("Das Kalkulationsschema wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError TemplateNotFound(Guid id) => new("Kalkulationsschema", id);

    /// <summary>
    /// Prüft, ob sich die Zeilen der Eingabe auf das Schema anwenden lassen, ohne etwas zu
    /// ändern: Jede genannte Id muss eine nicht gelöschte Zeile des Schemas sein, und wer Zeilen
    /// weglässt (also löscht), braucht das Löschrecht.
    /// </summary>
    /// <returns>Der Fehler, oder <c>null</c>, wenn nichts dagegen spricht.</returns>
    public static IError? CheckLines(CalculationTemplate template, CalculationTemplateInput input, ICurrentUser currentUser)
    {
        if (input.Lines is not { } lines)
        {
            return null;
        }

        var active = template.ActiveLines.Select(line => line.Id.Value).ToHashSet();
        foreach (var id in lines.Select(line => line.Id).OfType<Guid>())
        {
            if (!active.Remove(id))
            {
                return new NotFoundError("Zeile des Kalkulationsschemas", id);
            }
        }

        return active.Count > 0 && !currentUser.HasPermission(CalculationTemplatePermissions.Delete)
            ? ForbiddenError.MissingPermission(CalculationTemplatePermissions.Delete)
            : null;
    }

    /// <summary>
    /// Bringt die Zeilen auf den Stand der Eingabe: Einträge mit Id werden geändert, solche ohne
    /// Id angelegt, nicht mehr genannte gelöscht. Fehlt die Liste in der Eingabe ganz
    /// (<c>null</c>), bleiben die Zeilen unverändert. Vorher <see cref="CheckLines"/> aufrufen.
    /// </summary>
    public static void ApplyLines(CalculationTemplate template, CalculationTemplateInput input, DateTimeOffset now, string actor)
    {
        if (input.Lines is not { } lines)
        {
            return;
        }

        var kept = lines.Select(line => line.Id).OfType<Guid>().ToHashSet();
        foreach (var removed in template.ActiveLines.Where(line => !kept.Contains(line.Id.Value)).ToList())
        {
            template.RemoveLine(removed.Id, now, actor);
        }

        foreach (var line in lines)
        {
            if (line.Id is { } id)
            {
                template.ChangeLine(CalculationTemplateLineId.From(id), line.ToData());
            }
            else
            {
                template.AddLine(CalculationTemplateLineId.New(), line.ToData());
            }
        }
    }
}
