namespace Helios.Modules.Quotation.Application.Offers;

/// <summary>
/// Berechtigungen der Maske «Offerte» (Altsystem: Context <c>Quotation</c>). Sie werden in jedem
/// Handler auf dem Server geprüft; die Pakete 2 bis 7 der Offerte prüfen dieselben.
/// </summary>
public static class OfferPermissions
{
    /// <summary>Präfix, unter dem das Menü die Maske schützt (<c>MenuCatalog</c>: <c>["Quotation"] = "quotation.offers"</c>).</summary>
    public const string Prefix = "quotation.offers";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";

    /// <summary>
    /// Recht «Administrator» der Systemverwaltung: Nur ein Administrator wählt den Bereich einer
    /// Offerte frei und sucht über alle Bereiche (Quotation.resolved.xml:279-280, :862).
    /// </summary>
    public const string Administrator = "system.administrator";
}
