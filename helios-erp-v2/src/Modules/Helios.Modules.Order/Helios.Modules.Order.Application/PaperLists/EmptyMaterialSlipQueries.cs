using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.PaperLists;

/// <summary>
/// Maske «Materialschein (leer) drucken» (Entwurf Materialschein MS-11, 5): ein PDF mit
/// <paramref name="Copies"/> gleichen Exemplaren des leeren Scheins (berichtigt F-Ms-03: Im Original
/// wirkt «Anzahl Kopien» nicht). Briefkopf nach dem Drucklayout des Bereichs des Benutzers (berichtigt
/// F-Ms-02), Materialliste aus dem Artikelstamm. Ändert nichts; verlangt
/// <see cref="PaperListPermissions.EmptyMaterialSlipsView"/>.
/// </summary>
/// <param name="Copies">Anzahl Exemplare, 1 bis 50.</param>
public sealed record PrintEmptyMaterialSlips(int Copies) : IQuery<OrderPaperPdf>;

public sealed class PrintEmptyMaterialSlipsValidator : AbstractValidator<PrintEmptyMaterialSlips>
{
    public PrintEmptyMaterialSlipsValidator()
    {
        RuleFor(query => query.Copies).InclusiveBetween(1, PaperListLimits.MaxCopies).WithMessage(PaperListSupport.CopiesInvalid);
    }
}

public sealed class PrintEmptyMaterialSlipsHandler(
    IOrderPaperBuilder builder,
    IPdfMerger merger,
    IEmptySlipItemCatalog catalog,
    IPaperListUsers users,
    ICurrentUser currentUser)
    : IQueryHandler<PrintEmptyMaterialSlips, OrderPaperPdf>
{
    /// <summary>Sprache der Artikelbezeichnungen: Der leere Schein ist ein deutsches Formular.</summary>
    public const string Language = "de";

    /// <summary>Titel des PDF mit mehreren Exemplaren.</summary>
    public const string Title = "Materialschein (leer)";

    public async Task<Result<OrderPaperPdf>> Handle(PrintEmptyMaterialSlips query, CancellationToken cancellationToken)
    {
        var permission = PaperListSupport.EnsurePermission(currentUser, PaperListPermissions.EmptyMaterialSlipsView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var departmentId = await PaperListSupport.OwnDepartmentAsync(users, currentUser, cancellationToken).ConfigureAwait(false);
        var listed = await catalog.ListAsync(Language, cancellationToken).ConfigureAwait(false);
        if (listed.IsFailed)
        {
            return Result.Fail<OrderPaperPdf>(listed.Errors);
        }

        var items = listed.Value
            .Select(item => new MaterialSlipCatalogItem(item.ItemId, item.Number, item.Name, item.Kind))
            .ToList();
        var built = await builder.BuildBlankMaterialSlipAsync(departmentId, items, cancellationToken).ConfigureAwait(false);
        if (built.IsFailed)
        {
            return built;
        }

        var pdf = built.Value;
        if (!catalog.IsAvailable)
        {
            pdf = pdf with { Warnings = [PaperListSupport.ItemCatalogUnavailable, .. pdf.Warnings] };
        }

        if (query.Copies == 1)
        {
            return Result.Ok(pdf);
        }

        // Dasselbe Array n-mal: Der Inhalt steht nur einmal im Ergebnis (IPdfMerger).
        try
        {
            var merged = await merger
                .MergeAsync(Enumerable.Repeat(pdf.Content, query.Copies).ToList(), Title, cancellationToken)
                .ConfigureAwait(false);
            return Result.Ok(pdf with { Content = merged.Content, PageCount = merged.PageCount });
        }
        catch (PrintDocumentException exception)
        {
            var error = new BusinessRuleError($"Das PDF lässt sich nicht erstellen: {exception.Message}");
            error.WithMetadata(BusinessRuleError.RuleMetadataKey, OrderPaperBuilder.NotPrintableRule);
            return Result.Fail<OrderPaperPdf>(error);
        }
    }
}
