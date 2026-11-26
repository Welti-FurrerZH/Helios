using Helios.Modules.Invoice.Domain.Calculation;

namespace Helios.Modules.Invoice.Application.Common;

/// <summary>
/// Einstellungen der Rechnung (Abschnitt <c>Helios:Invoice</c>; Entwurf 8.6). Der Host liest sie
/// einmal und trägt sie als Singleton ein; ohne Abschnitt gelten die Vorgaben. Sie ersetzen die im
/// Original fest eingebauten Werte (F-13, F-14).
/// </summary>
/// <remarks>
/// Die Sammlungen sind Felder und Wörterbücher mit einfachen Schlüsseln, damit der Host den
/// Abschnitt unverändert binden kann (<c>configuration.GetSection(SectionName).Get&lt;InvoiceSettings&gt;()</c>).
/// </remarks>
public sealed record InvoiceSettings
{
    /// <summary>Konfigurationsabschnitt.</summary>
    public const string SectionName = "Helios:Invoice";

    /// <summary>Die Vorgaben.</summary>
    public static InvoiceSettings Default { get; } = new();

    /// <summary>
    /// R-11: Untergrenze des Status fakturierbarer Verkaufspositionen. Vorgabe 21. Solange das Lager
    /// nicht gebaut ist, erreicht keine Position Status 21: dann 15 setzen.
    /// </summary>
    public int SalesBillableFromStatus { get; init; } = InvoiceBillingOptions.DefaultGoodsFromStatus;

    /// <summary>R-11: Untergrenze des Status fakturierbarer Mietpositionen (ohne Lagermiete). Vorgabe 21; bis zum Lager 15.</summary>
    public int RentBillableFromStatus { get; init; } = InvoiceBillingOptions.DefaultGoodsFromStatus;

    /// <summary>R-21: Verkauf wird mit der gelieferten Menge vorgeschlagen. Vorgabe ja; bis zum Lager nein (sonst Menge 0).</summary>
    public bool SalesUseDeliveredQuantity { get; init; } = true;

    /// <summary>R-50: Kontonummern der Akontokonten. Vorgabe leer; bei der Inbetriebnahme die Konten aus F-13.</summary>
    public string[] AdvanceAccountNumbers { get; init; } = [];

    /// <summary>R-44: MwSt.-Code für interne Kunden. Vorgabe leer (dann geschieht nichts).</summary>
    public Guid? InternalVatCodeId { get; init; }

    /// <summary>R-76: Zahlungskondition einer Gutschrift aus einer Rechnung. Vorgabe 8 «Zahlbar sofort».</summary>
    public int CreditNotePaymentTermNumber { get; init; } = 8;

    /// <summary>R-04: feste Zahlungskondition je Bereichsnummer. Vorgabe leer (bis Reg. C-041 beantwortet ist).</summary>
    public Dictionary<int, int> PaymentTermByDepartmentNumber { get; init; } = [];

    /// <summary>R-09: Artikelnummern der Standardpositionen je Bereichsnummer. Vorgabe leer.</summary>
    public Dictionary<int, string[]> DefaultItemNumbersByDepartmentNumber { get; init; } = [];

    /// <summary>5.9: Versandarten (Typgruppe 1217), die «Mail» bedeuten. Vorgabe leer: nichts wird automatisch gemailt.</summary>
    public int[] MailDeliveryTypeNumbers { get; init; } = [];

    /// <summary>4.13: erste Kontonummer der Erfolgsrechnung; darunter (Bilanzkonto) sind Projekt und Kostenstelle 0. Vorgabe 3000.</summary>
    public int ProfitAccountFrom { get; init; } = 3000;

    /// <summary>4.13: Beim Abschliessen entsteht ein Übergabesatz an die Buchhaltung. Vorgabe ja.</summary>
    public bool LedgerExportEnabled { get; init; } = true;

    /// <summary>Die Einstellungen der Regel «fakturierbar» und der Menge für <see cref="InvoiceBillingRules"/>.</summary>
    public InvoiceBillingOptions BillingOptions =>
        new(SalesBillableFromStatus, RentBillableFromStatus, SalesUseDeliveredQuantity);

    /// <summary>R-50: Die Kontonummer ist ein Akontokonto (Vergleich ohne Rand).</summary>
    public bool IsAdvanceAccount(string? accountNumber)
    {
        var wanted = (accountNumber ?? string.Empty).Trim();
        return wanted.Length > 0
            && AdvanceAccountNumbers.Any(number => string.Equals((number ?? string.Empty).Trim(), wanted, StringComparison.Ordinal));
    }

    /// <summary>R-04: feste Zahlungskondition des Bereichs; leer, wenn keine eingestellt ist.</summary>
    public int? PaymentTermFor(int departmentNumber) =>
        PaymentTermByDepartmentNumber.TryGetValue(departmentNumber, out var term) && term > 0 ? term : null;

    /// <summary>R-09: Artikelnummern der Standardpositionen des Bereichs.</summary>
    public IReadOnlyList<string> DefaultItemNumbersFor(int departmentNumber) =>
        DefaultItemNumbersByDepartmentNumber.TryGetValue(departmentNumber, out var numbers) && numbers is not null
            ? numbers
            : [];

    /// <summary>5.9: Die Versandart bedeutet «Mail».</summary>
    public bool IsMailDeliveryType(int deliveryTypeNumber) => MailDeliveryTypeNumbers.Contains(deliveryTypeNumber);
}

/// <summary>Einstellungen des Mailversands der Rechnung (Abschnitt <c>Helios:Invoice:Mail</c>; Entwurf 8.6, Reg. C-042).</summary>
/// <param name="SendAsClerk">Absender ist der Sachbearbeiter (statt Vorgabe-Absender mit Antwort an ihn).</param>
public sealed record InvoiceMailSettings(bool SendAsClerk = false)
{
    /// <summary>Konfigurationsabschnitt.</summary>
    public const string SectionName = "Helios:Invoice:Mail";

    /// <summary>Vorgabe: gemeinsamer Absender, Antwort an den Sachbearbeiter.</summary>
    public static InvoiceMailSettings Default { get; } = new();
}
