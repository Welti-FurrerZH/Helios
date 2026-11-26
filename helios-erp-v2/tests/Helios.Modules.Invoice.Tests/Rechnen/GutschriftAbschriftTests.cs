using FluentAssertions;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Rechnen;

/// <summary>
/// Befund betraege/B2 (R-76): Die Gutschrift aus einer Rechnung schreibt deren Positionen mit Konto,
/// Satz, Schlüssel und Beträgen unverändert ab, im Vorschlag, beim Speichern und beim Abschliessen;
/// erst eine vom Benutzer geänderte Zeile wird neu gerechnet.
/// </summary>
public sealed class GutschriftAbschriftTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private GetCreditNoteProposalHandler CreditHandler() =>
        new(_world.Repository, _world.Composer, _world.Factory, _world.Settings, _world.User, _world.Clock);

    /// <summary>
    /// Übernommene Rechnung, wie sie das Altsystem gespeichert hat: Versicherungsgebühr mit Faktor 12
    /// (Art «Gebühr», heute gerechnet nur 5.00), Konto ohne eindeutiges Buchungskonto (Id leer), drei
    /// Positionen à 10.10 mit der MwSt. je Zeile (3 × 0.82) und Kopfsummen des Altsystems.
    /// </summary>
    private InvoiceDocument LegacySource()
    {
        var serviceDate = InvoiceWorld.Today.AddDays(-30);
        var source = InvoiceDocument.ImportLegacy(new InvoiceLegacyData
        {
            Id = InvoiceDocumentId.New(),
            LegacyId = 4711,
            Number = 1250001,
            Status = InvoiceStatus.Final,
            Header = new InvoiceHeaderData
            {
                Kind = InvoiceKind.Invoice,
                DossierId = _world.DossierId,
                DepartmentId = _world.DepartmentId,
                BranchId = _world.BranchId,
                ResponsibleUserId = _world.UserId,
                CustomerId = _world.CustomerId,
                InvoiceAddressId = _world.AddressId,
                InvoiceDate = serviceDate,
                ValueDate = serviceDate,
                PeriodEndDate = serviceDate,
                PaymentTermNumber = 3,
                CurrencyId = _world.ChfId,
                ExchangeRate = 1m,
                VatCodeId = _world.VatId,
                BankId = _world.BankId,
                PaymentSlipKind = PaymentSlipKind.Qr,
            },
            NetAmount = 90.30m,
            VatAmount = 7.31m,
            GrossAmount = 97.60m,
            RoundingDifference = -0.01m,
            NetAmountForeign = 90.30m,
            VatAmountForeign = 7.31m,
            GrossAmountForeign = 97.61m,
            Lines =
            [
                Legacy(1, PriceLineKind.Fee, factor: 12m, price: 5m, net: 60m, vat: 4.86m, accountId: null, accountNumber: "3401", serviceDate),
                Legacy(2, PriceLineKind.Sales, factor: 0m, price: 10.10m, net: 10.10m, vat: 0.82m, accountId: _world.AccountId, accountNumber: "3400", serviceDate),
                Legacy(3, PriceLineKind.Sales, factor: 0m, price: 10.10m, net: 10.10m, vat: 0.82m, accountId: _world.AccountId, accountNumber: "3400", serviceDate),
                Legacy(4, PriceLineKind.Sales, factor: 0m, price: 10.10m, net: 10.10m, vat: 0.82m, accountId: _world.AccountId, accountNumber: "3400", serviceDate),
            ],
            VatTotals = [new InvoiceVatGroup(_world.VatId, 8.1m, 90.30m, 7.31m, 90.30m, 7.31m)],
        });
        _world.Repository.Stored[source.Id] = source;
        return source;
    }

    private InvoiceLegacyLineData Legacy(
        int sequence,
        PriceLineKind kind,
        decimal factor,
        decimal price,
        decimal net,
        decimal vat,
        Guid? accountId,
        string accountNumber,
        DateOnly serviceDate) => new()
        {
            Line = new InvoiceLineData
            {
                Id = InvoiceLineId.New(),
                Sequence = sequence,
                Origin = InvoiceLineOrigin.Manual,
                ItemId = _world.SalesItemId,
                ItemNumber = "2000",
                ItemName = kind == PriceLineKind.Fee ? "Versicherungsgebühr" : "Karton",
                Kind = kind,
                IsDiscountAllowed = true,
                LedgerAccountId = accountId,
                LedgerAccountNumber = accountNumber,
                Quantity = 1m,
                Factor = factor,
                UnitPrice = price,
                UnitPriceForeign = price,
                VatCodeId = _world.VatId,
                VatRatePercent = 8.1m,
                VatKey = "81",
                ServiceDate = serviceDate,
            },
            LegacyId = 9000 + sequence,
            Home = new PriceAmounts(net, 0m, 0m, 0m, 0m, net),
            Foreign = new PriceAmounts(net, 0m, 0m, 0m, 0m, net),
            VatAmount = vat,
            VatAmountForeign = vat,
            GrossAmount = net + vat,
            GrossAmountForeign = net + vat,
        };

    [Fact]
    public async Task Vorschlag_schreibt_Positionen_und_Kopfsummen_der_Rechnung_unveraendert_ab()
    {
        var source = LegacySource();

        var result = await CreditHandler().Handle(new GetCreditNoteProposal(source.Id.Value), None);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        var dto = result.Value;
        dto.Lines.Should().HaveCount(4).And.OnlyContain(line => line.Origin == InvoiceLineOrigin.Copy);
        var fee = dto.Lines.Single(line => line.Kind == PriceLineKind.Fee);
        fee.NetAmount.Should().Be(60m, "die Gebühr mit Faktor 12 bleibt 60.00 (gerechnet wären es 5.00)");
        fee.VatAmount.Should().Be(4.86m);
        fee.LedgerAccountNumber.Should().Be("3401", "die Abschrift bucht auf das Konto der Rechnung, nicht auf das des Artikels");
        fee.LedgerAccountId.Should().BeNull();
        fee.VatKey.Should().Be("81");
        dto.Lines.Where(line => line.Kind == PriceLineKind.Sales).Should().OnlyContain(line => line.VatAmount == 0.82m && line.VatRatePercent == 8.1m);
        dto.Totals.NetAmount.Should().Be(90.30m);
        dto.Totals.VatAmount.Should().Be(7.31m, "die Kopfsummen der Rechnung gelten unverändert");
        dto.Totals.GrossAmount.Should().Be(source.GrossAmount);
        dto.Totals.RoundingDifference.Should().Be(-0.01m);
        dto.Totals.PayableAmount.Should().Be(97.60m);
    }

    [Fact]
    public async Task Speichern_und_Abschliessen_halten_die_abgeschriebenen_Betraege_fest()
    {
        var source = LegacySource();
        var proposal = (await CreditHandler().Handle(new GetCreditNoteProposal(source.Id.Value), None)).Value;

        var saved = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, proposal.Header, proposal.Lines, []), None);
        saved.IsSuccess.Should().BeTrue(string.Join("; ", saved.Errors.Select(error => error.Message)));
        var draft = _world.Repository.Stored[InvoiceDocumentId.From(saved.Value.Id)];
        draft.GrossAmount.Should().Be(97.60m);
        draft.VatAmount.Should().Be(7.31m);

        var finalized = await _world.Finalizer.FinalizeAsync(saved.Value.Id, null, None);

        finalized.IsSuccess.Should().BeTrue(string.Join("; ", finalized.Errors.Select(error => error.Message)));
        var credit = _world.Repository.Stored[InvoiceDocumentId.From(saved.Value.Id)];
        credit.Status.Should().Be(InvoiceStatus.Final);
        credit.NetAmount.Should().Be(source.NetAmount);
        credit.VatAmount.Should().Be(source.VatAmount);
        credit.GrossAmount.Should().Be(source.GrossAmount);
        credit.RoundingDifference.Should().Be(source.RoundingDifference);
        credit.VatTotals.Should().ContainSingle().Which.VatAmount.Should().Be(7.31m);
        var fee = credit.Lines.Single(line => line.Kind == PriceLineKind.Fee);
        fee.NetAmount.Should().Be(60m);
        fee.Factor.Should().Be(12m);
        fee.LedgerAccountNumber.Should().Be("3401");
        fee.LedgerAccountId.Should().BeNull();
        fee.VatRatePercent.Should().Be(8.1m);
        fee.VatKey.Should().Be("81");
        credit.Lines.Where(line => line.Kind == PriceLineKind.Sales).Should().OnlyContain(line => line.VatAmount == 0.82m);
    }

    [Fact]
    public async Task Eine_geaenderte_Zeile_wird_neu_gerechnet_die_uebrigen_bleiben()
    {
        var source = LegacySource();
        var proposal = (await CreditHandler().Handle(new GetCreditNoteProposal(source.Id.Value), None)).Value;
        var changedId = proposal.Lines.First(line => line.Kind == PriceLineKind.Sales).Id;
        IReadOnlyList<InvoiceLineInput> lines =
        [
            .. proposal.Lines.Select(line => line.Id == changedId ? line with { Quantity = 2m } : (InvoiceLineInput)line),
        ];

        var result = await new CalculateInvoiceHandler(_world.Composer, _world.User)
            .Handle(new CalculateInvoice(new InvoiceCalculationInput { Header = proposal.Header, Lines = lines }), None);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        var value = result.Value;
        var changed = value.Lines.Single(line => line.Id == changedId);
        changed.NetAmount.Should().Be(20.20m);
        changed.VatAmount.Should().Be(1.64m, "die geänderte Zeile rechnet R2(20.20 × 8.1 %)");
        value.Lines.Single(line => line.Kind == PriceLineKind.Fee).NetAmount.Should().Be(60m, "unveränderte Zeilen behalten ihre Beträge");
        value.Lines.Where(line => line.Kind == PriceLineKind.Sales && line.Id != changedId).Should().OnlyContain(line => line.VatAmount == 0.82m);

        // Summen aus festgehaltenen und neu gerechneten Zeilen: 60 + 10.10 + 10.10 + 20.20; 4.86 + 0.82 + 0.82 + 1.64.
        value.Totals.NetAmount.Should().Be(100.40m);
        value.Totals.VatAmount.Should().Be(8.14m);
        value.Totals.GrossAmount.Should().Be(108.55m);
        value.Totals.RoundingDifference.Should().Be(0.01m);
    }

    [Fact]
    public async Task Geaenderter_Gesamtrabatt_rechnet_alle_Zeilen_neu()
    {
        var source = LegacySource();
        var proposal = (await CreditHandler().Handle(new GetCreditNoteProposal(source.Id.Value), None)).Value;

        var result = await new CalculateInvoiceHandler(_world.Composer, _world.User).Handle(
            new CalculateInvoice(new InvoiceCalculationInput { Header = proposal.Header with { DiscountPercent = 10m }, Lines = proposal.Lines }),
            None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Lines.Single(line => line.Kind == PriceLineKind.Fee).NetAmount.Should().Be(5m, "eine Gebühr zählt den Faktor nicht (Rechenkern)");
        result.Value.Lines.Where(line => line.Kind == PriceLineKind.Sales).Should().OnlyContain(line => line.DiscountAmount == 1.01m);
    }

    [Fact]
    public void Festgehaltene_Zeilen_bilden_die_Gruppen_zusammen_mit_den_neu_gerechneten()
    {
        var vatId = Guid.NewGuid();
        var heldKey = Guid.NewGuid();
        var freeKey = Guid.NewGuid();
        var input = new InvoiceAmountsInput(
            0m,
            0m,
            0m,
            0m,
            1m,
            true,
            0m,
            0m,
            [
                new InvoiceAmountsLine(heldKey, PriceLineKind.Sales, 1m, 0m, 10.10m, 10.10m, 0m, true, false, vatId, 8.1m),
                new InvoiceAmountsLine(freeKey, PriceLineKind.Sales, 1m, 0m, 10.10m, 10.10m, 0m, true, false, vatId, 8.1m),
            ]);
        var held = new InvoiceLineAmounts(
            Guid.NewGuid(),
            0m,
            new PriceAmounts(10.10m, 0m, 0m, 0m, 0m, 10.10m),
            new PriceAmounts(10.10m, 0m, 0m, 0m, 0m, 10.10m),
            0.90m,
            0.90m,
            11.00m,
            11.00m);

        var result = InvoiceAmounts.Calculate(input, new PricingOptions(), new Dictionary<Guid, InvoiceLineAmounts> { [heldKey] = held });
        var plain = InvoiceAmounts.Calculate(input, new PricingOptions(), new Dictionary<Guid, InvoiceLineAmounts>());

        result.Lines[0].Key.Should().Be(heldKey);
        result.Lines[0].VatAmount.Should().Be(0.90m, "die festgehaltene Zeile behält ihre MwSt.");
        result.Lines[1].VatAmount.Should().Be(0.82m);
        result.VatGroups.Should().ContainSingle().Which.Should().Be(new InvoiceVatGroup(vatId, 8.1m, 20.20m, 1.72m, 20.20m, 1.72m));
        result.GrossAmount.Should().Be(21.90m);
        result.RoundingDifference.Should().Be(-0.02m);
        plain.Should().BeEquivalentTo(InvoiceAmounts.Calculate(input, new PricingOptions()), "ohne festgehaltene Zeile rechnet der gewöhnliche Weg");
    }
}
