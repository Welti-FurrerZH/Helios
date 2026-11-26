using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Orders;

/// <summary>
/// Ein Auftrag mit Kopf, Versionsmarke, Sperrgründen und Bearbeitbarkeit (Einzelabruf, Entwurf 8.3
/// <c>GetOrder</c>). Etappen, Positionen und Summen liest die Oberfläche über die Routen des Pakets 4.
/// </summary>
/// <param name="Id">Id des Auftrags.</param>
/// <param name="Number">Auftragsnummer.</param>
/// <param name="LegacyId">Schlüssel im Altsystem, nur für übernommene Aufträge.</param>
/// <param name="DepartmentId">Bereich; nach der Anlage nicht änderbar.</param>
/// <param name="BranchId">Sparte; nach der Anlage nicht änderbar.</param>
/// <param name="DossierId">Dossier.</param>
/// <param name="DossierNumber">Nummer des Dossiers; leer ohne Dossier oder ohne angeschlossenes Dossier.</param>
/// <param name="DossierClosingDate">Abschlussdatum des Dossiers; ein Etappendatum danach lehnt der Server ab (R-33).</param>
/// <param name="QuotationId">Offerte, aus der der Auftrag entstand.</param>
/// <param name="QuotationVersion">Version der Offerte; ohne Offerte 1.</param>
/// <param name="ParentOrderId">Hauptauftrag eines Unterauftrags.</param>
/// <param name="ParentOrderNumber">Nummer des Hauptauftrags.</param>
/// <param name="SourceOrderId">Auftrag des auftraggebenden Bereichs (Referenzauftrag, Entwurf 4.11).</param>
/// <param name="SourceOrderNumber">«Referenz-Auftrags-Nr.».</param>
/// <param name="Status">Status (Liste 1092); nie von Hand.</param>
/// <param name="Language">Sprache der Texte und Papiere (de, fr, it, en).</param>
/// <param name="ExchangeRate">Gespeicherter Kurs der Auftragswährung (R-15); ohne Fremdwährung 1.</param>
/// <param name="Data">Die änderbaren Angaben des Kopfs, wie «Speichern» sie schreibt.</param>
/// <param name="TaskCount">Anzahl nicht gelöschter Etappen.</param>
/// <param name="Locks">Sperrgründe (R-33, R-34); leer, wenn nichts sperrt.</param>
/// <param name="CanEdit">Der Benutzer darf ändern, und nichts sperrt.</param>
/// <param name="CanDelete">Der Benutzer darf löschen, nichts sperrt, und alle Etappen haben Status unter 17 (R-38).</param>
/// <param name="CreatedAt">Angelegt am.</param>
/// <param name="CreatedBy">Angelegt von.</param>
/// <param name="ModifiedAt">Zuletzt geändert am (nur der Kopf).</param>
/// <param name="ModifiedBy">Zuletzt geändert von.</param>
/// <param name="Version">Versionsmarke des Kopfs; sie ändert sich nicht bei Änderungen an Etappen und Positionen.</param>
public sealed record OrderDto(
    Guid Id,
    int Number,
    int? LegacyId,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? DossierId,
    long? DossierNumber,
    DateOnly? DossierClosingDate,
    Guid? QuotationId,
    int QuotationVersion,
    Guid? ParentOrderId,
    int? ParentOrderNumber,
    Guid? SourceOrderId,
    int? SourceOrderNumber,
    int Status,
    string Language,
    decimal ExchangeRate,
    OrderHeaderData Data,
    int TaskCount,
    IReadOnlyList<OrderLockDto> Locks,
    bool CanEdit,
    bool CanDelete,
    DateTimeOffset CreatedAt,
    string CreatedBy,
    DateTimeOffset? ModifiedAt,
    string? ModifiedBy,
    uint Version);

/// <summary>Zeile der Trefferliste der Auftragssuche.</summary>
/// <remarks>
/// Namen von Kunde, Adresse, Bereich und Benutzern stehen nicht darin: Die Oberfläche holt sie
/// gebündelt über die Auswahlabfragen der anderen Masken (Vertrag M-8, V-05).
/// </remarks>
/// <param name="Id">Id des Auftrags.</param>
/// <param name="Number">Auftragsnummer.</param>
/// <param name="Title">Titel.</param>
/// <param name="Status">Status (Liste 1092).</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="BranchId">Sparte.</param>
/// <param name="CustomerId">Debitor.</param>
/// <param name="CustomerAddressId">Kundenadresse.</param>
/// <param name="DossierId">Dossier.</param>
/// <param name="DossierNumber">Nummer des Dossiers; leer ohne angeschlossenes Dossier.</param>
/// <param name="QuotationId">Offerte.</param>
/// <param name="ParentOrderId">Hauptauftrag eines Unterauftrags.</param>
/// <param name="ResponsibleUserId">Sachbearbeiter.</param>
/// <param name="ExternalUserId">Berater/Vermittler.</param>
/// <param name="CustomerReference">Referenz des Kunden.</param>
/// <param name="CurrencyId">Fremdwährung oder <c>null</c>.</param>
/// <param name="TaskCount">Anzahl nicht gelöschter Etappen.</param>
/// <param name="FirstTaskDate">Frühestes «Datum von» der Etappen; leer ohne Etappe.</param>
/// <param name="TotalAmount">
/// Wirksamer Gesamtbetrag ohne MwSt. in Hauswährung: im Pauschal-Modus der Pauschalbetrag, sonst die
/// Summe der Positionen; <c>null</c>, solange keine Summen vorliegen.
/// </param>
/// <param name="Version">Versionsmarke des Kopfs.</param>
public sealed record OrderListItemDto(
    Guid Id,
    int Number,
    string Title,
    int Status,
    DateOnly OrderDate,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    Guid? CustomerAddressId,
    Guid? DossierId,
    long? DossierNumber,
    Guid? QuotationId,
    Guid? ParentOrderId,
    Guid? ResponsibleUserId,
    Guid? ExternalUserId,
    string CustomerReference,
    Guid? CurrencyId,
    int TaskCount,
    DateOnly? FirstTaskDate,
    decimal? TotalAmount,
    uint Version);

/// <summary>Auswahlzeile eines Auftrags für andere Masken (nur Anmeldung; Entwurf 6.3).</summary>
/// <param name="Id">Id des Auftrags.</param>
/// <param name="Number">Auftragsnummer.</param>
/// <param name="Title">Titel.</param>
/// <param name="CustomerId">Debitor (nur die Id).</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="DossierId">Dossier.</param>
/// <param name="Status">Status (Liste 1092).</param>
/// <param name="IsDeleted">Gelöscht: steht nicht mehr zur Auswahl, bestehende Verweise bleiben lesbar.</param>
public sealed record OrderOptionDto(
    Guid Id,
    int Number,
    string Title,
    Guid? CustomerId,
    Guid DepartmentId,
    Guid? DossierId,
    int Status,
    bool IsDeleted);

internal static class OrderMapping
{
    public static OrderSummaryDto ToSummary(this OrderEntry order, int taskCount) =>
        new(
            order.Id.Value,
            order.Number,
            order.Title,
            order.Status,
            order.OrderDate,
            order.DepartmentId,
            order.BranchId,
            order.CustomerId,
            order.DossierId,
            order.QuotationId,
            order.ParentOrderId?.Value,
            taskCount,
            order.Version,
            order.IsDeleted);

    public static OrderOptionDto ToOption(this OrderEntry order) =>
        new(
            order.Id.Value,
            order.Number,
            order.Title,
            order.CustomerId,
            order.DepartmentId,
            order.DossierId,
            order.Status,
            order.IsDeleted);
}
