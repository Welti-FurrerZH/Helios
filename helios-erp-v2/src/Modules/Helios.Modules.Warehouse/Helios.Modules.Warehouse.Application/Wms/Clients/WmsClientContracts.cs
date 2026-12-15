using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.Clients;

/// <summary>Grenzen der Lagerkunden und Benutzer-Einstellungen (Paket WS).</summary>
public static class WmsClientLimits
{
    /// <summary>Vorgabe der Seitengrösse.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>Höchste Seitengrösse.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchste Seite (schützt vor Überlauf beim Überspringen).</summary>
    public const int MaxPage = 100_000;

    /// <summary>Höchste Länge des Suchtexts.</summary>
    public const int MaxSearchLength = 200;

    /// <summary>Höchstens so viele Benutzer-Einstellungen liefert eine Liste.</summary>
    public const int MaxUserSettings = 5_000;

    /// <summary>Höchste Länge eines Textes des Lagerkunden (Kopf, AGB, Fuss; formatierter Text).</summary>
    public const int MaxTextLength = 200_000;

    /// <summary>Höchste Länge der Notizen.</summary>
    public const int MaxNotesLength = 20_000;

    /// <summary>Höchstens so viele Lagerkunden je Abruf über den Vertrag.</summary>
    public const int MaxChunk = 200;
}

/// <summary>
/// Liste der Lagerkunden (Maske «Lagerkunde»): Suche in Nummer, Kürzel und Name, nach Nummer sortiert, geblättert.
/// Recht <c>warehouse.wms.clients.view</c>.
/// </summary>
/// <param name="Search">Suchtext; eine ganze Zahl trifft auch die Nummer genau.</param>
/// <param name="IncludeDeleted">Auch gelöschte Lagerkunden.</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Seitengrösse (1 bis <see cref="WmsClientLimits.MaxPageSize"/>).</param>
public sealed record SearchWmsClients(string? Search, bool IncludeDeleted, int Page, int PageSize) : IQuery<PagedResult<WmsClientRowDto>>;

/// <summary>Ein Lagerkunde mit Sparten und Texten, auch gelöscht. Recht <c>warehouse.wms.clients.view</c>.</summary>
/// <param name="Id">Der Lagerkunde.</param>
public sealed record GetWmsClient(Guid Id) : IQuery<WmsClientDto>;

/// <summary>
/// Legt einen Lagerkunden an (<paramref name="Id"/> leer) oder ändert ihn (WR-01, WR-02, WR-05). Recht
/// <c>warehouse.wms.clients.edit</c>.
/// </summary>
/// <param name="Id">Der Lagerkunde; leer = neu.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Ändern (Pflicht), leer beim Anlegen.</param>
/// <param name="Input">Die Felder.</param>
public sealed record SaveWmsClient(Guid? Id, uint? ExpectedVersion, WmsClientInput Input) : ICommand<Guid>;

/// <summary>Löscht einen Lagerkunden weich (WR-04). Recht <c>warehouse.wms.clients.delete</c>.</summary>
/// <param name="Id">Der Lagerkunde.</param>
/// <param name="ExpectedVersion">Versionsmarke.</param>
public sealed record DeleteWmsClient(Guid Id, uint ExpectedVersion) : ICommand;

/// <summary>Legt eine Sparte an (<paramref name="BranchId"/> leer) oder ändert sie (WR-03). Recht <c>warehouse.wms.clients.edit</c>.</summary>
public sealed record SaveWmsClientBranch(Guid ClientId, Guid? BranchId, int Number, string Abbreviation, string Name, string Notes) : ICommand<Guid>;

/// <summary>Löscht eine Sparte weich, nur ohne WMS-Aufträge (WR-03). Recht <c>warehouse.wms.clients.delete</c>.</summary>
public sealed record DeleteWmsClientBranch(Guid ClientId, Guid BranchId) : ICommand;

/// <summary>
/// Setzt den Standort («Auftragsgruppe») eines Scanner-Benutzers (Kern 3.12; ersetzt <c>tblUser.strOccupation</c>, F-WK-24).
/// Leer speichert einen leeren Standort; die Einstellung bleibt bestehen (ein Entfernen kennt der Kern nicht). Recht
/// <c>warehouse.wms.scannersetup.edit</c>.
/// </summary>
public sealed record SetWmsUserOrderGroup(Guid UserId, string OrderGroup) : ICommand;

/// <summary>Standorte der Scanner-Benutzer mit Namen. Recht <c>warehouse.wms.scannersetup.view</c>.</summary>
public sealed record ListWmsUserSettings : IQuery<IReadOnlyList<WmsUserSettingDto>>;

/// <summary>Zeile der Liste der Lagerkunden.</summary>
public sealed record WmsClientRowDto(
    Guid Id,
    uint Version,
    int Number,
    string Abbreviation,
    string Name,
    Guid CustomerId,
    string CustomerName,
    Guid DepartmentId,
    Guid BranchId,
    string OrderGroup,
    string Email,
    bool IsActive,
    bool IsDeleted);

/// <summary>
/// Lagerkunde (Kern 3.3). <paramref name="NumberHint"/>: Hinweis nach WR-02, wenn die Nummer nicht die Kundennummer ist
/// (kein Fehler, Altdaten).
/// </summary>
public sealed record WmsClientDto(
    Guid Id,
    uint Version,
    int Number,
    string Abbreviation,
    string Name,
    Guid CustomerId,
    string CustomerName,
    int? CustomerNumber,
    Guid DepartmentId,
    Guid BranchId,
    Guid? ResponsibleUserId,
    Guid? ConsultantUserId,
    Guid? SalesUserId,
    Guid? OrderChecklistId,
    string Email,
    IReadOnlyList<WmsClientTextDto> Texts,
    string OrderGroup,
    Guid? DefaultDistanceId,
    string Notes,
    bool IsActive,
    bool IsDeleted,
    int? LegacyId,
    string? NumberHint,
    IReadOnlyList<WmsClientBranchDto> Branches);

/// <summary>Sparte eines Lagerkunden.</summary>
public sealed record WmsClientBranchDto(Guid Id, int Number, string Abbreviation, string Name, string Notes, int? LegacyId);

/// <summary>Texte einer Sprache (WR-05): Mandantenname, Dokumentenkopf, AGB, Fusszeile.</summary>
/// <param name="Language">«de», «fr», «it» oder «en».</param>
public sealed record WmsClientTextDto(string Language, string DisplayName, string DocumentHeader, string Terms, string DocumentFooter);

/// <summary>Felder eines Lagerkunden (Kern 3.3); die Portal-Felder führt Teil 4.</summary>
public sealed record WmsClientInput(
    int Number,
    string Abbreviation,
    string Name,
    Guid CustomerId,
    Guid DepartmentId,
    Guid BranchId,
    Guid? ResponsibleUserId,
    Guid? ConsultantUserId,
    Guid? SalesUserId,
    Guid? OrderChecklistId,
    string? Email,
    IReadOnlyList<WmsClientTextDto>? Texts,
    string? OrderGroup,
    Guid? DefaultDistanceId,
    string? Notes,
    bool IsActive = true);

/// <summary>Standort eines Scanner-Benutzers mit Namen.</summary>
public sealed record WmsUserSettingDto(Guid UserId, string DisplayName, string Initials, string OrderGroup);
