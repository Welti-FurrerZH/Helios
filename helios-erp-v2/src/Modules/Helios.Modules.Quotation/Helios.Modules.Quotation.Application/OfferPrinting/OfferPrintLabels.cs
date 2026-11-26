using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>
/// Beschriftungen des Drucks in den vier Sprachen des Dokuments (Entwurf «Offerte» 8.4). Das
/// Original kennt nur Deutsch und sonst Englisch (<c>FW:2556</c>, <c>:2866-2872</c>; F-18).
/// Die deutschen und englischen Texte folgen dem Original (<c>FW:2553-2635</c>, <c>:2866-2907</c>,
/// <c>:6646-6650</c>, <c>:6964-6970</c>).
/// </summary>
public sealed record OfferPrintLabels
{
    public required string Language { get; init; }

    /// <summary>Titel des Dokuments; <c>{0}</c> = Offertnummer.</summary>
    public required string DocumentTitle { get; init; }

    /// <summary>Titel des Vertrags (zweites PDF); <c>{0}</c> = Offertnummer.</summary>
    public required string ContractTitle { get; init; }

    /// <summary>Anhang an den Dateinamen des Vertrags: «Muster Hans 3002026-1878-Vertrag.pdf» (Original «-Vertrag», <c>LLQ:131</c>).</summary>
    public required string ContractFileSuffix { get; init; }

    public required string Date { get; init; }

    public required string Number { get; init; }

    public required string Reference { get; init; }

    public required string Clerk { get; init; }

    public required string DirectPhone { get; init; }

    public required string Email { get; init; }

    public required string Service { get; init; }

    public required string Sales { get; init; }

    public required string Rent { get; init; }

    public required string WarehouseRent { get; init; }

    public required string Fee { get; init; }

    public required string FlatNational { get; init; }

    public required string FlatInternational { get; init; }

    public required string Other { get; init; }

    /// <summary>Vor den Stunden einer Dienstleistung: «ca. 3.5 Std.».</summary>
    public required string Approximately { get; init; }

    /// <summary>Spalte «Stunden/Periode» der Pauschalen.</summary>
    public required string FlatPrice { get; init; }

    /// <summary>Spalte zwischen Einheit und Preis: «à».</summary>
    public required string At { get; init; }

    public required string Subtotal { get; init; }

    /// <summary>Rabattzeile; <c>{0}</c> = Satz in Prozent.</summary>
    public required string DiscountPercent { get; init; }

    /// <summary>Rabattzeile, wenn die Zeilen verschiedene Sätze tragen.</summary>
    public required string Discount { get; init; }

    public required string EstimatedTotal { get; init; }

    public required string CostSummary { get; init; }

    public required string FlatTotal { get; init; }

    public required string TotalExclVat { get; init; }

    /// <summary>MwSt.-Zeile; <c>{0}</c> = Code (mit Leerzeichen davor) oder leer, <c>{1}</c> = Satz.</summary>
    public required string Vat { get; init; }

    public required string TotalInclVat { get; init; }

    private static readonly OfferPrintLabels _german = new()
    {
        Language = "de",
        DocumentTitle = "Offerte {0}",
        ContractTitle = "Vertrag zur Offerte {0}",
        ContractFileSuffix = "Vertrag",
        Date = "Datum",
        Number = "Offerte-Nr.",
        Reference = "Referenz",
        Clerk = "Sachbearbeiter",
        DirectPhone = "Telefon direkt",
        Email = "E-Mail",
        Service = "Dienstleistungen",
        Sales = "Packmaterial (Verkauf)",
        Rent = "Packmaterial (Miete)",
        WarehouseRent = "Lagergebühren",
        Fee = "Zusatzkosten",
        FlatNational = "Pauschalen (National)",
        FlatInternational = "Pauschalen (International)",
        Other = "Übrige",
        Approximately = "ca.",
        FlatPrice = "pauschal",
        At = "à",
        Subtotal = "Zwischentotal",
        DiscountPercent = "{0} % Rabatt",
        Discount = "Rabatt",
        EstimatedTotal = "Total Richtpreis",
        CostSummary = "Kostenzusammenstellung",
        FlatTotal = "Pauschalbetrag",
        TotalExclVat = "Total exkl. MwSt.",
        Vat = "Mehrwertsteuer{0} {1} %",
        TotalInclVat = "Total inkl. MwSt.",
    };

    private static readonly OfferPrintLabels _french = new()
    {
        Language = "fr",
        DocumentTitle = "Offre {0}",
        ContractTitle = "Contrat relatif à l'offre {0}",
        ContractFileSuffix = "Contrat",
        Date = "Date",
        Number = "Offre n°",
        Reference = "Référence",
        Clerk = "Interlocuteur",
        DirectPhone = "Téléphone direct",
        Email = "E-mail",
        Service = "Prestations",
        Sales = "Matériel d'emballage (vente)",
        Rent = "Matériel d'emballage (location)",
        WarehouseRent = "Frais d'entreposage",
        Fee = "Frais supplémentaires",
        FlatNational = "Forfaits (national)",
        FlatInternational = "Forfaits (international)",
        Other = "Autres",
        Approximately = "env.",
        FlatPrice = "forfaitaire",
        At = "à",
        Subtotal = "Sous-total",
        DiscountPercent = "{0} % de rabais",
        Discount = "Rabais",
        EstimatedTotal = "Total prix indicatif",
        CostSummary = "Récapitulatif des coûts",
        FlatTotal = "Montant forfaitaire",
        TotalExclVat = "Total hors TVA",
        Vat = "TVA{0} {1} %",
        TotalInclVat = "Total TVA comprise",
    };

    private static readonly OfferPrintLabels _italian = new()
    {
        Language = "it",
        DocumentTitle = "Offerta {0}",
        ContractTitle = "Contratto relativo all'offerta {0}",
        ContractFileSuffix = "Contratto",
        Date = "Data",
        Number = "Offerta n.",
        Reference = "Riferimento",
        Clerk = "Referente",
        DirectPhone = "Telefono diretto",
        Email = "E-mail",
        Service = "Prestazioni",
        Sales = "Materiale d'imballaggio (vendita)",
        Rent = "Materiale d'imballaggio (noleggio)",
        WarehouseRent = "Spese di deposito",
        Fee = "Costi supplementari",
        FlatNational = "Forfait (nazionale)",
        FlatInternational = "Forfait (internazionale)",
        Other = "Altro",
        Approximately = "ca.",
        FlatPrice = "forfettario",
        At = "a",
        Subtotal = "Subtotale",
        DiscountPercent = "{0} % di sconto",
        Discount = "Sconto",
        EstimatedTotal = "Totale prezzo indicativo",
        CostSummary = "Riepilogo dei costi",
        FlatTotal = "Importo forfettario",
        TotalExclVat = "Totale IVA esclusa",
        Vat = "IVA{0} {1} %",
        TotalInclVat = "Totale IVA inclusa",
    };

    private static readonly OfferPrintLabels _english = new()
    {
        Language = "en",
        DocumentTitle = "Quotation {0}",
        ContractTitle = "Contract for quotation {0}",
        ContractFileSuffix = "Contract",
        Date = "Date",
        Number = "Quotation no.",
        Reference = "Reference",
        Clerk = "Contact person",
        DirectPhone = "Direct phone",
        Email = "E-mail",
        Service = "Services",
        Sales = "Packing material (sale)",
        Rent = "Packing material (rental)",
        WarehouseRent = "Warehouse charges",
        Fee = "Additional cost",
        FlatNational = "Fixed prices (national)",
        FlatInternational = "Fixed prices (international)",
        Other = "Other",
        Approximately = "approx.",
        FlatPrice = "all-inclusive",
        At = "at",
        Subtotal = "Subtotal",
        DiscountPercent = "{0} % discount",
        Discount = "Discount",
        EstimatedTotal = "Estimated charges",
        CostSummary = "Summary of costs",
        FlatTotal = "Fixed price",
        TotalExclVat = "Total excl. VAT",
        Vat = "VAT{0} {1} %",
        TotalInclVat = "Total incl. VAT",
    };

    /// <summary>Die Beschriftungen einer Sprache; eine unbekannte Sprache erhält die deutschen.</summary>
    public static OfferPrintLabels For(string? language) => OfferPrintFormat.Language(language) switch
    {
        "fr" => _french,
        "it" => _italian,
        "en" => _english,
        _ => _german,
    };

    /// <summary>Name einer Art in Tabellen und in der Kostenzusammenstellung.</summary>
    public string KindTitle(PriceLineKind kind) => kind switch
    {
        PriceLineKind.Service => Service,
        PriceLineKind.Sales => Sales,
        PriceLineKind.Rent => Rent,
        PriceLineKind.WarehouseRent => WarehouseRent,
        PriceLineKind.Fee => Fee,
        PriceLineKind.FlatNational => FlatNational,
        PriceLineKind.FlatInternational => FlatInternational,
        _ => Other,
    };
}
