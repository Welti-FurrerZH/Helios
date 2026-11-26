namespace Helios.Modules.Finance.Application;

/// <summary>Markertyp, über den der Host die Handler und Validatoren dieses Moduls findet.</summary>
public sealed class AssemblyMarker
{
    private AssemblyMarker()
    {
    }
}

/// <summary>
/// Berechtigungen des Moduls Finanzen. Sie werden in den Handlern auf dem Server
/// geprüft (im Altsystem setzte nur der Client die Zugriffsliste durch).
/// </summary>
public static class FinancePermissions
{
    /// <summary>Maske «Währung» (Altsystem: Context <c>Currency</c>).</summary>
    public static class Currencies
    {
        public const string View = "finance.currencies.view";
        public const string Edit = "finance.currencies.edit";
        public const string Delete = "finance.currencies.delete";
    }
}
