using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Project.Application.DossierIntegration;

/// <summary>
/// Kurzangabe eines Dossiers für andere Module (Geschäftskern-Vertrag 2.6): Ids und eigene Felder,
/// keine fremden Namen und keine Anzeigekopien (K-1, K-3), mit dem berechneten Zustand (2.9). Die
/// einzige Quelle des Auftrags für Vorgaben und Sperre.
/// </summary>
/// <param name="Number">Dossiernummer; bei Altdaten leer.</param>
/// <param name="CustomerId">Kunde (nur die Id).</param>
/// <param name="Responsibles">Sachbearbeiter, Berater/Vermittler, Verkäufer (K-5).</param>
/// <param name="IsActive">«Aktiv».</param>
/// <param name="IsOpen">Offen: Abschlussdatum leer oder nicht vor heute.</param>
/// <param name="ClosingDate">Abschlussdatum, auch wenn es in der Zukunft liegt.</param>
/// <param name="IsLocked">Nicht aktiv oder nicht offen; dieselbe Regel in allen Masken (A-Dos-09).</param>
/// <param name="IsDeleted">Logisch gelöscht; gelöschte Dossiers werden geliefert, nicht verschwiegen (K-4).</param>
public sealed record DossierSummaryDto(
    Guid Id,
    long? Number,
    string Name1,
    string Name2,
    string Name3,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    BusinessResponsibles Responsibles,
    DateOnly? OrderDate,
    Guid? QuotationId,
    bool IsActive,
    bool IsOpen,
    DateOnly? ClosingDate,
    bool IsLocked,
    bool IsDeleted);

/// <summary>
/// Was die angeschlossenen Module schon können (Vertrag M-7); was fehlt, blendet die Maske aus.
/// </summary>
/// <param name="Quotations">Offerten (Port P-6): «Offerte wählen».</param>
/// <param name="Orders">Aufträge (Port P-3): Auftragsleiste und Auftrags-Checkliste.</param>
/// <param name="RelatedSearch">Suche nach Angaben von Auftrag und Rechnung (Port P-4).</param>
/// <param name="Invoices">Rechnungen: Leiste «Rechnung»; noch nicht gebaut.</param>
/// <param name="RentAccount">Mietkonto; noch nicht gebaut.</param>
/// <param name="Documents">Dokumentablage: Reiter «Dokumente» (Vorarbeit V-12); noch nicht gebaut.</param>
public sealed record DossierCapabilitiesDto(bool Quotations, bool Orders, bool RelatedSearch, bool Invoices, bool RentAccount, bool Documents);

/// <summary>
/// Angaben der Auftrags-Checkliste für die Serienrechnung (Entwurf 6.5; Altsystem
/// <c>usp_INVOv4_InitNewInvoiceSeries.sql:434-442</c>, <c>:455-463</c>).
/// </summary>
/// <param name="DossierId">Das Dossier, in dem der Auftrag mit seiner Checkliste liegt.</param>
/// <param name="ChecklistId">Auftrags-Checkliste; leer = keine.</param>
/// <param name="IsSerialInvoice">Die Checkliste nimmt an der Serienrechnung teil (auch wenn sie inzwischen gelöscht ist, wie im Original).</param>
/// <param name="IsPreliminaryPayment">Serienrechnung mit Vorauszahlung.</param>
public sealed record OrderChecklistFlagsDto(Guid OrderId, Guid DossierId, Guid? ChecklistId, bool IsSerialInvoice, bool IsPreliminaryPayment);

/// <summary>
/// Projektstamm für die Buchhaltung (Entwurf 6.8, A-Dos-16): die Angaben, die das Original mit dem
/// Trigger <c>utr_PROJ_InsUpdProject</c> in die Zwischendatenbank schreibt, als Ids und Werte. Die
/// spätere Abacus-Schnittstelle übersetzt Mandant, Benutzer, Adresse, Bereich und Sparte.
/// </summary>
/// <param name="Number">Dossiernummer.</param>
/// <param name="CustomerId">Kunde; die Schnittstelle bestimmt daraus die Adressnummer.</param>
/// <param name="CreatedOn">«Erstellungsdatum» (Beginn des Projekts).</param>
/// <param name="ClosingDate">Abschlussdatum als Enddatum des Projekts; leer = offen.</param>
/// <param name="Responsibles">Die drei Zuständigen (ihre Abacus-Nummern kennt die Systemverwaltung).</param>
/// <param name="IsDeleted">Logisch gelöscht (das Original meldet gelöschte Projekte nicht).</param>
/// <param name="CreatedAt">Zeitpunkt der Erfassung.</param>
/// <param name="ChangedAt">Zeitpunkt der letzten Änderung, sonst der Erfassung; danach ist sortiert.</param>
public sealed record DossierLedgerRecordDto(
    Guid Id,
    long? Number,
    string Name1,
    string Name2,
    string Name3,
    Guid? CustomerId,
    DateOnly CreatedOn,
    DateOnly? ClosingDate,
    BusinessResponsibles Responsibles,
    Guid DepartmentId,
    Guid? BranchId,
    bool IsActive,
    bool IsDeleted,
    DateTimeOffset CreatedAt,
    DateTimeOffset ChangedAt);

internal static class DossierIntegrationMapping
{
    public static DossierSummaryDto ToSummary(this Dossier dossier, DateOnly today) =>
        new(
            dossier.Id.Value,
            dossier.Number,
            dossier.Name1,
            dossier.Name2,
            dossier.Name3,
            dossier.DepartmentId,
            dossier.BranchId,
            dossier.CustomerId,
            Responsibles(dossier),
            dossier.OrderDate,
            dossier.QuotationId,
            dossier.IsActive,
            dossier.IsOpenOn(today),
            dossier.ClosingDate,
            dossier.IsLockedOn(today),
            dossier.IsDeleted);

    public static DossierLedgerRecordDto ToLedgerRecord(this Dossier dossier) =>
        new(
            dossier.Id.Value,
            dossier.Number,
            dossier.Name1,
            dossier.Name2,
            dossier.Name3,
            dossier.CustomerId,
            dossier.CreatedOn,
            dossier.ClosingDate,
            Responsibles(dossier),
            dossier.DepartmentId,
            dossier.BranchId,
            dossier.IsActive,
            dossier.IsDeleted,
            dossier.CreatedAt,
            dossier.ModifiedAt ?? dossier.CreatedAt);

    private static BusinessResponsibles Responsibles(Dossier dossier) =>
        new(dossier.ResponsibleUserId, dossier.ConsultantUserId, dossier.SalesUserId);
}
