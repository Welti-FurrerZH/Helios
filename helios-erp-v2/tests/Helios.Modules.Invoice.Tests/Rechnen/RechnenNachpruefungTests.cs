using FluentAssertions;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Rechnen;

/// <summary>
/// Nachprüfung des Pakets B-rechnen: Kennzeichen der Rückmeldezeilen (Befund betraege/B3) und Akonto
/// von Hand in Fremdwährung (R-51). Je ein Test, der ohne die Berichtigung scheitert, dazu Schutztests
/// für das unveränderte Verhalten.
/// </summary>
public sealed class RechnenNachpruefungTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private GetBillableLinesHandler LinesHandler() => new(
        _world.Orders,
        _world.Feedback,
        _world.Rent,
        _world.Customers,
        _world.Items,
        _world.Composer,
        _world.Settings,
        _world.User,
        _world.Clock);

    private BillableLinesRequest LinesRequest() => new()
    {
        DossierId = _world.DossierId,
        Tasks = [new BillableTaskSelection(_world.TaskId, null)],
        DepartmentId = _world.DepartmentId,
        CustomerId = _world.CustomerId,
        CurrencyId = _world.ChfId,
        VatCodeId = _world.VatId,
    };

    private InvoiceDocument Stored(Guid id) => _world.Repository.Stored[InvoiceDocumentId.From(id)];

    private static string Errors(FluentResults.IResultBase result) => string.Join("; ", result.Errors.Select(error => error.Message));

    // ---- B3: Kennzeichen der Rückmeldezeilen desselben Artikels ----

    [Fact]
    public async Task Zweite_Rueckmeldezeile_rechnet_mit_Rabattberechtigung_und_Pauschalpreis_der_Auftragsposition()
    {
        // Der Artikel ist inzwischen weder rabattberechtigt noch pauschal; die Auftragsposition führt
        // beides. Rückgemeldet sind 3 eigene und 2 Agenturmitarbeiter, je 8 Stunden.
        var packerItem = Guid.NewGuid();
        _world.Items.Items.Add(new InvoiceItem(packerItem, "1100", "Packer", 1, PriceLineKind.Service, _world.AccountId, false, false, false, false, true));
        var packer = _world.Position(packerItem, PriceLineKind.Service, quantity: 3m, factor: 8m, price: 60m, itemNumber: "1100")
            with { DiscountPercent = 10m, IsFlatPrice = true };
        _world.Orders.Positions.Add(packer);
        _world.Feedback.Lines.Add(new FeedbackLine(_world.TaskId, packerItem, 8m, 3m, FeedbackLineKind.Service));
        _world.Feedback.Lines.Add(new FeedbackLine(_world.TaskId, packerItem, 8m, 2m, FeedbackLineKind.Service));

        var proposal = await LinesHandler().Handle(new GetBillableLines(LinesRequest()), None);

        proposal.IsSuccess.Should().BeTrue(Errors(proposal));
        var lines = proposal.Value.Lines;
        lines.Should().HaveCount(2).And.OnlyContain(line => line.IsDiscountAllowed && line.IsFlatPrice);
        lines.Should().ContainSingle(line => line.OrderPositionId == packer.PositionId);

        // Pauschalpreis: q × p; 10 % Rabatt auf jede Zeile.
        lines.Select(line => line.NetAmount).Should().BeEquivalentTo([180m, 120m]);
        lines.Select(line => line.DiscountAmount).Should().BeEquivalentTo([18m, 12m]);

        var saved = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, _world.Header(), lines, []), None);
        saved.IsSuccess.Should().BeTrue(Errors(saved));
        var draft = Stored(saved.Value.Id);
        draft.Lines.Should().HaveCount(2).And.OnlyContain(line => line.IsDiscountAllowed && line.IsFlatPrice);
        var (net, discount, gross) = (draft.NetAmount, draft.DiscountAmount, draft.GrossAmount);
        net.Should().Be(300m);
        discount.Should().Be(30m);

        var finalized = await _world.Finalizer.FinalizeAsync(saved.Value.Id, null, None);

        finalized.IsSuccess.Should().BeTrue(Errors(finalized));
        var final = Stored(saved.Value.Id);
        final.Lines.Should().OnlyContain(line => line.IsDiscountAllowed && line.IsFlatPrice);
        final.NetAmount.Should().Be(net);
        final.DiscountAmount.Should().Be(discount);
        final.GrossAmount.Should().Be(gross, "die definitive Rechnung entspricht dem geprüften Entwurf");
    }

    [Fact]
    public async Task Rueckmeldezeile_ohne_Auftragsposition_rechnet_mit_den_Kennzeichen_des_Artikels()
    {
        // Schutztest: Ohne Auftragsposition desselben Artikels gelten die Kennzeichen des Artikels
        // (Original usp_INVOv2_InitNewInvoiceDetail.sql:415-416), auch beim Abschliessen.
        var driverItem = Guid.NewGuid();
        _world.Items.Items.Add(new InvoiceItem(driverItem, "1200", "Chauffeur", 1, PriceLineKind.Service, _world.AccountId, false, true, false, false, true));
        _world.Items.ListPrices[driverItem] = 50m;
        _world.Orders.Positions.Add(_world.Position(_world.SalesItemId, PriceLineKind.Sales, price: 10m));
        _world.Feedback.Lines.Add(new FeedbackLine(_world.TaskId, driverItem, 8m, 2m, FeedbackLineKind.Service));

        var proposal = await LinesHandler().Handle(new GetBillableLines(LinesRequest()), None);

        proposal.IsSuccess.Should().BeTrue(Errors(proposal));
        var driver = proposal.Value.Lines.Single(line => line.ItemId == driverItem);
        driver.IsDiscountAllowed.Should().BeFalse();
        driver.IsFlatPrice.Should().BeTrue();
        driver.NetAmount.Should().Be(100m, "Pauschalpreis: 2 × 50.00");

        var saved = await _world.Writer.SaveAsync(
            new InvoiceDraftRequest(null, null, _world.Header() with { DiscountPercent = 10m }, proposal.Value.Lines, []),
            None);
        saved.IsSuccess.Should().BeTrue(Errors(saved));
        var gross = Stored(saved.Value.Id).GrossAmount;

        var finalized = await _world.Finalizer.FinalizeAsync(saved.Value.Id, null, None);

        finalized.IsSuccess.Should().BeTrue(Errors(finalized));
        var final = Stored(saved.Value.Id);
        var line = final.Lines.Single(entry => entry.ItemId == driverItem);
        line.IsDiscountAllowed.Should().BeFalse();
        line.IsFlatPrice.Should().BeTrue();
        line.Discount1Amount.Should().Be(0m, "der Artikel ist nicht rabattberechtigt");
        final.GrossAmount.Should().Be(gross);
    }

    // ---- R-51: Akonto von Hand in Fremdwährung ----

    private InvoiceHeaderInput EuroHeader() => _world.Header() with { CurrencyId = _world.EurId, PaymentSlipKind = PaymentSlipKind.None };

    [Fact]
    public async Task Akonto_von_Hand_in_Fremdwaehrung_bleibt_beim_Rechnen_Speichern_und_Abschliessen_unveraendert()
    {
        _world.Finance.Rates[_world.EurId] = new InvoiceRate(_world.EurId, "EUR", false, 0.93m, true);
        var header = EuroHeader() with { IsAdvanceInForeignCurrency = true, AdvanceAmountForeign = 1234.56m };
        var line = _world.ManualLine(_world.SalesItemId, 1m, 2790m);

        var composed = await _world.Composer.ComposeAsync(header, [line], [], InvoiceBaseline.None, new InvoiceComposeOptions(), None);

        composed.IsSuccess.Should().BeTrue(Errors(composed));
        composed.Value.Header.AdvanceAmountForeign.Should().Be(1234.56m, "die Eingabe gilt unverändert, nicht R2(1148.15 / 0.93) = 1234.57");
        composed.Value.Header.AdvanceAmount.Should().Be(1148.15m, "R5(R2(1234.56 × 0.93))");
        composed.Value.Amounts.PayableAmountForeign.Should().Be(composed.Value.Amounts.GrossAmountForeign - 1234.56m);

        var saved = await _world.Writer.SaveAsync(new InvoiceDraftRequest(null, null, header, [line], []), None);
        saved.IsSuccess.Should().BeTrue(Errors(saved));
        var draft = Stored(saved.Value.Id);
        draft.AdvanceAmountForeign.Should().Be(1234.56m);
        var payableForeign = draft.PayableAmountForeign;

        // Das Abschliessen rechnet aus dem gespeicherten Stand, ohne «Eingabe in Fremdwährung».
        var finalized = await _world.Finalizer.FinalizeAsync(saved.Value.Id, null, None);

        finalized.IsSuccess.Should().BeTrue(Errors(finalized));
        var final = Stored(saved.Value.Id);
        final.AdvanceAmount.Should().Be(1148.15m);
        final.AdvanceAmountForeign.Should().Be(1234.56m);
        final.PayableAmountForeign.Should().Be(payableForeign);
    }

    [Fact]
    public async Task Akonto_in_Hauswaehrung_mit_nicht_passendem_Fremdwaehrungsbetrag_wird_umgerechnet()
    {
        // Schutztest: Ein veralteter Betrag in Fremdwährung gilt nicht; R2(100.00 / 0.93) = 107.53.
        _world.Finance.Rates[_world.EurId] = new InvoiceRate(_world.EurId, "EUR", false, 0.93m, true);
        var header = EuroHeader() with { AdvanceAmount = 100m, AdvanceAmountForeign = 5m };

        var composed = await _world.Composer.ComposeAsync(
            header,
            [_world.ManualLine(_world.SalesItemId, 1m, 2790m)],
            [],
            InvoiceBaseline.None,
            new InvoiceComposeOptions(),
            None);

        composed.IsSuccess.Should().BeTrue(Errors(composed));
        composed.Value.Header.AdvanceAmount.Should().Be(100m);
        composed.Value.Header.AdvanceAmountForeign.Should().Be(107.53m);
    }

    [Fact]
    public void Negatives_Akonto_in_Fremdwaehrung_bleibt_negativ_auch_wenn_es_auf_null_Rappen_rundet()
    {
        var (amount, foreign) = InvoiceComposer.TypedAdvance(
            new InvoiceHeaderInput { IsAdvanceInForeignCurrency = true, AdvanceAmountForeign = -0.02m },
            isForeign: true,
            rate: 0.93m,
            roundToFive: true);

        amount.Should().Be(0m);
        foreign.Should().Be(-0.02m, "die Eingabe gilt unverändert; das Zusammenstellen lehnt sie als negativ ab");
    }
}
