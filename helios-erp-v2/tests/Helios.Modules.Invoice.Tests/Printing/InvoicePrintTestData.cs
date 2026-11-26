using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Printing;

/// <summary>Erfundene Rechnungen für die Tests von Druck und Mail. Alle Namen, Nummern und Konten sind frei erfunden.</summary>
internal static class InvoicePrintTestData
{
    public static readonly Guid DepartmentId = Guid.Parse("0193a000-0000-7000-8000-000000000001");
    public static readonly Guid ClerkId = Guid.Parse("0193a000-0000-7000-8000-000000000002");
    public static readonly Guid CustomerId = Guid.Parse("0193a000-0000-7000-8000-000000000003");
    public static readonly Guid DossierId = Guid.Parse("0193a000-0000-7000-8000-000000000004");
    public static readonly Guid AddressId = Guid.Parse("0193a000-0000-7000-8000-000000000005");
    public static readonly Guid ContactId = Guid.Parse("0193a000-0000-7000-8000-000000000006");
    public static readonly Guid CurrencyId = Guid.Parse("0193a000-0000-7000-8000-000000000007");
    public static readonly Guid VatCodeId = Guid.Parse("0193a000-0000-7000-8000-000000000008");
    public static readonly Guid BankId = Guid.Parse("0193a000-0000-7000-8000-000000000009");
    public static readonly Guid ItemId = Guid.Parse("0193a000-0000-7000-8000-00000000000a");
    public static readonly Guid UserId = Guid.Parse("0193a000-0000-7000-8000-00000000000b");

    /// <summary>Gültige QR-Referenz aus dem Testfall TR-07 des Entwurfs.</summary>
    public const string QrReference = "123456000125696500200000017";

    /// <summary>Beispiel-QR-IBAN aus der Dokumentation der Schweizer QR-Rechnung (kein echtes Konto).</summary>
    public const string QrIban = "CH4431999123000889012";

    /// <summary>Platzhalter für den Druckbaustein des Zahlteils (Paket R3).</summary>
    public sealed record FakePaymentSlip(string Reference) : PrintBlock;

    // ---------------------------------------------------------------------------
    // Druckmodell
    // ---------------------------------------------------------------------------

    public static InvoicePrintPaymentSlip Slip() => new(
        QrIban,
        new InvoicePrintParty("Muster Umzüge AG", "Beispielstrasse", "12", "8999", "Musterwil", "CH"),
        new InvoicePrintParty("Beispiel Handels GmbH", "Testweg 3", string.Empty, "3999", "Probedorf", "CH"),
        1_081m,
        "CHF",
        "QRR",
        QrReference,
        "12 34560 00125 69650 02000 00017",
        string.Empty,
        "SPC\r\n0200\r\n1");

    /// <summary>Definitive Rechnung 1256965: zwei Positionen eines Auftrags, ein MwSt.-Satz, mit Zahlteil.</summary>
    public static InvoicePrintModel Model() => new()
    {
        InvoiceId = Guid.Parse("0193a000-0000-7000-8000-0000000000aa"),
        Number = 1_256_965,
        Language = "de",
        InvoiceDate = new DateOnly(2026, 11, 20),
        CurrencyIsoCode = "CHF",
        DepartmentName = "Privatumzüge",
        Clerk = new InvoicePrintClerk("Petra Beispiel", "+41 00 000 00 01", "petra.beispiel@example.ch"),
        CompanyVatNumber = "CHE-000.000.000 MWST",
        CompanyCity = "Musterwil",
        CustomerNumber = 20_000_001,
        DossierNumber = 2_261_104_003,
        Subject = "Umzug Probedorf – Musterwil",
        AddressLines = ["Beispiel Handels GmbH", "Herr Hans Muster", "Testweg 3", "3999 Probedorf"],
        LetterSalutation = "Sehr geehrter Herr Muster",
        RecipientEmail = "hans.muster@example.ch",
        Lines =
        [
            new InvoicePrintLine
            {
                OrderNumber = 30_000_001,
                DocumentLabel = "A1",
                ServiceDate = new DateOnly(2026, 11, 18),
                OrderReference = "Bestellung 4711",
                Quantity = 2m,
                Name = "Umzugsmitarbeiter",
                Factor = 5m,
                UnitText = "Std.",
                UnitPrice = 95m,
                NetAmount = 950m,
                VatRatePercent = 8.1m,
            },
            new InvoicePrintLine
            {
                OrderNumber = 30_000_001,
                DocumentLabel = "A1",
                ServiceDate = new DateOnly(2026, 11, 18),
                OrderReference = "Bestellung 4711",
                Quantity = 10m,
                Name = "Umzugskarton",
                TextBlock = "Standardgrösse",
                Factor = 1m,
                UnitText = "Stk.",
                UnitPrice = 5m,
                NetAmount = 50m,
                VatRatePercent = 8.1m,
            },
        ],
        Totals = new InvoicePrintTotals
        {
            NetAmount = 1_000m,
            VatGroups = [new InvoicePrintVatGroup(8.1m, 1_000m, 81m)],
            GrossAmount = 1_081m,
            PayableAmount = 1_081m,
        },
        PaymentTermText = "30 Tage netto",
        FooterText = "<p>Wir danken für Ihren Auftrag.</p>",
        AdvertisementText = "<p><strong>Lagern Sie bei uns:</strong> trocken, sicher, günstig.</p>",
        PaymentSlip = Slip(),
        Bank = new InvoicePrintBank("Beispielbank AG", QrIban, "Muster Umzüge AG, 8999 Musterwil", "12 34560 00125 69650 02000 00017"),
    };

    public static PrintLetterhead Letterhead(string footer = "") => new()
    {
        SenderLine = "Muster Umzüge AG, 8999 Musterwil",
        HeaderRichText = "<p>Muster Umzüge AG - Beispielstrasse 12 - 8999 Musterwil - Tel. +41 00 000 00 00</p>",
        FooterRichText = footer,
    };

    // ---------------------------------------------------------------------------
    // Aggregat
    // ---------------------------------------------------------------------------

    public static InvoiceHeaderData Header(InvoiceKind kind = InvoiceKind.Invoice) => new()
    {
        Kind = kind,
        DossierId = DossierId,
        DepartmentId = DepartmentId,
        ResponsibleUserId = ClerkId,
        CustomerId = CustomerId,
        InvoiceAddressId = AddressId,
        InvoiceContactId = ContactId,
        Language = "de",
        InvoiceDate = new DateOnly(2026, 11, 20),
        PeriodEndDate = new DateOnly(2026, 11, 30),
        PaymentTermNumber = 3,
        CurrencyId = CurrencyId,
        ExchangeRate = 1m,
        VatCodeId = VatCodeId,
        BankId = BankId,
        PaymentSlipKind = kind == InvoiceKind.Invoice ? PaymentSlipKind.Qr : PaymentSlipKind.None,
        HeaderText = "<p>Gemäss Auftrag verrechnen wir:</p>",
        FooterText = "<p>Wir danken für Ihren Auftrag.</p>",
    };

    public static InvoiceLineData Line(int sequence, PriceLineKind kind, string name, decimal quantity, decimal factor, decimal price, decimal discount = 0m) => new()
    {
        Id = InvoiceLineId.New(),
        Sequence = sequence,
        Origin = InvoiceLineOrigin.OrderPosition,
        OrderId = Guid.Parse("0193a000-0000-7000-8000-0000000000b1"),
        OrderNumber = 30_000_001,
        OrderReference = "Bestellung 4711",
        DocumentNumber = 1,
        ItemId = ItemId,
        ItemNumber = "1000",
        ItemName = name,
        UnitNumber = kind == PriceLineKind.Service ? 2 : 1,
        IsDiscountAllowed = true,
        Kind = kind,
        TextBlock = kind == PriceLineKind.Sales ? "<p>Standardgrösse</p>" : string.Empty,
        LedgerAccountNumber = "3400",
        Quantity = quantity,
        Factor = factor,
        UnitPrice = price,
        UnitPriceForeign = price,
        DiscountPercent = discount,
        VatCodeId = VatCodeId,
        VatRatePercent = 8.1m,
        VatKey = "81",
        ServiceDate = new DateOnly(2026, 11, 18),
    };

    /// <summary>Entwurf mit zwei Positionen (2 × 5 Std. × 95.00 und 10 × 5.00): netto 1'000.00, MwSt. 81.00, gesamt 1'081.00.</summary>
    public static InvoiceDocument Draft(InvoiceKind kind = InvoiceKind.Invoice, decimal lineDiscount = 0m)
    {
        var header = Header(kind);
        var invoice = InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), header);
        IReadOnlyList<InvoiceLineData> lines =
        [
            Line(1, PriceLineKind.Service, "Umzugsmitarbeiter", 2m, 5m, 95m, lineDiscount),
            Line(2, PriceLineKind.Sales, "Umzugskarton", 10m, 1m, 5m),
        ];
        var amounts = InvoiceAmounts.Calculate(
            new InvoiceAmountsInput(0m, 0m, 0m, 0m, 1m, true, 0m, 0m, [.. lines.Select(line => line.ToAmountsLine())]),
            new PricingOptions());
        invoice.ReplaceDraft(header, lines, [], amounts);
        return invoice;
    }

    public static InvoiceDebtorSnapshot DebtorSnapshot() => new()
    {
        CustomerNumber = 20_000_001,
        CustomerName = "Beispiel Handels GmbH",
        CustomerAddressNumber = 5001,
        InvoiceAddressNumber = 5001,
        InvoiceContactNumber = 1,
        AddressLines = ["Beispiel Handels GmbH", "Herr Hans Muster", "Testweg 3", "3999 Probedorf"],
        Street = "Testweg 3",
        PostalCode = "3999",
        City = "Probedorf",
        CountryIsoCode = "CH",
        DossierNumber = 2_261_104_003,
        DepartmentNumber = 300,
        CurrencyIsoCode = "CHF",
        IsBaseCurrency = true,
    };

    public static InvoicePaymentSnapshot PaymentSnapshot(decimal payable = 1_081m) => new()
    {
        CreditorName = "Muster Umzüge AG",
        CreditorStreet = "Beispielstrasse",
        CreditorHouseNumber = "12",
        CreditorPostalCode = "8999",
        CreditorCity = "Musterwil",
        CreditorCountryIsoCode = "CH",
        BankName = "Beispielbank AG",
        Account = QrIban,
        ReferenceType = PaymentReferenceType.Qrr,
        Reference = QrReference,
        PayableAmount = payable,
        CurrencyIsoCode = "CHF",
        PaymentTermText = "30 Tage netto",
    };

    /// <summary>Definitive Rechnung 1256965 aus <see cref="Draft"/> mit den Momentaufnahmen.</summary>
    public static InvoiceDocument Final()
    {
        var invoice = Draft();
        invoice.Finalize(
            1_256_965,
            new DateOnly(2026, 11, 20),
            PaymentReferenceType.Qrr,
            QrReference,
            DebtorSnapshot(),
            PaymentSnapshot(),
            invoice.ToStoredAmounts(),
            UserId,
            new DateTimeOffset(2026, 11, 20, 9, 0, 0, TimeSpan.Zero),
            queueLedgerExport: false);
        return invoice;
    }
}
