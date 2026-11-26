namespace Helios.Modules.Quotation.Application.CalculationTemplates;

/// <summary>
/// Berechtigungen der Maske «Kalkulationsschema» (Altsystem: Context <c>CalculationTemplate</c>).
/// Sie werden in jedem Handler auf dem Server geprüft.
/// </summary>
public static class CalculationTemplatePermissions
{
    /// <summary>Präfix, unter dem das Menü die Maske schützt (<c>MenuCatalog</c>).</summary>
    public const string Prefix = "quotation.calculationtemplates";

    public const string View = Prefix + ".view";
    public const string Edit = Prefix + ".edit";
    public const string Delete = Prefix + ".delete";
}
