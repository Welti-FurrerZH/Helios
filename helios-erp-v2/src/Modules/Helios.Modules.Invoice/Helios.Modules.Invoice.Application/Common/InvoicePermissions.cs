namespace Helios.Modules.Invoice.Application.Common;

/// <summary>
/// Rechte der Masken «Rechnung» und «Serienfakturierung» (Entwurf 3.8); geprüft auf dem Server mit
/// <c>ICurrentUser.HasPermission</c>.
/// </summary>
public static class InvoicePermissions
{
    /// <summary>Maske «Rechnung» lesen, suchen, Vorschau.</summary>
    public const string View = "invoice.invoices.view";

    /// <summary>Entwurf speichern, abschliessen, Gutschrift anlegen, drucken, mailen, «Aufträge schliessen».</summary>
    public const string Edit = "invoice.invoices.edit";

    /// <summary>Entwurf löschen.</summary>
    public const string Delete = "invoice.invoices.delete";

    /// <summary>Maske «Serienfakturierung» lesen.</summary>
    public const string SeriesView = "invoice.series.view";

    /// <summary>Serienfakturierung vorschlagen, speichern, abschliessen.</summary>
    public const string SeriesEdit = "invoice.series.edit";

    /// <summary>
    /// Administrator: Bereich in Suche und «Neu» frei wählen, Übergabe erneut anstossen, Abgleich
    /// (Entwurf 3.8).
    /// </summary>
    public const string Administrator = "system.administrator";
}
