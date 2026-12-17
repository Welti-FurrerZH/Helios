namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

/// <summary>
/// Grenzen der Handbuchung der Kundenartikel und ihrer Abfragen (Entwurf «WMS-Kern» 8.9, Nachbesserung 08.12.2026;
/// A-WK-21). Geprüft in den Validatoren; ein Verstoss antwortet mit 400 wie bei der Inventur.
/// </summary>
public static class WmsDeskLimits
{
    /// <summary>Höchstens so viele Zeilen je Seite (Artikel, Etappen).</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchstens so viele Zeilen je Abruf (Quellen, Ziele).</summary>
    public const int MaxTake = 200;

    /// <summary>Höchstens so viele Seriennummern je Buchung und je Vorprüfung (WR-90).</summary>
    public const int MaxSerials = 2_000;

    /// <summary>Höchstens so viele offene Kundenartikel-Zeilen der Richtung hat eine Etappe «aus Auftrag» (WR-93).</summary>
    public const int MaxTaskLines = 200;

    /// <summary>Höchstens so viele Zeilen je Buchung (wie <c>BookingLimits.MaxLines</c> von LB).</summary>
    public const int MaxLines = 200;

    /// <summary>Höchstens so viele Zeichen hat eine Seriennummer (WR-20).</summary>
    public const int MaxSerialLength = 200;

    /// <summary>Höchstens so viele Zeichen hat die Beschreibung einer Zeile (WR-92).</summary>
    public const int MaxDescriptionLength = 1_000;

    /// <summary>Höchstens so viele Zeichen hat ein Suchtext.</summary>
    public const int MaxSearchLength = 100;

    /// <summary>Höchstens so viele Lagerkunden in der Auswahl.</summary>
    public const int MaxClients = 1_000;

    /// <summary>Höchstens so viele Gruppen in der Auswahl «Artikelgruppe» (wie die Stammdaten, <c>WmsItemLimits.MaxMasterDataRows</c>).</summary>
    public const int MaxGroups = 2_000;

    /// <summary>Höchstens so viele Etappen mit offenen Zeilen liest die Etappenliste je Lagerkunde und Richtung.</summary>
    public const int MaxOpenTasks = 2_000;

    /// <summary>Höchste Seitennummer (Schutz vor unsinnigen Sprüngen).</summary>
    public const int MaxPage = 100_000;

    /// <summary>Sprache der Bezeichnungen in Auswahllisten und Meldungen.</summary>
    public const string Language = "de";
}
