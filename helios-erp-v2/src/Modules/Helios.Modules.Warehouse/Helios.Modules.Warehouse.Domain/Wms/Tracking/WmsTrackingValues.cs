namespace Helios.Modules.Warehouse.Domain.Wms.Tracking;

/// <summary>
/// Richtung des Trackings (Altsystem <c>intMoveType</c>; WR-T53): Einlagerung = Positionen der Auftragsart «Einlagern»
/// (2), Auslagerung = Auftragsart «Auslagern» (1).
/// </summary>
public enum TrackingDirection
{
    /// <summary>Einlagerung (Abholung beim Kunden), Stufen 20 bis 29.</summary>
    Inbound = 1,

    /// <summary>Auslagerung (Auslieferung), Stufen 30 bis 39.</summary>
    Outbound = 2,
}

/// <summary>Herkunft eines Eintrags (neu; Entwurf «WMS-Tracking» 3.3).</summary>
public enum TrackingSource
{
    /// <summary>Grundstufe 20 bzw. 30 aus der Buchung auf Auftrag (WR-T68).</summary>
    Booking = 1,

    /// <summary>Erfassung am Gerät (Stufen 21 bis 29 bzw. 31 bis 39).</summary>
    Device = 2,

    /// <summary>Übernahme aus dem Altsystem.</summary>
    Import = 3,
}

/// <summary>Feste Schlüssel und Stufen des Trackings (Entwurf «WMS-Tracking» 3.4, WR-T51 bis WR-T53).</summary>
public static class WmsTrackingKeys
{
    /// <summary>Fester Schlüssel des Typs der Stufentexte in den Stammdaten (Typ 1675, Werte mit Nummer = Stufe).</summary>
    public const int StageTypeKey = 1675;

    /// <summary>Grundstufe der Einlagerung (nur durch die Buchung «Einlagern auf Auftrag», WR-T52).</summary>
    public const int InboundBase = 20;

    /// <summary>Erste Stufe der Einlagerung am Gerät (Berichtigung TF-02; die Einlagerung zählt abwärts).</summary>
    public const int InboundFirst = 29;

    /// <summary>Grundstufe der Auslagerung (nur durch die Buchung «Auslagern auf Auftrag», WR-T52).</summary>
    public const int OutboundBase = 30;

    /// <summary>Letzte Stufe der Auslagerung.</summary>
    public const int OutboundLast = 39;

    /// <summary>Auftragsart der Positionen einer Richtung (WR-T53): Einlagerung → 2, Auslagerung → 1.</summary>
    /// <param name="direction">Die Richtung.</param>
    /// <exception cref="ArgumentOutOfRangeException">Unbekannte Richtung.</exception>
    public static int ToOrderTyp(TrackingDirection direction) => direction switch
    {
        TrackingDirection.Inbound => 2,
        TrackingDirection.Outbound => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unbekannte Richtung des Trackings."),
    };

    /// <summary>Die Grundstufe einer Richtung (20 bzw. 30).</summary>
    /// <param name="direction">Die Richtung.</param>
    /// <exception cref="ArgumentOutOfRangeException">Unbekannte Richtung.</exception>
    public static int BaseStage(TrackingDirection direction) => direction switch
    {
        TrackingDirection.Inbound => InboundBase,
        TrackingDirection.Outbound => OutboundBase,
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "Unbekannte Richtung des Trackings."),
    };
}

/// <summary>Längen und Grenzen des Trackings (Entwurf «WMS-Tracking» 3.3).</summary>
public static class WmsTrackingLimits
{
    /// <summary>Länge des Namens der erfassenden Person.</summary>
    public const int RecordedByNameMaxLength = 200;

    /// <summary>Stellen der Menge (<c>decimal(18,2)</c>).</summary>
    public const int QuantityPrecision = 18;

    /// <summary>Nachkommastellen der Menge.</summary>
    public const int QuantityScale = 2;

    /// <summary>Grösste Menge, die in <c>decimal(18,2)</c> passt.</summary>
    public const decimal MaxQuantity = 9_999_999_999_999_999.99m;

    /// <summary>
    /// Höchstzahl der Einträge, die eine Abfrage je Etappe bzw. je Erfassung liest (Schutz vor unbegrenzten Abfragen;
    /// das ganze Altjournal hat 10'665 Zeilen).
    /// </summary>
    public const int MaxEntriesPerQuery = 10_000;
}
