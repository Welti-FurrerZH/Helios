namespace Helios.Modules.Address.Application.FilterTerms;

/// <summary>
/// Berechtigungen der Maske «Adressen Filterbegriffe» (Altsystem: Context <c>TextFilter</c>).
/// Sie werden in den Handlern auf dem Server geprüft.
/// </summary>
public static class FilterTermPermissions
{
    /// <summary>Präfix für den Eintrag der Maske im Menükatalog.</summary>
    public const string Prefix = "address.filterterms";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
