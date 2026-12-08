using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Goods;

/// <summary>Grenzen der Maske «Güter» (R-KL-30 bis R-KL-34).</summary>
public static class CustomerGoodsLimits
{
    /// <summary>Vorgabe der Seitengrösse der Liste.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>Höchste Seitengrösse der Liste.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchste Seite (schützt vor Überlauf beim Überspringen).</summary>
    public const int MaxPage = 100_000;

    /// <summary>Höchste Länge des Suchtexts.</summary>
    public const int MaxSearchLength = 200;

    /// <summary>Höchstens so viele Ids je Abfrage <see cref="ListCustomerGoodsByIds"/>.</summary>
    public const int MaxByIds = 200;

    /// <summary>Höchstens so viele Güter je Speichern, Löschen oder Transfer.</summary>
    public const int MaxBatch = CustomerStorageValues.MaxNewGoods;

    /// <summary>
    /// Güter je Teil der Güterliste: ein Teil ist ein Dokument mit einer Tabelle (Drucklimit 5'000 Zeilen je Dokument,
    /// dazu die Summenzeile). Mehrere Teile fügt <c>IPdfMerger</c> zu einem PDF zusammen.
    /// </summary>
    public const int PrintPartGoods = 4_900;

    /// <summary>Höchstens so viele Teile je Güterliste.</summary>
    public const int MaxPrintParts = 10;

    /// <summary>Höchstens so viele Güter in der Güterliste (<see cref="MaxPrintParts"/> Teile).</summary>
    public const int MaxPrintGoods = MaxPrintParts * PrintPartGoods;
}

/// <summary>
/// Liste der Güter eines Kunden (R-KL-34): auf dem Server gesucht in Etiketten-Nr., Nr., Beschreibung und
/// Eigentümer, sortiert nach Etiketten-Nr., dann Nr., geblättert. Recht <c>warehouse.goods.view</c>.
/// </summary>
/// <param name="CustomerId">Kunde (Pflicht).</param>
/// <param name="Search">Suchtext; eine ganze Zahl trifft auch Etiketten-Nr. und Nr. genau.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Seitengrösse (1 bis <see cref="CustomerGoodsLimits.MaxPageSize"/>).</param>
public sealed record SearchCustomerGoods(Guid CustomerId, string? Search, int Page, int PageSize) : IQuery<PagedResult<CustomerGoodDto>>;

/// <summary>Ein Gut. Recht <c>warehouse.goods.view</c>.</summary>
/// <param name="Id">Gut.</param>
public sealed record GetCustomerGood(Guid Id) : IQuery<CustomerGoodDto>;

/// <summary>
/// Mehrere Güter nach Id, in der Reihenfolge der Ids; fehlende und gelöschte fehlen in der Antwort. Für die Oberfläche
/// nach «Neu»: die neuen Güter stehen oben in der Liste (KE 5.8), die Liste selbst sortiert nach Etiketten-Nr. Höchstens
/// <see cref="CustomerGoodsLimits.MaxByIds"/> Ids je Aufruf. Recht <c>warehouse.goods.view</c>.
/// </summary>
/// <param name="Ids">Güter.</param>
public sealed record ListCustomerGoodsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<CustomerGoodDto>>;

/// <summary>
/// «Neu» (R-KL-30): <paramref name="Count"/> neue Güter des Kunden mit neuer Nr. und nächster Etiketten-Nr. im
/// Bereich Objekt bzw. Kiste, sofort gespeichert. Recht <c>warehouse.goods.edit</c>.
/// </summary>
/// <param name="CustomerId">Kunde.</param>
/// <param name="Count">Anzahl 1 bis 1000.</param>
/// <param name="IsCrate">Kiste (Etiketten ab 600'000) oder Objekt.</param>
public sealed record CreateCustomerGoods(Guid CustomerId, int Count, bool IsCrate) : ICommand<IReadOnlyList<Guid>>;

/// <summary>
/// «Speichern» (R-KL-31): die geänderten Zeilen; Menge nur ohne Lagerort, Etiketten-Nr. je Kunde eindeutig
/// (A-KL-16). Recht <c>warehouse.goods.edit</c>.
/// </summary>
/// <param name="Rows">Geänderte Zeilen mit Versionsmarke.</param>
public sealed record UpdateCustomerGoods(IReadOnlyList<CustomerGoodUpdate> Rows) : ICommand;

/// <summary>
/// «Löschen» (R-KL-32): weich, nur ohne Bestand; die übrigen werden mit «Eintrag ist gesperrt!» gemeldet.
/// Recht <c>warehouse.goods.delete</c>.
/// </summary>
/// <param name="Goods">Güter mit Versionsmarke.</param>
public sealed record DeleteCustomerGoods(IReadOnlyList<GoodVersion> Goods) : ICommand<GoodsBatchResult>;

/// <summary>
/// «Transfer» (R-KL-33): Güter ohne Bestand zum Zielkunden, Zeile leer, Rücknahme 0; die übrigen werden gemeldet
/// (F-KL-21). Recht <c>warehouse.goods.edit</c>.
/// </summary>
/// <param name="Goods">Güter mit Versionsmarke.</param>
/// <param name="TargetCustomerId">Neuer Kunde.</param>
public sealed record TransferCustomerGoods(IReadOnlyList<GoodVersion> Goods, Guid TargetCustomerId) : ICommand<GoodsBatchResult>;

/// <summary>
/// «Drucken» (5.8): Güterliste des Kunden in der Sprache seiner Adresse als PDF. Recht <c>warehouse.goods.view</c>.
/// </summary>
/// <param name="CustomerId">Kunde.</param>
public sealed record BuildGoodsList(Guid CustomerId) : IQuery<CustomerStoragePdf>;

/// <summary>Ein Gut in der Maske «Güter» und in der Korrektur.</summary>
/// <param name="Id">Gut.</param>
/// <param name="CustomerId">Kunde.</param>
/// <param name="UniqueNumber">«Nr.».</param>
/// <param name="LabelNumber">«Etiketten-Nr.».</param>
/// <param name="IsCrate">Kiste.</param>
/// <param name="Quantity">«Menge».</param>
/// <param name="ReturnedQuantity">«Rücknahme».</param>
/// <param name="Balance">«Saldo»: Bestand an Lager (ohne Lagerort 0).</param>
/// <param name="Owner">«Eigentümer».</param>
/// <param name="NetWeight">«Nettogewicht».</param>
/// <param name="Description">«Beschreibung».</param>
/// <param name="Remarks">«Bemerkungen».</param>
/// <param name="StoredSince">«Ersteinlagerung».</param>
/// <param name="IsStored">Das Gut hat einen Lagerort.</param>
/// <param name="LocationPath">Pfad des Lagerorts (leer ohne Ort).</param>
/// <param name="CanChangeQuantity">Die Menge ist änderbar (R-KL-31: nur ohne Lagerort).</param>
/// <param name="Version">Versionsmarke.</param>
public sealed record CustomerGoodDto(
    Guid Id,
    Guid CustomerId,
    int UniqueNumber,
    int? LabelNumber,
    bool IsCrate,
    decimal Quantity,
    decimal ReturnedQuantity,
    decimal Balance,
    string Owner,
    decimal NetWeight,
    string Description,
    string Remarks,
    DateOnly? StoredSince,
    bool IsStored,
    string LocationPath,
    bool CanChangeQuantity,
    uint Version);

/// <summary>Eine geänderte Zeile der Maske «Güter» (R-KL-31).</summary>
/// <param name="Id">Gut.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Laden.</param>
/// <param name="Description">«Beschreibung».</param>
/// <param name="Remarks">«Bemerkungen».</param>
/// <param name="Owner">«Eigentümer».</param>
/// <param name="LabelNumber">«Etiketten-Nr.»; leer oder 0 = keine.</param>
/// <param name="Quantity">«Menge» (nur ohne Lagerort änderbar).</param>
/// <param name="NetWeight">«Nettogewicht».</param>
/// <param name="StoredSince">«Ersteinlagerung».</param>
public sealed record CustomerGoodUpdate(
    Guid Id,
    uint ExpectedVersion,
    string Description,
    string Remarks,
    string Owner,
    int? LabelNumber,
    decimal Quantity,
    decimal NetWeight,
    DateOnly? StoredSince);

/// <summary>Ergebnis von Löschen und Transfer: erledigte Güter und die gesperrten («Eintrag ist gesperrt!»).</summary>
/// <param name="Done">Anzahl erledigter Güter.</param>
/// <param name="Skipped">Gesperrte Güter (Bestand an Lager).</param>
public sealed record GoodsBatchResult(int Done, IReadOnlyList<LockedGood> Skipped);

/// <summary>Ein gesperrtes Gut für die Meldung.</summary>
/// <param name="Id">Gut.</param>
/// <param name="LabelNumber">«Etiketten-Nr.».</param>
/// <param name="Description">«Beschreibung».</param>
public sealed record LockedGood(Guid Id, int? LabelNumber, string Description);
