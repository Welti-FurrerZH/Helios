using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Orders;

// Aufträge am Scanner (Paket S3; Entwurf «Scanner-App» 4.4, 5.3 bis 5.5, 8.3). Routen unter
// api/v1/warehouse/wms/scanner/ (ScannerOrdersController). Statt WmsOrderDirection gilt WmsDirection von Teil 1 (WK 6.6).

/// <summary>Eine Etappe der Auftragsliste (Reiter «Auslagern» bzw. «Einlagern»; Original <c>OrderModel</c>).</summary>
/// <param name="TaskId">Etappe.</param>
/// <param name="OrderId">Helios-Auftrag.</param>
/// <param name="OrderNumber">«‹Nr›-M‹Etappe›» (Original <c>usp_WMS_SD_ORDE_GetOrderList.sql:60</c>; Nummer wie R-L27).</param>
/// <param name="ClientName">Lagerkunde.</param>
/// <param name="Date">Ausführungsdatum der Etappe.</param>
/// <param name="Remarks">Titel, Name der Etappe, Volumen, Anweisungen (Teil 1 WR-52).</param>
/// <param name="InProgress">In dieser Richtung angenommen.</param>
/// <param name="IsMine">Vom angemeldeten Benutzer angenommen (öffnet die bestehende Liste, 5.3 Schritt 4).</param>
/// <param name="LockedByName">Name des Bearbeiters; leer ohne Annahme.</param>
public sealed record ScannerOrderDto(
    Guid TaskId,
    Guid OrderId,
    string OrderNumber,
    string ClientName,
    DateOnly Date,
    string Remarks,
    bool InProgress,
    bool IsMine,
    string? LockedByName);

/// <summary>Positionen einer Etappe zur Ansicht (Pfeil ohne Annahme, Scanfeld grau; 5.3 Schritt 3).</summary>
/// <param name="TaskId">Etappe.</param>
/// <param name="Title">Titel der Seite («Auftrag Auslagern ‹Nr›-M‹Etappe›»).</param>
/// <param name="IsMine">Vom angemeldeten Benutzer in dieser Richtung angenommen.</param>
/// <param name="Items">Positionen mit Soll, Ist, Farbe und Fachhinweisen (WR-S32).</param>
public sealed record ScannerOrderLinesDto(Guid TaskId, string Title, bool IsMine, IReadOnlyList<ScanDraftItemDto> Items);

/// <summary>Auftragsliste einer Richtung (WR-S30). Recht <c>warehouse.wms.scanner.view</c>.</summary>
public sealed record ListScannerOrders(WmsDirection Direction) : IQuery<IReadOnlyList<ScannerOrderDto>>;

/// <summary>Positionen einer Etappe ohne Annahme (5.3 Schritt 3). Recht <c>warehouse.wms.scanner.view</c>.</summary>
public sealed record GetScannerOrderLines(Guid TaskId, WmsDirection Direction) : IQuery<ScannerOrderLinesDto>;

/// <summary>
/// «Annehmen» (WR-S31): Sperre und Bearbeitungsstand über Teil 1 und die Scanliste in einer Speicherung; eine eigene
/// angenommene Etappe öffnet die bestehende Liste. Recht <c>warehouse.wms.scanner.edit</c>.
/// </summary>
public sealed record AcceptScannerOrder(Guid TaskId, WmsDirection Direction) : ICommand<ScanDraftDto>;

/// <summary>«Löschen» (Abbrechen, WR-S38): Liste verwerfen, Sperre und Stand über Teil 1 zurück. Recht <c>.edit</c>.</summary>
public sealed record ReleaseScannerOrder(Guid TaskId, WmsDirection Direction) : ICommand;

/// <summary>«Zwischenspeichern» bei «Auftrag Einlagern» (WR-S37). Recht <c>warehouse.wms.scanner.edit</c>.</summary>
public sealed record CommitReceiptBatch(Guid DraftId) : ICommand<ScanDraftDto>;

/// <summary>Regelnamen der Aufträge am Scanner, die weder Teil 1 noch der Scanner-Kern kennen.</summary>
public static class ScannerOrderRuleNames
{
    /// <summary>Abschluss einer leeren Liste.</summary>
    public const string DraftEmpty = "wms.scanner.draft_empty";

    /// <summary>«Auftrag Einlagern»: Der Mengen-Code ist schon zwischengespeichert (WR-S37).</summary>
    public const string CodeCommitted = "wms.scanner.code_committed";
}

public sealed class ListScannerOrdersValidator : AbstractValidator<ListScannerOrders>
{
    public ListScannerOrdersValidator()
    {
        RuleFor(query => query.Direction).IsInEnum();
    }
}

public sealed class GetScannerOrderLinesValidator : AbstractValidator<GetScannerOrderLines>
{
    public GetScannerOrderLinesValidator()
    {
        RuleFor(query => query.TaskId).NotEmpty();
        RuleFor(query => query.Direction).IsInEnum();
    }
}

public sealed class AcceptScannerOrderValidator : AbstractValidator<AcceptScannerOrder>
{
    public AcceptScannerOrderValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Direction).IsInEnum();
    }
}

public sealed class ReleaseScannerOrderValidator : AbstractValidator<ReleaseScannerOrder>
{
    public ReleaseScannerOrderValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Direction).IsInEnum();
    }
}

public sealed class CommitReceiptBatchValidator : AbstractValidator<CommitReceiptBatch>
{
    public CommitReceiptBatchValidator()
    {
        RuleFor(command => command.DraftId).NotEmpty();
    }
}
