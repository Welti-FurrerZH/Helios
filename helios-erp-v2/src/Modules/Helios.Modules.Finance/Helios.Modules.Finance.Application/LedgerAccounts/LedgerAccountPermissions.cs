namespace Helios.Modules.Finance.Application.LedgerAccounts;

/// <summary>
/// Berechtigungen der Maske «Buchungskonto» (Altsystem: Context <c>LedgerAccount</c>). Sie
/// werden in jedem Handler auf dem Server geprüft.
/// </summary>
public static class LedgerAccountPermissions
{
    /// <summary>Präfix, unter dem das Menü die Maske schützt (<c>MenuCatalog</c>, Schlüssel «LedgerAccount»).</summary>
    public const string Prefix = "finance.ledgeraccounts";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
