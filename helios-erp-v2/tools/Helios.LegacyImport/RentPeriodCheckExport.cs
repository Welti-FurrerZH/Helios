namespace Helios.LegacyImport;

/// <summary>
/// Punkt 5 des Berichts (Perioden ohne Datum gesondert behandeln): Die Übernahme der Rechnungen setzt bei fehlendem
/// «von» oder «bis» ein Ersatzdatum (<c>InvoiceImport.BuildPeriod</c>); im neuen System ist das nicht mehr zu
/// erkennen. Der Prüflauf liest deshalb den Export <c>tblInvoiceItemPeriod.json</c> im Export-Ordner
/// (<c>--dir</c>, derselbe wie für «invoices») und merkt sich die Schlüssel der Perioden ohne Datum.
/// </summary>
internal static class RentPeriodCheckExport
{
    /// <summary>
    /// Schlüssel (<c>intInvoiceItemPeriodID</c>) der Perioden, denen im Altsystem «von» oder «bis» fehlt (auch der
    /// Leerwert 1900); <c>null</c>, wenn der Export im Ordner fehlt.
    /// </summary>
    public static async Task<HashSet<int>?> UndatedPeriodsAsync(string exportDirectory, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        var path = Path.Combine(exportDirectory, InvoiceImport.PeriodFile);
        if (!File.Exists(path))
        {
            return null;
        }

        var undated = new HashSet<int>();
        await using var rows = OfferJsonRows<LegacyInvoiceLinePeriodRow>.Open(path, LegacyInvoiceLinePeriodRow.Parse, cancellationToken);
        while (await rows.NextAsync() is { } row)
        {
            if (IsUndated(row.DateFrom, row.DateTo))
            {
                undated.Add(row.Id);
            }
        }

        return undated;
    }

    /// <summary>«von» oder «bis» fehlt (wie die Übernahme der Rechnungen es erkennt, <c>OrderLegacyValues.Date</c>).</summary>
    public static bool IsUndated(DateTime? dateFrom, DateTime? dateTo) =>
        OrderLegacyValues.Date(dateFrom) is null || OrderLegacyValues.Date(dateTo) is null;
}
