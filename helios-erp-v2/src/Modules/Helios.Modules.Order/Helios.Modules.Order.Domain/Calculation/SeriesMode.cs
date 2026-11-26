namespace Helios.Modules.Order.Domain.Calculation;

/// <summary>
/// Art der Serienkopie einer Etappe (Dialog «Bestellung kopieren», Schalter «Wöchentlich / Monatlich»,
/// <c>Order.resolved.xml:1474-1538</c>). Siehe <see cref="SeriesDates"/>.
/// </summary>
public enum SeriesMode
{
    /// <summary>«Alle n Wochen am» gewählten Wochentag (R-44).</summary>
    Weekly = 0,

    /// <summary>«Jeden n-ten» gewählten Wochentag «im Monat» (R-45).</summary>
    Monthly = 1,
}
