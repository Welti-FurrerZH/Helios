using FluentResults;

namespace Helios.Modules.Warehouse.Application.Wms.Orders;

// Verträge für das Portal (Teil 4 B-4, B-5; Entwurf «WMS-Kern» 6.6, Abgleich 26.11.2026; Paket WA). Namen und Datensätze
// wie im Portal-Entwurf. Fehlercodes für 409 (WR-P41): warehouse.wms.order.not_changeable, warehouse.wms.order.not_deletable.

/// <summary>Herkunft eines Portalauftrags: Konto und Vorgang (WR-P42, WR-P48); der Vorgang ist die <c>RequestId</c>.</summary>
public sealed record WmsOrderOrigin(Guid PortalAccountId, Guid OperationId);

/// <summary>Ein Portalauftrag zum Anlegen oder Ändern.</summary>
public sealed record WmsPortalOrderInput(
    string Title,
    DateOnly? OrderDate,
    int Status,
    string CustomerReference,
    string CostCenter,
    string ContactPerson,
    string ContactPhone,
    string ContactMobile,
    string ContactEmail,
    DateOnly? ExecutionDate,
    TimeOnly? ExecutionTime,
    string Description,
    string Remarks,
    IReadOnlyList<WmsPortalOrderAddress> Addresses,
    IReadOnlyList<WmsPortalOrderLine> Lines,
    IReadOnlyList<WmsPortalOrderDocument> Documents);

/// <summary>Adresse eines Portalauftrags (WR-P28: Gebäude-Nr. → Firma, Adresszeile 3 → Stockwerk, Gebäudecode → Distanz).</summary>
public sealed record WmsPortalOrderAddress(
    int Kind,
    int SortOrder,
    Guid? AddressBookId,
    int? BuildingNumber,
    string Name,
    string FirstName,
    string AddressLine1,
    string AddressLine2,
    string AddressLine3,
    string BuildingCode,
    string Zip,
    string City,
    Guid? CountryId,
    string Phone,
    string Mobile,
    string Remarks);

/// <summary>Kundenartikel-Zeile eines Portalauftrags (Artikel über Id oder Nummer).</summary>
public sealed record WmsPortalOrderLine(Guid? ItemId, string? ItemNumber, decimal Quantity, decimal Duration, int OrderTypeNumber, string Room);

/// <summary>Anhang eines Portalauftrags.</summary>
public sealed record WmsPortalOrderDocument(string Title, string FileName, string ContentType, byte[] Content);

/// <summary>Ergebnis eines Schreibzugriffs des Portals.</summary>
public sealed record WmsOrderRef(
    Guid OrderId,
    Guid TaskId,
    uint Version,
    string OrderNumber,
    int TaskNumber,
    long? DossierNumber,
    Guid? DossierId,
    Guid? ResponsibleUserId,
    string Title,
    string ContactEmail,
    DateOnly? ExecutionDate,
    int TaskStatus);

/// <summary>Portalauftrag schreiben (B-4): Anlegen nach WR-56, Ändern nach WR-57, Löschen nach WR-58.</summary>
public interface IWmsPortalOrderIntake
{
    /// <summary>Legt den Auftrag an (wiederholbar über <c>OperationId</c>).</summary>
    Task<Result<WmsOrderRef>> CreateAsync(Guid clientId, WmsPortalOrderInput input, WmsOrderOrigin origin, CancellationToken cancellationToken);

    /// <summary>Ändert den Auftrag, solange Etappe 1 nicht «in Disposition zeigen» ist (WR-57).</summary>
    Task<Result<WmsOrderRef>> UpdateAsync(Guid clientId, Guid orderId, uint expectedVersion, WmsPortalOrderInput input, WmsOrderOrigin origin, CancellationToken cancellationToken);

    /// <summary>Löscht den Auftrag (WR-58).</summary>
    Task<Result<WmsOrderRef>> DeleteAsync(Guid clientId, Guid orderId, WmsOrderOrigin origin, CancellationToken cancellationToken);
}

/// <summary>Filter der Portalaufträge.</summary>
public sealed record WmsPortalOrderFilter(
    string? OrderNumber,
    int? TaskNumber,
    int? PortalStatus,
    DateOnly? ExecutionDate,
    string? Title,
    string? CustomerReference,
    DateOnly? OrderDate,
    string? CostCenter,
    string? ContactPerson,
    string? ContactEmail,
    string? Name1,
    string? Name2);

/// <summary>Sortierung der Portalaufträge.</summary>
public enum WmsPortalOrderSort
{
    /// <summary>Nach Titel.</summary>
    Title = 1,

    /// <summary>Nach Ausführungsdatum.</summary>
    ExecutionDate = 2,

    /// <summary>Nach Auftragsnummer.</summary>
    OrderNumber = 3,
}

/// <summary>Eine Seite Portalaufträge.</summary>
public sealed record WmsPortalOrderPage(IReadOnlyList<WmsPortalOrderView> Items, int TotalCount);

/// <summary>Ein Portalauftrag (Etappe 1) mit Adressen, Zeilen und Dokumenten; <c>LegacyOrderUserId</c> nach B-6.</summary>
public sealed record WmsPortalOrderView(
    Guid OrderId,
    Guid TaskId,
    uint Version,
    string OrderNumber,
    int TaskNumber,
    int OrderTypeNumber,
    string Title,
    DateOnly? OrderDate,
    int TaskStatus,
    bool IsShownInScheduling,
    DateOnly? DossierClosingDate,
    long? DossierNumber,
    string CustomerReference,
    string CostCenter,
    string ContactPerson,
    string ContactPhone,
    string ContactMobile,
    string ContactEmail,
    DateOnly? ExecutionDate,
    TimeOnly? ExecutionTime,
    string Description,
    string Remarks,
    Guid CreatedByPortalAccountId,
    IReadOnlyList<WmsPortalOrderAddress> Addresses,
    IReadOnlyList<WmsPortalOrderLineView> Lines,
    IReadOnlyList<WmsDocumentInfo> Documents,
    int? LegacyOrderUserId = null);

/// <summary>Kundenartikel-Zeile eines gelesenen Portalauftrags.</summary>
public sealed record WmsPortalOrderLineView(
    Guid LineId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    decimal Quantity,
    decimal Duration,
    int OrderTypeNumber,
    string Room,
    decimal Price,
    decimal Amount);

/// <summary>Ein Dokument eines Portalauftrags.</summary>
public sealed record WmsDocumentInfo(Guid Id, string Title, string FileName, string ContentType, long Size);

/// <summary>Inhalt eines Dokuments.</summary>
public sealed record WmsDocumentContent(string FileName, string ContentType, Stream Content);

/// <summary>Portalauftrag lesen (B-5).</summary>
public interface IWmsPortalOrderDirectory
{
    /// <summary>Aufträge des Lagerkunden, geblättert.</summary>
    Task<WmsPortalOrderPage> SearchAsync(
        Guid clientId,
        WmsPortalOrderFilter filter,
        int page,
        int pageSize,
        WmsPortalOrderSort sort,
        bool descending,
        CancellationToken cancellationToken);

    /// <summary>Ein Auftrag des Lagerkunden; <c>null</c>, wenn er nicht dazu gehört.</summary>
    Task<WmsPortalOrderView?> GetAsync(Guid clientId, Guid orderId, CancellationToken cancellationToken);

    /// <summary>Ein Dokument eines Auftrags des Lagerkunden.</summary>
    Task<WmsDocumentContent?> OpenDocumentAsync(Guid clientId, Guid orderId, Guid documentId, CancellationToken cancellationToken);

    /// <summary>Die benutzten Kostenstellen der Aufträge des Lagerkunden.</summary>
    Task<IReadOnlyList<string>> ListCostCentersAsync(Guid clientId, CancellationToken cancellationToken);
}
