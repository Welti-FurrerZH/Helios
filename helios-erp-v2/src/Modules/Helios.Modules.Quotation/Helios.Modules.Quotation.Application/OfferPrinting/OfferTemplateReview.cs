using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>
/// Prüft die Texte einer Druckvorlage auf Angaben, die das PDF schon selbst zeigt: die Anschrift
/// im Adressfeld und Datum, Offerte-Nr., Referenz, Sachbearbeiter, Telefon direkt und E-Mail in
/// den Infozeilen neben der Anschrift (Entwurf «Offerte» 5.7, Tabelle «Aufbau des PrintDocument»).
/// </summary>
/// <remarks>
/// Die drei übernommenen Druckvorlagen tragen beides im Kopf des Haupttexts, weil die Word- und
/// List-&amp;-Label-Vorlagen des Originals Anschrift und Infoblock aus dem Text bezogen
/// (<c>FW:315</c>, <c>:277-281</c>, <c>:698</c>, <c>:806</c>, <c>:814</c>). Im Nachbau erscheinen sie
/// dann doppelt. Die Prüfung ändert nichts; sie liefert Hinweise für Vorschau und Maske
/// «Druckvorlage».
/// </remarks>
public static class OfferTemplateReview
{
    /// <summary>Die Marke des Adressblocks der Kundenadresse.</summary>
    public const string AddressMarker = "Adresse";

    /// <summary>Wertmarken, deren Werte die Infozeilen neben der Anschrift schon zeigen, in deren Reihenfolge.</summary>
    public static IReadOnlyList<string> InfoLineMarkers { get; } =
        ["OffertDatum", "OffertNummer", "ReferenzNr", "Sachbearbeiter", "TelDirekt", "EMail"];

    /// <summary>
    /// Die Marken der Infozeilen im Kopf des Haupttexts: in den Absätzen vor der ersten Text- oder
    /// Blockmarke, die allein in ihrem Absatz steht (dort beginnt der Brieftext). Ohne solche Marke
    /// gilt der ganze Haupttext als Kopf. Je Marke ein Eintrag in der Reihenfolge der Infozeilen.
    /// </summary>
    /// <param name="body">Haupttext der Druckvorlage (formatierter Text).</param>
    public static IReadOnlyList<string> InfoMarkersInHead(string? body)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in OfferPrintComposer.TopLevelParts(RichText.Sanitize(body)))
        {
            if (OfferPrintComposer.SoleMarker(part) is not null)
            {
                break;
            }

            found.UnionWith(RichTextPlaceholders.Find(part));
        }

        return InfoLineMarkers.Where(found.Contains).ToList();
    }

    /// <summary>
    /// Die Hinweise zu einer Druckvorlage. Leer, wenn nichts doppelt erscheint.
    /// </summary>
    /// <param name="body">Haupttext.</param>
    /// <param name="closing">Grussformel.</param>
    /// <param name="hasAddressBlock">Das PDF zeigt die Anschrift im Adressfeld (die Offerte hat eine Kundenadresse).</param>
    public static IReadOnlyList<string> Warnings(string? body, string? closing, bool hasAddressBlock)
    {
        var warnings = new List<string>();
        if (hasAddressBlock
            && (RichTextPlaceholders.Find(body).Contains(AddressMarker, StringComparer.Ordinal)
                || RichTextPlaceholders.Find(closing).Contains(AddressMarker, StringComparer.Ordinal)))
        {
            warnings.Add(
                "Die Druckvorlage enthält [[Adresse]]; die Anschrift steht bereits im Adressfeld der ersten Seite. "
                + "Die Marke kann aus der Vorlage entfernt werden.");
        }

        var info = InfoMarkersInHead(body);
        if (info.Count > 0)
        {
            var markers = Join(info.Select(name => "[[" + name + "]]").ToList());
            warnings.Add(
                $"Der Haupttext der Druckvorlage enthält vor dem Brieftext {markers}; diese Angaben stehen bereits in den "
                + "Infozeilen neben der Anschrift. Die Zeilen können in der Maske «Druckvorlage» entfernt werden.");
        }

        return warnings;
    }

    /// <summary>«a», «a und b», «a, b und c».</summary>
    private static string Join(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Join("", items) : string.Join(", ", items.Take(items.Count - 1)) + " und " + items[^1];
}
