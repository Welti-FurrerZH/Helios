namespace Helios.Modules.Finance.Application.Banks;

/// <summary>
/// Berechtigungen der Maske «Bank» (Altsystem: Context <c>Bank</c>). Sie werden in jedem
/// Handler auf dem Server geprüft.
/// </summary>
public static class BankPermissions
{
    /// <summary>Präfix, unter dem das Menü die Maske schützt (<c>MenuCatalog</c>).</summary>
    public const string Prefix = "finance.banks";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
