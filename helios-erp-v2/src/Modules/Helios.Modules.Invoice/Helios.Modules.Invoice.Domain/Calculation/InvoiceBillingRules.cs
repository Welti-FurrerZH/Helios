using System.Globalization;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Domain.Calculation;

/// <summary>
/// Einstellungen der Regeln «fakturierbar» und «Menge» (Entwurf 4.3, R-11; 4.4, R-21; 8.6). Die
/// Anwendungsschicht bildet sie aus <c>InvoiceSettings</c>.
/// </summary>
/// <param name="SalesBillableFromStatus">Untergrenze des Status für Verkauf; Vorgabe 21.</param>
/// <param name="RentBillableFromStatus">Untergrenze des Status für Miete (ohne Lagermiete); Vorgabe 21.</param>
/// <param name="SalesUseDeliveredQuantity">Verkauf wird mit der gelieferten Menge vorgeschlagen; Vorgabe ja.</param>
public sealed record InvoiceBillingOptions(
    int SalesBillableFromStatus = InvoiceBillingOptions.DefaultGoodsFromStatus,
    int RentBillableFromStatus = InvoiceBillingOptions.DefaultGoodsFromStatus,
    bool SalesUseDeliveredQuantity = true)
{
    /// <summary>Untergrenze für Verkauf und Miete im Original: 21 («geliefert»).</summary>
    public const int DefaultGoodsFromStatus = 21;

    /// <summary>Die Vorgaben.</summary>
    public static InvoiceBillingOptions Default { get; } = new();
}

/// <summary>
/// Reine Regeln, welche Auftragspositionen fakturierbar sind und mit welcher Menge sie vorgeschlagen
/// werden (Entwurf 4.3, 4.4, 4.18).
/// </summary>
public static class InvoiceBillingRules
{
    /// <summary>Untergrenze des Status für alle Arten ausser Verkauf und Miete (auch für Lagermiete).</summary>
    public const int DefaultFromStatus = 15;

    /// <summary>Höchster Status einer fakturierbaren Position; ab 35 hängt sie an einer Rechnung.</summary>
    public const int BillableToStatus = 34;

    /// <summary>Status «als fakturiert markiert» (W-9, R-16).</summary>
    public const int ClosedWithoutInvoiceStatus = 99;

    /// <summary>
    /// R-11, R-16: Eine nicht gelöschte Auftragsposition ist fakturierbar, wenn ihr Status zwischen der
    /// Untergrenze ihrer Art und 34 liegt. Untergrenze: Verkauf und Miete nach den Einstellungen
    /// (Vorgabe 21), Lagermiete und alle übrigen Arten 15. Eine Regel für Liste und Vorschlag (F-15).
    /// </summary>
    /// <param name="kind">Art der Position.</param>
    /// <param name="status">Status der Auftragsposition.</param>
    /// <param name="options">Die Einstellungen.</param>
    public static bool IsBillable(PriceLineKind kind, int status, InvoiceBillingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return status >= FromStatus(kind, options) && status <= BillableToStatus;
    }

    /// <summary>Untergrenze des Status für die Art (R-11).</summary>
    public static int FromStatus(PriceLineKind kind, InvoiceBillingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return kind switch
        {
            PriceLineKind.Sales => options.SalesBillableFromStatus,
            PriceLineKind.Rent => options.RentBillableFromStatus,
            _ => DefaultFromStatus,
        };
    }

    /// <summary>
    /// R-21: vorgeschlagene Menge. Verkauf: die gelieferte Menge (mit ausgeschalteter Einstellung wie
    /// die übrigen Arten); übrige Arten: die gelieferte Menge, wenn sie nicht 0 ist, sonst die bestellte.
    /// </summary>
    /// <param name="kind">Art der Position.</param>
    /// <param name="quantity">Bestellte Menge.</param>
    /// <param name="delivered">Gelieferte Menge.</param>
    /// <param name="options">Die Einstellungen.</param>
    public static decimal Quantity(PriceLineKind kind, decimal quantity, decimal delivered, InvoiceBillingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (kind == PriceLineKind.Sales && options.SalesUseDeliveredQuantity)
        {
            return delivered;
        }

        return delivered != 0m ? delivered : quantity;
    }

    /// <summary>
    /// R-13: «Dokumentennr.» einer Etappe aus den Arten ihrer Positionen: «A» + Etappennummer für
    /// Dienstleistung, «M» + Etappennummer für Verkauf, Miete und Lagermiete, sonst nur die Nummer;
    /// jede Schreibweise einmal, in dieser Reihenfolge, durch Komma und Leerzeichen getrennt
    /// (<c>usp_INVOv2_GetInvoiceOrderListTemp.sql:119-122</c>, <c>:249-264</c>). Ohne Arten nur die Nummer.
    /// </summary>
    /// <param name="kinds">Arten der Positionen der Etappe.</param>
    /// <param name="taskNumber">Etappennummer.</param>
    public static string DocumentLabel(IEnumerable<PriceLineKind> kinds, int taskNumber)
    {
        ArgumentNullException.ThrowIfNull(kinds);

        var number = taskNumber.ToString(CultureInfo.InvariantCulture);
        var prefixes = kinds.Select(DocumentPrefix).Distinct().OrderBy(PrefixOrder).ToList();
        if (prefixes.Count == 0)
        {
            return number;
        }

        return string.Join(", ", prefixes.Select(prefix => prefix + number));
    }

    /// <summary>Kennbuchstabe der Art: «A» Dienstleistung, «M» Verkauf, Miete und Lagermiete, sonst leer.</summary>
    public static string DocumentPrefix(PriceLineKind kind) => kind switch
    {
        PriceLineKind.Service => "A",
        PriceLineKind.Sales or PriceLineKind.Rent or PriceLineKind.WarehouseRent => "M",
        _ => string.Empty,
    };

    private static int PrefixOrder(string prefix) => prefix switch
    {
        "A" => 0,
        "M" => 1,
        _ => 2,
    };
}
