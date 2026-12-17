using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Functions;

// Verträge der freien Funktionen am Scanner (Entwurf «Scanner-App» 5.6 bis 5.9, 8.3; Paket S4): Auswahllisten von
// «Hinzufügen» (Lagerkunde, Gruppe, Artikel) und Artikelwahl auf der Liste. Scans und Abschluss laufen über S1 (Routen
// drafts/…) und die Regeln AddSerialsPolicy, StoreInPolicy, DisposePolicy, TransferOutPolicy und TransferInPolicy.
// Entfallen nach C-097 (ohne Fundstelle im Gerät): die Anzahl der eigenen offenen Umlagerungs-Ausgänge (Entwurf WR-S43).

/// <summary>Eintrag einer Auswahlliste am Gerät (Felder «Mandant», «Gruppe», «Artikel», <c>APP/Views/SearchPage.cs</c>).</summary>
/// <param name="Id">Lagerkunde, Gruppe bzw. Kundenartikel.</param>
/// <param name="Label">Anzeige: Name des Lagerkunden, Name der Gruppe bzw. «Artikelnummer Bezeichnung».</param>
public sealed record ScannerOptionDto(Guid Id, string Label);

/// <summary>
/// Lagerkunden für «Hinzufügen» (Route <c>GET clients</c>; WR-S40): aktiv, nicht gelöscht, mit Kürzel, nach Name.
/// Quelle <c>SP/usp_WMS_SD_WARE_GetClientGroupItem.sql:28-34</c> (Typ 0).
/// </summary>
public sealed record ListScannerClients : IQuery<IReadOnlyList<ScannerOptionDto>>;

/// <summary>
/// Gruppen eines Lagerkunden (Route <c>GET clients/{id}/groups</c>), nach Name. Quelle
/// <c>SP/usp_WMS_SD_WARE_GetClientGroupItem.sql:36-43</c> (Typ 1).
/// </summary>
/// <param name="ClientId">Lagerkunde.</param>
public sealed record ListScannerGroups(Guid ClientId) : IQuery<IReadOnlyList<ScannerOptionDto>>;

/// <summary>
/// Aktive Kundenartikel mit Seriennummern einer Gruppe (Route <c>GET groups/{id}/items?search=</c>), nach Bezeichnung,
/// gesucht in Nummer und Name. Quelle <c>SP/usp_WMS_SD_WARE_GetClientGroupItem.sql:44-55</c> (Typ 2).
/// </summary>
/// <param name="GroupId">Gruppe.</param>
/// <param name="Search">Teiltext (Feld «Suche», <c>SearchViewModel.cs:111-113</c>).</param>
public sealed record ListScannerItems(Guid GroupId, string? Search) : IQuery<IReadOnlyList<ScannerOptionDto>>;

/// <summary>
/// WR-S40: Lagerkunde und Artikel der Liste «Hinzufügen» wählen (Route <c>PUT drafts/{id}/item</c>); ein Wechsel leert
/// die Liste (<c>AddViewModel.cs:351-398</c>). Ohne Artikel gilt nur der Lagerkunde (Wahl von Mandant oder Gruppe):
/// Ein gewählter Artikel fällt weg, und ein Scan der Artikelnummer erkennt danach den Artikel dieses Lagerkunden
/// (<c>AddViewModel.cs:328-341</c>).
/// </summary>
/// <param name="DraftId">Liste «Hinzufügen».</param>
/// <param name="ClientId">Lagerkunde mit Kürzel.</param>
/// <param name="ItemId">Aktiver Kundenartikel des Lagerkunden mit Seriennummern; leer = nur den Lagerkunden wählen.</param>
public sealed record SelectScannerItem(Guid DraftId, Guid ClientId, Guid? ItemId) : ICommand<ScanDraftDto>;

/// <summary>Regelnamen des Pakets S4 (die übrigen kommen aus Teil 1 und S1).</summary>
public static class ScannerFunctionRuleNames
{
    /// <summary>Abschluss einer leeren Liste (gleicher Name wie bei den Aufträgen).</summary>
    public const string DraftEmpty = "wms.scanner.draft_empty";

    /// <summary>Lagerkunde ohne Kürzel, inaktiv, gelöscht oder unbekannt.</summary>
    public const string ClientNotAvailable = "wms.scanner.client_not_available";

    /// <summary>Kundenartikel unbekannt, inaktiv, gelöscht, eines anderen Lagerkunden oder ohne Seriennummern.</summary>
    public const string ItemNotSelectable = "wms.scanner.item_not_selectable";
}

/// <summary>Grenzen des Pakets S4.</summary>
public static class ScannerFunctionLimits
{
    /// <summary>Höchstlänge des Suchtexts der Artikelliste.</summary>
    public const int SearchMaxLength = 100;
}

public sealed class ListScannerGroupsValidator : AbstractValidator<ListScannerGroups>
{
    public ListScannerGroupsValidator() => RuleFor(query => query.ClientId).NotEmpty();
}

public sealed class ListScannerItemsValidator : AbstractValidator<ListScannerItems>
{
    public ListScannerItemsValidator()
    {
        RuleFor(query => query.GroupId).NotEmpty();
        RuleFor(query => query.Search).MaximumLength(ScannerFunctionLimits.SearchMaxLength);
    }
}

public sealed class SelectScannerItemValidator : AbstractValidator<SelectScannerItem>
{
    public SelectScannerItemValidator()
    {
        RuleFor(command => command.DraftId).NotEmpty();
        RuleFor(command => command.ClientId).NotEmpty();
        RuleFor(command => command.ItemId).NotEqual(Guid.Empty).When(command => command.ItemId is not null);
    }
}
