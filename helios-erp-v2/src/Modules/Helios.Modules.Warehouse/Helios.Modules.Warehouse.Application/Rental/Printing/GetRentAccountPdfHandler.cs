using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Rental.Printing;

/// <summary>
/// «Drucken» (R-70 bis R-73): die geladene Auswahl mit Journal, auf Wunsch mit Seriennummern (nur wenn das Lager
/// sie führt, R-72), als PDF im Drucklayout des Bereichs des Benutzers. Recht <c>view</c>; ohne Nebenwirkung.
/// </summary>
public sealed class GetRentAccountPdfHandler(
    IRentAccountReadStore store,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IRentInvoicedPeriods invoiced,
    IRentSerialNumbers serialNumbers,
    IWarehousePrintLayoutSource layouts,
    IPdfRenderer renderer,
    RentalSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser,
    ILogger<GetRentAccountPdfHandler> logger)
    : IQueryHandler<GetRentAccountPdf, RentalPdf>
{
    /// <summary>Regel: nichts zu drucken.</summary>
    public const string NothingToPrintRule = "warehouse.rent.nothing_to_print";

    /// <summary>Regel: das PDF lässt sich nicht erstellen.</summary>
    public const string NotPrintableRule = "warehouse.rent.not_printable";

    public async Task<Result<RentalPdf>> Handle(GetRentAccountPdf query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.View);
        if (access.IsFailed)
        {
            return Result.Fail<RentalPdf>(access.Errors);
        }

        var selection = query.Selection ?? [];
        if (selection.Count > settings.MaxSelection)
        {
            return Result.Fail<RentalPdf>(RentalErrors.SelectionTooLarge(settings.MaxSelection));
        }

        var department = await RentAccountSelection.RestrictedDepartmentAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        var loaded = await RentAccountSelection.LoadAsync(selection, department, store, names, items, invoiced, cancellationToken).ConfigureAwait(false);
        if (loaded.Accounts.Count == 0)
        {
            return Result.Fail<RentalPdf>(RentalErrors.Rule(NothingToPrintRule, "Es ist kein Mietkonto geladen; bitte zuerst suchen."));
        }

        var lineIds = loaded.Accounts.SelectMany(account => account.Lines).Select(line => line.Line.Id.Value).ToList();
        var journal = (await store.ListJournalAsync(lineIds, cancellationToken).ConfigureAwait(false))
            .GroupBy(entry => entry.LineId.Value)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<RentJournalEntry>)group.ToList());
        var serials = query.ShowSerialNumbers && serialNumbers.IsAvailable
            ? await SerialNumbersAsync(lineIds, cancellationToken).ConfigureAwait(false)
            : null;

        var today = clock.Today;
        var document = RentAccountPrintComposer.Compose(new RentPrintInput(loaded, journal, serials, today));
        var layout = await LayoutAsync(cancellationToken).ConfigureAwait(false);
        if (layout is not null)
        {
            document = layout.ApplyTo(document);
        }

        try
        {
            var pdf = await renderer.RenderAsync(document, cancellationToken).ConfigureAwait(false);
            return Result.Ok(new RentalPdf(pdf.Content, RentAccountPrintComposer.FileName(loaded, today), pdf.PageCount));
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<RentalPdf>(RentalErrors.Rule(NotPrintableRule, $"Das PDF lässt sich nicht erstellen: {exception.Message} Bitte weniger Konten auf einmal drucken."));
        }
    }

    private async Task<IReadOnlyDictionary<Guid, IReadOnlyList<RentSerialNumberEntry>>> SerialNumbersAsync(IReadOnlyCollection<Guid> lineIds, CancellationToken cancellationToken)
    {
        var result = new List<RentSerialNumberEntry>();
        foreach (var chunk in RentIntegrationSupport.Chunks(lineIds))
        {
            result.AddRange(await serialNumbers.ListAsync(chunk, cancellationToken).ConfigureAwait(false));
        }

        return result
            .GroupBy(entry => entry.RentAccountLineId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<RentSerialNumberEntry>)group.ToList());
    }

    /// <summary>R-73: Layout des Bereichs des Benutzers; scheitert das Lesen, erscheint der Druck ohne Briefkopf.</summary>
    private async Task<WarehousePrintLayout?> LayoutAsync(CancellationToken cancellationToken)
    {
        Guid? department = null;
        if (names.IsAvailable && currentUser.Id is { } userId && userId.Value != Guid.Empty)
        {
            department = await names.GetUserDepartmentIdAsync(userId.Value, cancellationToken).ConfigureAwait(false);
        }

        var layout = await layouts.GetAsync(department, cancellationToken).ConfigureAwait(false);
        if (layout.IsFailed)
        {
            logger.LogWarning(
                "Mietkonto drucken: Das Drucklayout des Bereichs {DepartmentId} liess sich nicht lesen ({Reason}); der Druck erscheint ohne Briefkopf.",
                department,
                string.Join("; ", layout.Errors.Select(error => error.Message)));
            return null;
        }

        return layout.Value;
    }
}
