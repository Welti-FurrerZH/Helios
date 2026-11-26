using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Ledger;

/// <summary>Erfundene Rechnungen für die Tests der Bereitstellung für die Buchhaltung. Alle Namen und Nummern sind frei erfunden.</summary>
internal static class LedgerTestData
{
    public static readonly Guid DepartmentId = Guid.Parse("0193b000-0000-7000-8000-000000000001");
    public static readonly Guid ClerkId = Guid.Parse("0193b000-0000-7000-8000-000000000002");
    public static readonly Guid CustomerId = Guid.Parse("0193b000-0000-7000-8000-000000000003");
    public static readonly Guid DossierId = Guid.Parse("0193b000-0000-7000-8000-000000000004");
    public static readonly Guid CurrencyId = Guid.Parse("0193b000-0000-7000-8000-000000000007");
    public static readonly Guid VatCodeId = Guid.Parse("0193b000-0000-7000-8000-000000000008");
    public static readonly Guid BankId = Guid.Parse("0193b000-0000-7000-8000-000000000009");
    public static readonly Guid ItemId = Guid.Parse("0193b000-0000-7000-8000-00000000000a");
    public static readonly Guid FinalizerId = Guid.Parse("0193b000-0000-7000-8000-00000000000b");
    public static readonly Guid OrderPositionId = Guid.Parse("0193b000-0000-7000-8000-00000000000c");
    public static readonly Guid OrderId = Guid.Parse("0193b000-0000-7000-8000-00000000000d");

    /// <summary>Gültige QR-Referenz aus dem Testfall TR-07 des Entwurfs.</summary>
    public const string QrReference = "123456000125696500200000017";

    public const long Number = 1_256_965;

    public static readonly DateOnly InvoiceDate = new(2026, 11, 20);

    public static readonly DateTimeOffset FinalizedAt = new(2026, 11, 20, 9, 30, 0, TimeSpan.Zero);

    public static InvoiceHeaderData Header(
        InvoiceKind kind = InvoiceKind.Invoice,
        decimal exchangeRate = 1m,
        DateOnly? valueDate = null,
        DateOnly? periodEndDate = null) => new()
    {
        Kind = kind,
        DossierId = DossierId,
        DepartmentId = DepartmentId,
        ResponsibleUserId = ClerkId,
        CustomerId = CustomerId,
        Language = "de",
        InvoiceDate = InvoiceDate,
        ValueDate = valueDate,
        PeriodEndDate = periodEndDate ?? InvoiceDate,
        PaymentTermNumber = 3,
        CurrencyId = CurrencyId,
        ExchangeRate = exchangeRate,
        VatCodeId = VatCodeId,
        BankId = BankId,
        PaymentSlipKind = kind == InvoiceKind.Invoice ? PaymentSlipKind.Qr : PaymentSlipKind.None,
    };

    public static InvoiceLineData Line(
        int sequence,
        PriceLineKind kind,
        decimal quantity,
        decimal factor,
        decimal price,
        string account,
        decimal discountPercent = 0m,
        decimal? priceForeign = null,
        bool fromOrder = true,
        DateOnly? serviceDate = null,
        string name = "Umzugsleistung",
        Guid? orderId = null) => new()
        {
            Id = InvoiceLineId.New(),
            Sequence = sequence,
            Origin = fromOrder ? InvoiceLineOrigin.OrderPosition : InvoiceLineOrigin.Manual,
            OrderId = orderId,
            OrderPositionId = fromOrder ? OrderPositionId : null,
            ItemId = ItemId,
            ItemNumber = "A-100",
            ItemName = name,
            UnitNumber = 1,
            IsDiscountAllowed = true,
            Kind = kind,
            LedgerAccountNumber = account,
            Quantity = quantity,
            Factor = factor,
            UnitPrice = price,
            UnitPriceForeign = priceForeign ?? price,
            DiscountPercent = discountPercent,
            VatCodeId = VatCodeId,
            VatRatePercent = 8.1m,
            VatKey = "V81",
            ServiceDate = serviceDate,
        };

    /// <summary>Die zwei Positionen des Testfalls TR-01: Gesamtbetrag 687.05, Rundung 0.02.</summary>
    public static IReadOnlyList<InvoiceLineData> Tr01Lines(string firstAccount = "3400", string secondAccount = "3200") =>
    [
        Line(10, PriceLineKind.Service, 2m, 3.5m, 95m, firstAccount, discountPercent: 10m, name: "Zügelmann, Stunden gemäss Rapport vom 18.11."),
        Line(20, PriceLineKind.Sales, 3m, 1m, 12.35m, secondAccount, name: "Umzugskarton"),
    ];

    public static InvoiceDebtorSnapshot Debtor(
        bool isBaseCurrency = true,
        long dossierNumber = 1_500_001,
        int departmentNumber = 150,
        int? branchNumber = 3,
        int accountProposal = 10,
        long? targetDossierNumber = null) => new()
        {
            CustomerNumber = 20_000_001,
            CustomerName = "Beispiel Handels GmbH",
            CustomerAddressNumber = 4711,
            InvoiceAddressNumber = 4712,
            InvoiceContactNumber = 3,
            AccountProposalNumber = accountProposal,
            DossierNumber = dossierNumber,
            TargetDossierNumber = targetDossierNumber,
            DepartmentNumber = departmentNumber,
            BranchNumber = branchNumber,
            CurrencyIsoCode = isBaseCurrency ? "CHF" : "EUR",
            IsBaseCurrency = isBaseCurrency,
            CreatorLedgerNumber = 12,
        };

    /// <summary>Ein gespeicherter Entwurf mit gerechneten Beträgen.</summary>
    public static (InvoiceDocument Invoice, InvoiceAmountsResult Amounts) Draft(
        IReadOnlyList<InvoiceLineData> lines,
        InvoiceKind kind = InvoiceKind.Invoice,
        decimal exchangeRate = 1m,
        DateOnly? valueDate = null,
        DateOnly? periodEndDate = null)
    {
        var header = Header(kind, exchangeRate, valueDate, periodEndDate);
        var invoice = InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), header);
        var amounts = InvoiceAmounts.Calculate(
            new InvoiceAmountsInput(0m, 0m, 0m, 0m, exchangeRate, true, 0m, 0m, [.. lines.Select(line => line.ToAmountsLine())]),
            new PricingOptions());
        invoice.ReplaceDraft(header, lines, [], amounts);
        return (invoice, amounts);
    }

    /// <summary>Eine im Nachbau abgeschlossene Rechnung oder Gutschrift.</summary>
    public static InvoiceDocument Final(
        IReadOnlyList<InvoiceLineData>? lines = null,
        InvoiceDebtorSnapshot? debtor = null,
        InvoiceKind kind = InvoiceKind.Invoice,
        decimal exchangeRate = 1m,
        DateOnly? valueDate = null,
        bool queueLedgerExport = true,
        DateOnly? periodEndDate = null)
    {
        var (invoice, amounts) = Draft(lines ?? Tr01Lines(), kind, exchangeRate, valueDate, periodEndDate);
        var isInvoice = kind == InvoiceKind.Invoice;
        invoice.Finalize(
            Number,
            InvoiceDate,
            isInvoice ? PaymentReferenceType.Qrr : PaymentReferenceType.None,
            isInvoice ? QrReference : string.Empty,
            debtor ?? Debtor(),
            new InvoicePaymentSnapshot { CurrencyIsoCode = "CHF" },
            amounts,
            FinalizerId,
            FinalizedAt,
            queueLedgerExport);
        return invoice;
    }

    /// <summary>Eine aus dem Altsystem übernommene definitive Rechnung.</summary>
    public static InvoiceDocument Legacy() => InvoiceDocument.ImportLegacy(new InvoiceLegacyData
    {
        Id = InvoiceDocumentId.New(),
        LegacyId = 815,
        Number = 1_200_001,
        Status = InvoiceStatus.Final,
        Header = Header(),
        GrossAmount = 100m,
    });
}
