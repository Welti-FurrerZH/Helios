namespace Helios.Modules.Quotation.Application.Contracts;

/// <summary>
/// Berechtigungen der Maske «Vertrag» (Altsystem: Context <c>Contract</c>). Sie werden in jedem
/// Handler auf dem Server geprüft.
/// </summary>
public static class ContractPermissions
{
    /// <summary>Präfix, unter dem das Menü die Maske schützt (<c>MenuCatalog</c>).</summary>
    public const string Prefix = "quotation.contracts";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
