using FluentResults;
using FluentValidation;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Application.PrintLayouts;

// Lesezugriff für andere Masken und Module (Druckvorlage: «Drucklayout wählen»; Offerte, Auftrag,
// Rechnung: Druck):
//
//   var options = await sender.Send(new ListPrintLayoutOptions(departmentId), cancellationToken);
//   var layout = await sender.Send(new GetEffectivePrintLayout(templateId, departmentId), cancellationToken);
//   var document = layout.Value.ApplyTo(new PrintDocument { Title = …, Address = …, Blocks = … });
//
// Das wirksame Layout kommt als fertige Teile des Druckdokuments: Seiteneinrichtung (PrintPageSetup
// mit Rändern, Schrift und Adressfenster) und Briefkopf (PrintLetterhead mit Logo, Absenderzeile,
// Kopftext, Fusstext und Seitenzahl). Wie die Auswahl der Druckvorlage verlangen beide Abfragen nur
// eine Anmeldung.

/// <summary>Die Drucklayouts für eine Auswahlliste, sortiert nach Bezeichnung.</summary>
/// <param name="DepartmentId">
/// Bereich der Druckvorlage: Es erscheinen die Layouts dieses Bereichs und die Layouts ohne Bereich.
/// Ohne Angabe erscheinen alle Layouts.
/// </param>
public sealed record ListPrintLayoutOptions(Guid? DepartmentId = null) : IQuery<IReadOnlyList<PrintLayoutOptionDto>>;

public sealed class ListPrintLayoutOptionsHandler(
    IPrintLayoutRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListPrintLayoutOptions, IReadOnlyList<PrintLayoutOptionDto>>
{
    public async Task<Result<IReadOnlyList<PrintLayoutOptionDto>>> Handle(ListPrintLayoutOptions query, CancellationToken cancellationToken)
    {
        var signedIn = PrintLayoutSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        IEnumerable<PrintLayout> wanted = await repository.ListAsync(cancellationToken);
        if (query.DepartmentId is { } departmentId && departmentId != Guid.Empty)
        {
            wanted = wanted.Where(layout => layout.DepartmentId is null || layout.DepartmentId == departmentId);
        }

        IReadOnlyList<PrintLayoutOptionDto> result = PrintLayoutMapping.Sorted(wanted)
            .Select(layout => layout.ToOptionDto())
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>
/// Das Drucklayout, mit dem ein Dokument gedruckt wird, als fertige Teile des Druckdokuments.
/// Reihenfolge: das Layout der Druckvorlage → die Vorgabe des Bereichs → die Vorgabe der Firma
/// (Layout ohne Bereich) → die eingebaute Vorgabe. Ein gelöschtes Layout an der Vorlage wird
/// übergangen, damit der Druck nicht scheitert.
/// </summary>
/// <param name="TemplateId">Druckvorlage; ohne Angabe gilt die Vorgabe des Bereichs bzw. der Firma.</param>
/// <param name="DepartmentId">
/// Bereich des Dokuments; ohne Angabe der Bereich der Druckvorlage. Gilt für die Vorgabe, wenn die
/// Vorlage kein Layout nennt.
/// </param>
public sealed record GetEffectivePrintLayout(Guid? TemplateId = null, Guid? DepartmentId = null) : IQuery<EffectivePrintLayoutDto>;

public sealed class GetEffectivePrintLayoutValidator : AbstractValidator<GetEffectivePrintLayout>
{
    public GetEffectivePrintLayoutValidator()
    {
        RuleFor(query => query.TemplateId).Must(id => id != Guid.Empty).WithMessage(PrintLayoutRules.ReferenceMessage);
        RuleFor(query => query.DepartmentId).Must(id => id != Guid.Empty).WithMessage(PrintLayoutRules.ReferenceMessage);
    }
}

public sealed class GetEffectivePrintLayoutHandler(
    IPrintLayoutRepository repository,
    ITemplateRepository templates,
    ICurrentUser currentUser)
    : IQueryHandler<GetEffectivePrintLayout, EffectivePrintLayoutDto>
{
    public async Task<Result<EffectivePrintLayoutDto>> Handle(GetEffectivePrintLayout query, CancellationToken cancellationToken)
    {
        var signedIn = PrintLayoutSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        Guid? chosen = null;
        var departmentId = query.DepartmentId;
        if (query.TemplateId is { } templateId)
        {
            var template = await templates.GetByIdAsync(TemplateId.From(templateId), cancellationToken);
            if (template is null)
            {
                return Result.Fail<EffectivePrintLayoutDto>(new NotFoundError("Druckvorlage", templateId));
            }

            chosen = template.PrintLayoutId;
            departmentId ??= template.DepartmentId;
        }

        var (layout, source) = await PrintLayoutResolution.ResolveAsync(repository, chosen, departmentId, cancellationToken);
        return Result.Ok(PrintLayoutPrinting.ToEffective(layout, source));
    }
}

/// <summary>Findet das wirksame Layout nach der Reihenfolge Vorlage → Bereich → Firma → eingebaut.</summary>
public static class PrintLayoutResolution
{
    /// <summary>Das wirksame Layout und seine Herkunft (<see cref="PrintLayoutSources"/>); <c>null</c> = eingebaute Vorgabe.</summary>
    /// <param name="repository">Die Layouts des Mandanten.</param>
    /// <param name="chosenLayoutId">Layout der Druckvorlage; ein gelöschtes oder unbekanntes wird übergangen.</param>
    /// <param name="departmentId">Bereich des Dokuments für die Vorgabe des Bereichs.</param>
    /// <param name="cancellationToken">Abbruch-Token.</param>
    public static async Task<(PrintLayout? Layout, string Source)> ResolveAsync(
        IPrintLayoutRepository repository,
        Guid? chosenLayoutId,
        Guid? departmentId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(repository);

        if (chosenLayoutId is { } layoutId && layoutId != Guid.Empty)
        {
            var chosen = await repository.GetByIdAsync(PrintLayoutId.From(layoutId), cancellationToken);
            if (chosen is not null)
            {
                return (chosen, PrintLayoutSources.Template);
            }
        }

        if (departmentId is { } department && department != Guid.Empty)
        {
            var departmentDefault = await repository.FindDefaultAsync(department, cancellationToken);
            if (departmentDefault is not null)
            {
                return (departmentDefault, PrintLayoutSources.Department);
            }
        }

        var companyDefault = await repository.FindDefaultAsync(null, cancellationToken);
        return companyDefault is not null
            ? (companyDefault, PrintLayoutSources.Company)
            : (null, PrintLayoutSources.BuiltIn);
    }
}
