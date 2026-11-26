using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Domain;

/// <summary>Erfundene Rechnungen für die Tests des Kerns (keine echten Kunden, Konten oder Nummern).</summary>
internal static class InvoiceTestData
{
    public static readonly Guid DossierId = Guid.Parse("d0000000-0000-0000-0000-000000000001");
    public static readonly Guid DepartmentId = Guid.Parse("d0000000-0000-0000-0000-000000000002");
    public static readonly Guid ClerkId = Guid.Parse("d0000000-0000-0000-0000-000000000003");
    public static readonly Guid CustomerId = Guid.Parse("d0000000-0000-0000-0000-000000000004");
    public static readonly Guid CurrencyId = Guid.Parse("d0000000-0000-0000-0000-000000000005");
    public static readonly Guid VatCodeId = Guid.Parse("d0000000-0000-0000-0000-000000000006");
    public static readonly Guid BankId = Guid.Parse("d0000000-0000-0000-0000-000000000007");
    public static readonly Guid ItemId = Guid.Parse("d0000000-0000-0000-0000-000000000008");
    public static readonly Guid AccountId = Guid.Parse("d0000000-0000-0000-0000-000000000009");

    public static readonly DateOnly Today = new(2026, 11, 26);
    public static readonly DateTimeOffset Now = new(2026, 11, 26, 9, 30, 0, TimeSpan.Zero);
    public static readonly PricingOptions Options = new();

    public const string ValidQrr = "123456000125696500200000017";

    /// <summary>Erfundene gewöhnliche IBAN in der Form der Schweiz (Instituts-Identifikation ausserhalb des QR-Bereichs).</summary>
    public const string PlainIban = "CH0000000000000000001";

    public static InvoiceHeaderData Header(InvoiceKind kind = InvoiceKind.Invoice) => new()
    {
        Kind = kind,
        DossierId = DossierId,
        DepartmentId = DepartmentId,
        ResponsibleUserId = ClerkId,
        CustomerId = CustomerId,
        Language = "de",
        InvoiceDate = Today,
        PeriodEndDate = Today,
        PaymentTermNumber = 3,
        CurrencyId = CurrencyId,
        ExchangeRate = 1m,
        VatCodeId = VatCodeId,
        BankId = BankId,
        PaymentSlipKind = kind == InvoiceKind.Invoice ? PaymentSlipKind.Qr : PaymentSlipKind.None,
    };

    public static InvoiceLineData Line(
        int sequence = 1,
        decimal quantity = 1m,
        decimal price = 100m,
        PriceLineKind kind = PriceLineKind.Sales,
        Guid? orderPositionId = null,
        InvoiceLineOrigin origin = InvoiceLineOrigin.Manual,
        string account = "3400",
        bool withVatCode = true,
        decimal? rate = 8.1m) => new()
        {
            Id = InvoiceLineId.New(),
            Sequence = sequence,
            Origin = origin,
            OrderPositionId = orderPositionId,
            ItemId = ItemId,
            ItemNumber = "A-100",
            ItemName = "Musterartikel",
            UnitNumber = 1,
            IsDiscountAllowed = true,
            Kind = kind,
            LedgerAccountId = AccountId,
            LedgerAccountNumber = account,
            Quantity = quantity,
            Factor = 1m,
            UnitPrice = price,
            UnitPriceForeign = price,
            VatCodeId = withVatCode ? VatCodeId : null,
            VatRatePercent = withVatCode ? rate : null,
            VatKey = withVatCode ? "A" : string.Empty,
            ServiceDate = Today,
        };

    public static InvoiceAmountsResult Calculate(InvoiceHeaderData header, IReadOnlyList<InvoiceLineData> lines) =>
        InvoiceAmounts.Calculate(
            new InvoiceAmountsInput(
                header.DiscountPercent,
                header.Discount2Percent,
                header.Discount3Percent,
                header.Discount4Percent,
                header.ExchangeRate,
                RoundTotalsToFiveCentimes: true,
                header.AdvanceAmount,
                header.AdvanceAmountForeign,
                [.. lines.Select(line => line.ToAmountsLine())]),
            Options);

    /// <summary>Ein gespeicherter Entwurf mit den Positionen.</summary>
    public static InvoiceDocument Draft(params InvoiceLineData[] lines) => Draft(Header(), lines);

    public static InvoiceDocument Draft(InvoiceHeaderData header, params InvoiceLineData[] lines)
    {
        var invoice = InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), header);
        invoice.ReplaceDraft(header, lines, [], Calculate(header, lines));
        return invoice;
    }

    public static InvoiceDebtorSnapshot Debtor() => new()
    {
        CustomerNumber = 20000001,
        CustomerName = "Muster Empfang AG",
        CustomerAddressNumber = 4711,
        InvoiceAddressNumber = 4711,
        AddressLines = ["Muster Empfang AG", "Beispielstrasse 7", "3000 Bern"],
        Street = "Beispielstrasse 7",
        PostalCode = "3000",
        City = "Bern",
        CountryIsoCode = "CH",
        AccountProposalNumber = 10,
        DossierNumber = 2261100001,
        DepartmentNumber = 150,
        BranchNumber = 3,
        CurrencyIsoCode = "CHF",
    };

    public static InvoicePaymentSnapshot Payment(string reference = ValidQrr) => new()
    {
        CreditorName = "Beispiel Transporte AG",
        CreditorStreet = "Musterweg",
        CreditorHouseNumber = "12a",
        CreditorPostalCode = "8000",
        CreditorCity = "Zürich",
        CreditorCountryIsoCode = "CH",
        BankName = "Beispielbank",
        Account = "CH0030000000000000000",
        ReferenceType = reference.Length > 0 ? PaymentReferenceType.Qrr : PaymentReferenceType.None,
        Reference = reference,
        PayableAmount = 108.10m,
        CurrencyIsoCode = "CHF",
        PaymentTermText = "30 Tage netto",
    };

    /// <summary>Schliesst den Entwurf mit neu gerechneten Beträgen ab.</summary>
    public static InvoiceDocument FinalizeDraft(InvoiceDocument invoice, long number = 1256965, bool queue = true)
    {
        var amounts = InvoiceAmounts.Calculate(invoice.ToAmountsInput(roundTotalsToFiveCentimes: true), Options);
        invoice.Finalize(number, Today, PaymentReferenceType.Qrr, ValidQrr, Debtor(), Payment(), amounts, ClerkId, Now, queue);
        return invoice;
    }
}
