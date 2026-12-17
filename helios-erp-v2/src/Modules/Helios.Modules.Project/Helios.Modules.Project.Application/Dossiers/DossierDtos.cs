using Helios.Modules.Project.Domain.Dossiers;

namespace Helios.Modules.Project.Application.Dossiers;

/// <summary>Ein Dossier, wie die Maske es zeigt (Entwurf 8.3).</summary>
/// <param name="Number">Dossiernummer; bei Altdaten leer.</param>
/// <param name="NumberFormatted">Nummer mit Punkten für Listen und Druck (<c>226.11.04.003</c>); die Maske zeigt sie ohne Punkte.</param>
/// <param name="State">Zustand am heutigen Tag (Entwurf 3.5).</param>
/// <param name="IsLocked">Gesperrt: inaktiv oder Abschlussdatum vor heute (Auftrags- und Rechnungsleiste, R-24).</param>
/// <param name="CustomerName">Anzeigekopie des Kundennamens.</param>
/// <param name="QuotationNumber">Anzeigekopie der Offertnummer; leer ohne Offerte.</param>
/// <param name="Version">Versionsmarke für «Zuständigkeit ändern» und «Aktiv».</param>
public sealed record DossierDto(
    Guid Id,
    long? Number,
    string NumberFormatted,
    DossierState State,
    bool IsActive,
    bool IsLocked,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    string CustomerName,
    int? CustomerNumber,
    string Name1,
    string Name2,
    string Name3,
    DateOnly CreatedOn,
    DateOnly? OrderDate,
    DateOnly? ClosingDate,
    Guid? ResponsibleUserId,
    Guid? ConsultantUserId,
    Guid? SalesUserId,
    Guid? QuotationId,
    string QuotationNumber,
    Guid? ChecklistId,
    bool IsWarehouseDossier,
    int? LegacyId,
    uint Version);

/// <summary>Treffer der Dossiersuche (Spalten: Dossier-Nr., Bezeichnung, Sachbearbeiter, Kunde, Zustand).</summary>
public sealed record DossierListItemDto(
    Guid Id,
    long? Number,
    string Name1,
    string Name2,
    string CustomerName,
    int? CustomerNumber,
    Guid? ResponsibleUserId,
    Guid DepartmentId,
    Guid? BranchId,
    DateOnly? OrderDate,
    DateOnly? ClosingDate,
    DossierState State,
    bool IsActive);

/// <summary>
/// Auswahlzeile für andere Masken (Auftrag, Rechnung, Serienrechnung, Mietkonto, Zieldossier beim
/// Transfer, Schnellerfassung des WMS), mit der eigenen Kundenkopie (Vertrag K-3).
/// </summary>
/// <param name="CustomerId">
/// Kunde des Dossiers (Modul Kunden); zuletzt angefügt, damit bestehende Aufrufer gleich bleiben. Die Schnellerfassung
/// des WMS vergleicht ihn statt des Namens (WR-M31).
/// </param>
public sealed record DossierOptionDto(
    Guid Id,
    long? Number,
    string Name1,
    string CustomerName,
    Guid DepartmentId,
    Guid? BranchId,
    DossierState State,
    DateOnly? ClosingDate,
    bool IsActive,
    bool IsDeleted,
    int? LegacyId,
    Guid? CustomerId = null);

internal static class DossierMapping
{
    public static DossierDto ToDto(this Dossier dossier, DateOnly today) =>
        new(
            dossier.Id.Value,
            dossier.Number,
            DossierNumber.Format(dossier.Number),
            dossier.StateOn(today),
            dossier.IsActive,
            dossier.IsLockedOn(today),
            dossier.DepartmentId,
            dossier.BranchId,
            dossier.CustomerId,
            dossier.CustomerName,
            dossier.CustomerNumber,
            dossier.Name1,
            dossier.Name2,
            dossier.Name3,
            dossier.CreatedOn,
            dossier.OrderDate,
            dossier.ClosingDate,
            dossier.ResponsibleUserId,
            dossier.ConsultantUserId,
            dossier.SalesUserId,
            dossier.QuotationId,
            dossier.QuotationNumber,
            dossier.ChecklistId,
            dossier.IsWarehouseDossier,
            dossier.LegacyId,
            dossier.Version);

    public static DossierListItemDto ToListItem(this Dossier dossier, DateOnly today) =>
        new(
            dossier.Id.Value,
            dossier.Number,
            dossier.Name1,
            dossier.Name2,
            dossier.CustomerName,
            dossier.CustomerNumber,
            dossier.ResponsibleUserId,
            dossier.DepartmentId,
            dossier.BranchId,
            dossier.OrderDate,
            dossier.ClosingDate,
            dossier.StateOn(today),
            dossier.IsActive);

    public static DossierOptionDto ToOption(this Dossier dossier, DateOnly today) =>
        new(
            dossier.Id.Value,
            dossier.Number,
            dossier.Name1,
            dossier.CustomerName,
            dossier.DepartmentId,
            dossier.BranchId,
            dossier.StateOn(today),
            dossier.ClosingDate,
            dossier.IsActive,
            dossier.IsDeleted,
            dossier.LegacyId,
            dossier.CustomerId);
}
