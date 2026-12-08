using Helios.Shared.Application.Messaging;

namespace Helios.Modules.Warehouse.Application.Printing;

/// <summary>
/// Die Listen der Maske «Lager» (Entwurf «Lager» 8.4 «L6»). Die Nummern sind die des Originals
/// (<c>RP:60-101</c>); die Auswahl zeigt sie in der Reihenfolge 1, 4, 5, 2, 3, 6.
/// </summary>
public enum WarehouseListKind
{
    /// <summary>Lagerjournal.</summary>
    Journal = 1,

    /// <summary>Mietartikelbestellungen (R-L53, Gruppenart 3).</summary>
    RentOrders = 2,

    /// <summary>Verkaufsartikelbestellung (R-L53, Gruppenart 1).</summary>
    SalesOrders = 3,

    /// <summary>Artikel Kontoblatt (R-L52).</summary>
    ItemAccount = 4,

    /// <summary>Artikel Lagerbestand (R-L50).</summary>
    ItemStock = 5,

    /// <summary>Lagerfach Etiketten (A-L14).</summary>
    BinLabels = 6,
}

/// <summary>
/// Filter der Listen (Entwurf «Lager» 8.4 «L6»; Felder der Dialoge des Originals). Welche Angaben eine
/// Liste braucht, prüft <see cref="BuildWarehouseListValidator"/>.
/// </summary>
/// <remarks>
/// Abweichung vom Entwurf: statt der Art der Bewegung die Artikelgruppe. Das Feld «Art» der Prozedur
/// ist im Dialog des Originals die Artikelgruppe (<c>dlgWarehouseJournal</c>).
/// </remarks>
/// <param name="From">Datum von (Journal, Kontoblatt, Bestelllisten).</param>
/// <param name="To">Datum bis.</param>
/// <param name="ValueDate">Stichtag des Lagerbestands; leer = heute (mit Summe des Journals).</param>
/// <param name="ItemGroupId">Artikelgruppe (Journal; mit Artikel ohne Wirkung wie im Original).</param>
/// <param name="ItemId">Artikel (Journal; im Kontoblatt Pflicht).</param>
/// <param name="CustomerId">Kunde (Journal).</param>
/// <param name="OrderNumber">Auftrags-Nr. (Journal; ohne Schein-Nr. alle Etappen des Auftrags).</param>
/// <param name="TaskNumber">Schein-Nr., die Etappe (Journal; nur mit Auftrags-Nr.).</param>
/// <param name="DepartmentId">Bereich (Journal, Bestelllisten); ohne Administratorrecht immer der eigene. Das Kontoblatt ist firmenweit.</param>
/// <param name="LocationId">Ort der Etiketten (er und alles darunter).</param>
public sealed record WarehouseListFilter(
    DateOnly? From = null,
    DateOnly? To = null,
    DateOnly? ValueDate = null,
    Guid? ItemGroupId = null,
    Guid? ItemId = null,
    Guid? CustomerId = null,
    int? OrderNumber = null,
    int? TaskNumber = null,
    Guid? DepartmentId = null,
    Guid? LocationId = null);

/// <summary>Das PDF einer Liste oder eines Buchungsbelegs.</summary>
/// <param name="Content">Die Bytes der PDF-Datei.</param>
/// <param name="FileName">Vorgeschlagener Dateiname, z. B. «Lagerjournal-2026-12-01_2026-12-08.pdf».</param>
/// <param name="PageCount">Anzahl Seiten.</param>
public sealed record WarehouseListPdf(byte[] Content, string FileName, int PageCount)
{
    /// <summary>Nur Grösse und Seitenzahl: Der Inhalt gehört in kein Protokoll.</summary>
    public override string ToString() => $"{nameof(WarehouseListPdf)} {{ Bytes = {Content?.Length ?? 0}, Seiten = {PageCount} }}";
}

/// <summary>
/// Erzeugt eine Liste als PDF (Entwurf «Lager» 8.4 «L6», Muster <c>BuildDispositionList</c>). Recht
/// <c>warehouse.stock.view</c>; liest nur.
/// </summary>
/// <param name="Kind">Die Liste.</param>
/// <param name="Filter">Die Angaben des Dialogs.</param>
public sealed record BuildWarehouseList(WarehouseListKind Kind, WarehouseListFilter Filter) : IQuery<WarehouseListPdf>;

/// <summary>
/// Buchungsbeleg eines Vorgangs als PDF (W-L09: auf Verlangen statt der Druckwarteschlange des
/// Originals). Recht <c>warehouse.stock.view</c>; die Orte müssen im Sichtbereich liegen (R-L05).
/// </summary>
/// <param name="BookingId">Der Vorgang.</param>
public sealed record BuildBookingReceipt(Guid BookingId) : IQuery<WarehouseListPdf>;

/// <summary>Was der Dialog «Drucken» vorbelegt und sperrt.</summary>
public sealed record GetWarehouseListOptions : IQuery<WarehouseListOptionsDto>;

/// <summary>Vorgaben des Dialogs «Drucken».</summary>
/// <param name="CanChooseDepartment">Der Benutzer wählt den Bereich (Administrator oder ohne eigenen Bereich).</param>
/// <param name="DepartmentId">Vorbelegung: der eigene Bereich; leer ohne.</param>
/// <param name="DemandAvailable">Die zwei Bestelllisten sind angeschlossen (P-L5).</param>
/// <param name="MaxRangeDays">Längster Zeitraum einer Liste in Tagen (beide eingeschlossen).</param>
/// <param name="MaxLabels">Höchstens so viele Etiketten je Druck.</param>
public sealed record WarehouseListOptionsDto(
    bool CanChooseDepartment,
    Guid? DepartmentId,
    bool DemandAvailable,
    int MaxRangeDays,
    int MaxLabels);

/// <summary>Regelnamen und Grenzen der Listen (eigene, damit der Lagerkern unverändert bleibt).</summary>
public static class WarehouseListRules
{
    /// <summary>Das PDF lässt sich nicht erstellen.</summary>
    public const string NotPrintable = "warehouse.list.not_printable";

    /// <summary>Ohne Administratorrecht druckt man nur Listen des eigenen Bereichs (R-L05).</summary>
    public const string DepartmentNotAllowed = "warehouse.list.department_not_allowed";

    /// <summary>Die Liste braucht einen Bereich, der Benutzer hat keinen.</summary>
    public const string DepartmentRequired = "warehouse.list.department_required";

    /// <summary>Auftrag und Schein gibt es nicht (das Original druckte dann alles).</summary>
    public const string TaskNotFound = "warehouse.list.task_not_found";

    /// <summary>Zu viele Etiketten.</summary>
    public const string TooManyLabels = "warehouse.list.too_many_labels";

    /// <summary>Höchstens so viele Etiketten je Druck (zwei Bausteine je Etikett, Grenze 2'000 je Dokument).</summary>
    public const int MaxLabels = 900;

    /// <summary>
    /// Mit Artikelgruppe ohne Artikel liest das Journal bis zu so viel mal <c>MaxListRows</c> Bewegungen
    /// und filtert danach über den Artikelstamm.
    /// </summary>
    public const int GroupScanFactor = 4;

    /// <summary>Sprache der Artikelbezeichnungen.</summary>
    public const string Language = "de";
}
