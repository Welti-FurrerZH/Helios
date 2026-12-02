namespace Helios.Modules.Order.Application.Papers.MaterialSlips;

/// <summary>
/// Einstellungen der Firma zum Materialschein (Entwurf Materialschein MS-03, MS-12; Abschnitt
/// <see cref="SectionName"/>). Ersetzt die festen Bereichsschlüssel und festen Texte des Originals.
/// Ohne Abschnitt gilt <see cref="Original"/>; das Lesen im Host baut das Paket der Listen (M2/PL).
/// </summary>
/// <param name="OrderedQuantityDepartmentNumbers">
/// Bereiche des Auftrags (Nummer, z. B. 305), deren Lieferschein die bestellte statt der gelieferten Menge
/// zeigt (MS-03; Original fest die Schlüssel 11 und 14 = 305 und 307, «for Bern always ordered qty»).
/// </param>
/// <param name="FormNumber">Formularnummer unten im Kopf (MS-12, Original «FM-062»); leer = keine.</param>
/// <param name="FormEdition">Ausgabestand unter der Formularnummer (Original «00/17.01.2012»); leer = keiner.</param>
/// <param name="CompanyName">Firmenname über der mittleren Unterschrift; leer = die mittlere Spalte bleibt ohne Beschriftung.</param>
public sealed record MaterialSlipSettings(
    IReadOnlyList<int> OrderedQuantityDepartmentNumbers,
    string FormNumber,
    string FormEdition,
    string CompanyName)
{
    /// <summary>Abschnitt der Konfiguration.</summary>
    public const string SectionName = "Helios:Order:Papers";

    /// <summary>Die Werte des Originals: Bereiche 305 und 307, «FM-062», «00/17.01.2012», ohne Firmenname.</summary>
    public static MaterialSlipSettings Original { get; } = new([305, 307], "FM-062", "00/17.01.2012", string.Empty);

    /// <summary>MS-03: Zeigt der Lieferschein eines Auftrags dieses Bereichs die bestellte Menge?</summary>
    /// <param name="departmentNumber">Nummer des Bereichs des Auftrags, z. B. 305.</param>
    public bool ShowsOrderedQuantity(int departmentNumber) =>
        OrderedQuantityDepartmentNumbers is { } numbers && numbers.Contains(departmentNumber);
}
