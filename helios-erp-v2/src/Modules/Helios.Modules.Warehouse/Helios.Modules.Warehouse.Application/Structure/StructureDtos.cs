using Helios.Modules.Warehouse.Domain.Locations;

namespace Helios.Modules.Warehouse.Application.Structure;

/// <summary>Ein Ort im Baum der Maske «Lager» (Entwurf «Lager» 8.4 «L2»).</summary>
/// <param name="Id">Der Ort.</param>
/// <param name="ParentId">Übergeordneter Ort; leer beim Lagerhaus und bei Container/Liftvan «nicht im Lager».</param>
/// <param name="Kind">Art (1 Lagerhaus … 6 Liftvan).</param>
/// <param name="Label">Bezeichnung im Baum (R-L09).</param>
/// <param name="IsCheckedIn">«im Lager».</param>
/// <param name="HasContent">Am Ort liegt Bestand oder eine Belegung (der Knoten lässt sich aufklappen, auch ohne Kinder).</param>
/// <param name="Version">Versionsmarke des Orts.</param>
public sealed record LocationNodeDto(
    Guid Id,
    Guid? ParentId,
    StorageLocationKind Kind,
    string Label,
    bool IsCheckedIn,
    bool HasContent,
    uint Version);

/// <summary>Arten einer Zeile der Inhaltsliste (<see cref="ContentRowDto.RowKind"/>).</summary>
public static class ContentRowKinds
{
    /// <summary>Ein untergeordneter Ort.</summary>
    public const string Location = "location";

    /// <summary>Ein Bestand am Ort.</summary>
    public const string Stock = "stock";

    /// <summary>Eine Belegung durch Kundengüter am Ort.</summary>
    public const string Occupancy = "occupancy";
}

/// <summary>
/// Zeile der Inhaltsliste (R-L11): Kinder des gewählten Orts – Orte, Bestände, Belegungen.
/// </summary>
/// <param name="RowKind"><see cref="ContentRowKinds"/>.</param>
/// <param name="Id">Ort, Bestand oder Belegung.</param>
/// <param name="LocationId">Ort der Zeile: bei einem Ort er selbst, sonst der Ort des Bestands bzw. der Belegung.</param>
/// <param name="ItemId">Artikel (Bestand, Belegung mit Artikel).</param>
/// <param name="Name">Bezeichnung: Ort nach R-L09, Bestand «Artikel (V)/(M)», Belegung der Kunde.</param>
/// <param name="Quantity">Bestand bzw. offene Menge der Belegung; leer bei Orten.</param>
/// <param name="OrderNumbers">
/// Aufträge: bei einer Belegung ihr Auftrag, bei einem belegten Ort die Aufträge seiner Güter (Abweichung
/// vom Entwurf: Liste statt <c>int? OrderNumber</c>, weil der Ort mehrere zeigt, R-L11).
/// </param>
/// <param name="CustomerName">Kunde der Belegung bzw. die Kunden der Güter eines Orts, mit Komma verbunden.</param>
/// <param name="StoredSince">«LD Cre.-Datum»: eingelagert seit (nur Bestand).</param>
public sealed record ContentRowDto(
    string RowKind,
    Guid Id,
    Guid? LocationId,
    Guid? ItemId,
    string Name,
    decimal? Quantity,
    IReadOnlyList<int> OrderNumbers,
    string CustomerName,
    DateTimeOffset? StoredSince);

/// <summary>Freigabe eines Orts für einen Bereich (R-L06).</summary>
/// <param name="DepartmentId">Der Bereich.</param>
/// <param name="DepartmentName">Name des Bereichs; leer, wenn er unbekannt ist.</param>
public sealed record LocationShareDto(Guid DepartmentId, string DepartmentName);

/// <summary>Summen eines Lagerhauses (R-L08).</summary>
/// <param name="Racks">Gestelle (total).</param>
/// <param name="Bins">Fächer (total).</param>
/// <param name="VolumeM3">Volumen (total): Summe der Fachvolumen.</param>
public sealed record LocationTotalsDto(int Racks, int Bins, decimal VolumeM3);

/// <summary>
/// Eigenschaften eines Orts (Entwurf «Lager» 3.1) mit Freigaben, Summen und dem, was der Benutzer
/// ändern darf (R-L05).
/// </summary>
/// <param name="Id">Der Ort.</param>
/// <param name="Kind">Art.</param>
/// <param name="ParentId">Übergeordneter Ort.</param>
/// <param name="IsCheckedIn">«im Lager».</param>
/// <param name="Name">Name (Container/Liftvan: Text).</param>
/// <param name="Number">Nummer (Container/Liftvan).</param>
/// <param name="VolumeM3">Volumen (Arten 2–6).</param>
/// <param name="DepartmentId">Bereich (Lagerhaus).</param>
/// <param name="DepartmentName">Name des Bereichs.</param>
/// <param name="CustomerId">Kunde (Lagerhaus).</param>
/// <param name="CustomerName">Name des Kunden; leer ohne oder unbekannt.</param>
/// <param name="Street1">Strasse 1.</param>
/// <param name="Street2">Strasse 2.</param>
/// <param name="PostalCode">PLZ.</param>
/// <param name="City">Ort.</param>
/// <param name="CountryId">Land.</param>
/// <param name="Phone">Telefon.</param>
/// <param name="Fax">Telefax.</param>
/// <param name="IsRepair">Reparatur.</param>
/// <param name="IsBonded">OZL (Fach).</param>
/// <param name="IsFreeZone">ZFL (Fach).</param>
/// <param name="IsReserved">Reservieren (Fach).</param>
/// <param name="LengthM">Länge (m).</param>
/// <param name="BreadthM">Breite (m).</param>
/// <param name="HeightM">Höhe (m).</param>
/// <param name="IsRented">Vermietet (nur Anzeige).</param>
/// <param name="Shares">Freigaben (Fach, Container, Liftvan).</param>
/// <param name="Totals">Summen (nur Lagerhaus).</param>
/// <param name="Path">Pfad nach R-L10 (ohne Zusätze).</param>
/// <param name="Label">Bezeichnung nach R-L09.</param>
/// <param name="CanEdit">Der Benutzer darf den Ort ändern, umbenennen und umhängen.</param>
/// <param name="CanChangeDepartment">Der Benutzer darf den Bereich ändern (Administrator, Lagerhaus).</param>
/// <param name="CanEditFlags">Der Benutzer darf OZL und ZFL ändern (R-L05).</param>
/// <param name="CanEditShares">Der Benutzer darf die Bereiche zuordnen (Administrator, Arten 4–6).</param>
/// <param name="CanDelete">Der Benutzer darf den Ort löschen, und R-L04 erlaubt es.</param>
/// <param name="Version">Versionsmarke.</param>
public sealed record LocationDetailDto(
    Guid Id,
    StorageLocationKind Kind,
    Guid? ParentId,
    bool IsCheckedIn,
    string Name,
    string Number,
    decimal VolumeM3,
    Guid? DepartmentId,
    string DepartmentName,
    Guid? CustomerId,
    string CustomerName,
    string Street1,
    string Street2,
    string PostalCode,
    string City,
    Guid? CountryId,
    string Phone,
    string Fax,
    bool IsRepair,
    bool IsBonded,
    bool IsFreeZone,
    bool IsReserved,
    decimal LengthM,
    decimal BreadthM,
    decimal HeightM,
    bool IsRented,
    IReadOnlyList<LocationShareDto> Shares,
    LocationTotalsDto? Totals,
    string Path,
    string Label,
    bool CanEdit,
    bool CanChangeDepartment,
    bool CanEditFlags,
    bool CanEditShares,
    bool CanDelete,
    uint Version);

/// <summary>Zeile der Reiter «Container» und «Palettenplatz/Liftvan».</summary>
/// <param name="Id">Der Container bzw. Liftvan.</param>
/// <param name="Kind">Art (5 oder 6).</param>
/// <param name="Number">Nummer.</param>
/// <param name="Name">Name (Text).</param>
/// <param name="IsCheckedIn">«im Lager».</param>
/// <param name="IsRented">«Vermietet».</param>
/// <param name="LengthM">Länge (m).</param>
/// <param name="BreadthM">Breite (m).</param>
/// <param name="HeightM">Höhe (m).</param>
/// <param name="Path">Pfad; leer, wenn der Ort ausserhalb des Sichtbereichs liegt (R-L05).</param>
/// <param name="IsVisible">
/// Der Ort liegt im Sichtbereich (R-L05): nur dann lässt er sich wählen und öffnen. Die Liste zeigt
/// alle Container bzw. Liftvans wie das Original, Inhalt und Eigenschaften aber nur im Sichtbereich.
/// </param>
/// <param name="CanEdit">Der Benutzer darf ihn ändern, ein- und auschecken (R-L05).</param>
/// <param name="Version">Versionsmarke.</param>
public sealed record ContainerRowDto(
    Guid Id,
    StorageLocationKind Kind,
    string Number,
    string Name,
    bool IsCheckedIn,
    bool IsRented,
    decimal LengthM,
    decimal BreadthM,
    decimal HeightM,
    string Path,
    bool IsVisible,
    bool CanEdit,
    uint Version);

/// <summary>Eintrag der Ortsauswahl (Quelle, Ziel, Lagerort eines Guts; Entwurf «Lager» 6.5).</summary>
/// <param name="Id">Der Ort.</param>
/// <param name="Kind">Art.</param>
/// <param name="Path">Pfad nach R-L10 mit «; (OZL)»/«; (ZFL)» und bei Quellen « (Menge)».</param>
/// <param name="IsBonded">OZL.</param>
/// <param name="IsFreeZone">ZFL.</param>
/// <param name="Quantity">Bestand des verlangten Artikels am Ort; leer ohne Artikel oder ohne Bestand.</param>
public sealed record LocationOptionDto(
    Guid Id,
    StorageLocationKind Kind,
    string Path,
    bool IsBonded,
    bool IsFreeZone,
    decimal? Quantity);

/// <summary>Bestand eines Artikels (Entwurf «Lager» 6.5, R-L51).</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Total">Bestand an allen Orten.</param>
/// <param name="AvailableInDepartment">Bestand an Orten mit Freigabe für den Bereich (R-L51).</param>
public sealed record ItemStockDto(Guid ItemId, decimal Total, decimal AvailableInDepartment);

/// <summary>Welche Teile des Hosts angeschlossen sind (Entwurf «Lager» 6.5; <c>RentAccount</c> entfällt, Gesamtplan).</summary>
/// <param name="Orders">Auftrag (Buchen auf Auftrag, Nachmeldung).</param>
/// <param name="Names">Namen von Kunden, Bereichen, Benutzern.</param>
public sealed record WarehouseCapabilitiesDto(bool Orders, bool Names);
