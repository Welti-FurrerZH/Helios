using Helios.Modules.Warehouse.Application.CustomerStorage.Goods;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Corrections;

/// <summary>Grenzen der Maske «Kunden-Güter Buchungen korrigieren» (R-KL-40 bis R-KL-42).</summary>
public static class GoodsCorrectionLimits
{
    /// <summary>Vorgabe der Seitengrösse der Suche.</summary>
    public const int DefaultPageSize = 100;

    /// <summary>Höchste Seitengrösse der Suche.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchste Seite.</summary>
    public const int MaxPage = 100_000;

    /// <summary>Höchstens so viele Güter je Laden (8.5).</summary>
    public const int MaxGoods = 200;

    /// <summary>Höchstens so viele Journalzeilen je Laden.</summary>
    public const int MaxJournalRows = 20_000;

    /// <summary>Höchstens so viele Journalzeilen je Speichern.</summary>
    public const int MaxCorrections = 5_000;
}

/// <summary>
/// Suche (R-KL-40): Güter mit Lagermiete-Zeile; die Auftrags-Nr. bestimmt Auftrag und Kunde, Kunde, Bereich und
/// Sparte der Zeile schränken ein (berichtigt F-KL-16). Mindestens Kunde, Auftrags-Nr. oder Bereich ist nötig.
/// Recht <c>warehouse.goodscorrections.view</c>.
/// </summary>
/// <param name="DepartmentId">
/// Bereich der Lagermiete-Zeile; wirkt nur für Administratoren, sonst gilt der eigene Bereich des Benutzers (KE 4.7).
/// </param>
/// <param name="BranchId">Sparte der Lagermiete-Zeile.</param>
/// <param name="CustomerId">Kunde des Guts (bei einer Auftrags-Nr. gilt deren Kunde).</param>
/// <param name="OrderNumber">Auftrags-Nr.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Seitengrösse.</param>
public sealed record SearchCorrectionGoods(Guid? DepartmentId, Guid? BranchId, Guid? CustomerId, int? OrderNumber, int Page, int PageSize)
    : IQuery<PagedResult<CorrectionGoodRowDto>>;

/// <summary>
/// Laden (R-KL-41): je Auftrag und Artikel der Lagermiete-Zeilen der gewählten Güter Menge, Rücknahme, Saldo; die
/// Güter; je Gut sein Journal (neueste zuerst). Höchstens 200 Güter. Recht <c>warehouse.goodscorrections.view</c>.
/// </summary>
/// <param name="GoodIds">Gewählte Güter.</param>
public sealed record LoadGoodsCorrection(IReadOnlyList<Guid> GoodIds) : IQuery<GoodsCorrectionDto>;

/// <summary>
/// Speichern (R-KL-42): nur geänderte Journalzeilen, nur Valuta und Text; Mengen, Orte, Typ und das Gut bleiben
/// (berichtigt F-KL-17). Recht <c>warehouse.goodscorrections.edit</c>.
/// </summary>
/// <param name="Rows">Geänderte Journalzeilen mit Versionsmarke.</param>
public sealed record CorrectGoodsJournal(IReadOnlyList<GoodsJournalCorrection> Rows) : ICommand;

/// <summary>Ein Treffer der Suche (A-KL-19: Etiketten-Nr., Beschreibung, Saldo).</summary>
/// <param name="Id">Gut.</param>
/// <param name="LabelNumber">«Etiketten-Nr.».</param>
/// <param name="Description">«Beschreibung».</param>
/// <param name="Balance">«Saldo» (ohne Lagerort 0, wie das Original).</param>
public sealed record CorrectionGoodRowDto(Guid Id, int? LabelNumber, string Description, decimal Balance);

/// <summary>Was die Korrektur geladen hat.</summary>
/// <param name="RentGroups">Je Auftrag und Artikel die Summen der Lagermiete-Zeilen.</param>
/// <param name="Goods">Die Güter.</param>
/// <param name="Journal">Journal der Güter, je Gut neueste zuerst.</param>
public sealed record GoodsCorrectionDto(
    IReadOnlyList<CorrectionRentGroupDto> RentGroups,
    IReadOnlyList<CustomerGoodDto> Goods,
    IReadOnlyList<CorrectionJournalRowDto> Journal);

/// <summary>Summe der Lagermiete-Zeilen eines Auftrags und Artikels.</summary>
/// <param name="OrderId">Auftrag.</param>
/// <param name="DossierNumber">Dossier-Nr.</param>
/// <param name="OrderNumber">Auftrags-Nr.</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="ItemName">Artikel.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="ReturnedQuantity">Rücknahme.</param>
/// <param name="Balance">Saldo.</param>
public sealed record CorrectionRentGroupDto(
    Guid OrderId,
    long? DossierNumber,
    int OrderNumber,
    DateOnly OrderDate,
    string ItemName,
    decimal Quantity,
    decimal ReturnedQuantity,
    decimal Balance);

/// <summary>Eine Journalzeile eines Guts.</summary>
/// <param name="Id">Journalzeile.</param>
/// <param name="GoodId">Gut.</param>
/// <param name="Movement">Typ (1 Einlagerung, 2 Auslagerung, 3 Umlagerung; andere aus den Altdaten).</param>
/// <param name="Quantity">Menge.</param>
/// <param name="ValueDate">Valuta (korrigierbar).</param>
/// <param name="Text">Text (korrigierbar).</param>
/// <param name="FromPath">«von».</param>
/// <param name="ToPath">«nach».</param>
/// <param name="MovedAt">Zeitpunkt der Bewegung.</param>
/// <param name="Version">Versionsmarke.</param>
public sealed record CorrectionJournalRowDto(
    Guid Id,
    Guid GoodId,
    int Movement,
    decimal Quantity,
    DateOnly ValueDate,
    string Text,
    string FromPath,
    string ToPath,
    DateTimeOffset MovedAt,
    uint Version);

/// <summary>Eine geänderte Journalzeile (R-KL-42).</summary>
/// <param name="Id">Journalzeile.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Laden.</param>
/// <param name="ValueDate">Valuta.</param>
/// <param name="Text">Text.</param>
public sealed record GoodsJournalCorrection(Guid Id, uint ExpectedVersion, DateOnly ValueDate, string Text);
