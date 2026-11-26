using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>«Rechnen» (Entwurf 5.3): Kurs, Angaben des Artikels, Konto, MwSt.-Satz am Stichtag, Akonto, Beträge.</summary>
public sealed class InvoiceCalculationTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private async Task<InvoiceCalculationDto> CalculateAsync(InvoiceCalculationInput input)
    {
        var result = await new CalculateInvoiceHandler(_world.Composer, _world.User).Handle(new CalculateInvoice(input), None);
        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        return result.Value;
    }

    [Fact]
    public async Task Rechnet_auf_dem_Server_ueber_den_Rechenkern_Pflichtfall_TR01()
    {
        // Dienstleistung q 2, h 3.5, p 95, r 10; Verkauf q 3, p 12.35; beide 8.1 %.
        var result = await CalculateAsync(new InvoiceCalculationInput
        {
            Header = _world.Header(),
            Lines =
            [
                _world.ManualLine(_world.ServiceItemId, 2m, 95m, factor: 3.5m, discount: 10m),
                _world.ManualLine(_world.SalesItemId, 3m, 12.35m),
            ],
        });

        result.Totals.NetAmount.Should().Be(702.05m);
        result.Totals.DiscountAmount.Should().Be(66.50m);
        result.Totals.VatAmount.Should().Be(51.48m);
        result.Totals.GrossAmount.Should().Be(687.05m);
        result.Totals.RoundingDifference.Should().Be(0.02m);
        result.Totals.PayableAmount.Should().Be(687.05m);
        result.Lines.Select(line => line.VatAmount).Should().Equal(48.48m, 3.00m);
        result.VatGroups.Should().ContainSingle().Which.Should().Match<InvoiceVatGroupDto>(group =>
            group.RatePercent == 8.1m && group.BaseAmount == 635.55m && group.VatName == "MwSt. normal" && group.VatKey == "81");
        result.IsForeignCurrency.Should().BeFalse();
        result.CurrencyIsoCode.Should().Be("CHF");
        result.Warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Angaben_des_Artikels_Konto_und_Satz_liest_der_Server_Betraege_der_Anfrage_zaehlen_nicht()
    {
        var typed = new InvoiceLineDto
        {
            Origin = InvoiceLineOrigin.Manual,
            ItemId = _world.SalesItemId,
            ItemName = "frei erfunden",
            ItemNumber = "0",
            IsDiscountAllowed = false,
            Quantity = 2m,
            UnitPrice = 10m,
            VatCodeId = _world.VatId,
            NetAmount = 999m,
            GrossAmount = 999m,
            VatRatePercent = 50m,
        };

        var result = await CalculateAsync(new InvoiceCalculationInput { Header = _world.Header(), Lines = [typed] });

        var line = result.Lines.Single();
        line.ItemName.Should().Be("Karton", "ein nicht überschreibbarer Artikel trägt die Bezeichnung des Artikels (R-26)");
        line.ItemNumber.Should().Be("2000");
        line.Kind.Should().Be(PriceLineKind.Sales);
        line.IsDiscountAllowed.Should().BeTrue();
        line.LedgerAccountId.Should().Be(_world.AccountId, "Konto der Position = Inlandkonto des Artikels (R-55)");
        line.LedgerAccountNumber.Should().Be("3400");
        line.LedgerAccountName.Should().Be("Dienstleistungsertrag");
        line.VatRatePercent.Should().Be(8.1m);
        line.NetAmount.Should().Be(20m);
        line.GrossAmount.Should().Be(21.62m);
        line.Id.Should().NotBeNull("jede Position erhält eine Id als Schlüssel ihrer Beträge");
    }

    [Fact]
    public async Task Ueberschreibbarer_Artikel_behaelt_den_Text_des_Benutzers()
    {
        var freeItem = Guid.NewGuid();
        _world.Items.Items.Add(new InvoiceItem(freeItem, "9999", "Diverses", 1, PriceLineKind.Other, _world.AccountId, true, false, true, false, true));

        var result = await CalculateAsync(new InvoiceCalculationInput
        {
            Header = _world.Header(),
            Lines = [_world.ManualLine(freeItem, 1m, 50m) with { ItemName = "Entsorgung Altmöbel" }],
        });

        result.Lines.Single().ItemName.Should().Be("Entsorgung Altmöbel");
        result.Lines.Single().IsOverwritable.Should().BeTrue();
    }

    [Fact]
    public async Task F17_Ohne_Satz_am_Stichtag_wird_gewarnt_statt_stillschweigend_mit_null_Prozent_gerechnet()
    {
        var oldDate = new DateOnly(2019, 1, 15);
        _world.Finance.RatesOnDate[(_world.VatId, oldDate)] = null;

        var result = await CalculateAsync(new InvoiceCalculationInput
        {
            Header = _world.Header(),
            Lines = [_world.ManualLine(_world.SalesItemId, 1m, 100m) with { ServiceDate = oldDate }],
        });

        result.Lines.Single().VatRatePercent.Should().BeNull();
        result.Lines.Single().VatAmount.Should().Be(0m);
        result.Warnings.Should().Contain(warning => warning.Contains("kein MwSt.-Satz"));
    }

    [Fact]
    public async Task Stichtag_bestimmt_den_Satz_je_Position_und_ergibt_zwei_Gruppen()
    {
        // Pflichtfall TR-03: gleicher Code, Stichtage mit 7.7 % und 8.1 %.
        var before = new DateOnly(2023, 12, 20);
        _world.Finance.RatesOnDate[(_world.VatId, before)] = 7.7m;

        var result = await CalculateAsync(new InvoiceCalculationInput
        {
            Header = _world.Header(),
            Lines =
            [
                _world.ManualLine(_world.SalesItemId, 1m, 100m) with { ServiceDate = before },
                _world.ManualLine(_world.SalesItemId, 1m, 100m),
            ],
        });

        result.VatGroups.Select(group => group.VatAmount).Should().BeEquivalentTo([7.70m, 8.10m]);
        result.Totals.VatAmount.Should().Be(15.80m);
        result.Totals.GrossAmount.Should().Be(215.80m);
    }

    [Fact]
    public async Task Position_ohne_MwSt_Code_wird_gewarnt()
    {
        var result = await CalculateAsync(new InvoiceCalculationInput
        {
            Header = _world.Header(),
            Lines = [_world.ManualLine(_world.SalesItemId, 1m, 100m) with { VatCodeId = null }],
        });

        result.Warnings.Should().Contain(InvoiceMessages.LineWithoutVatCode);
    }

    [Fact]
    public async Task Fremdwaehrung_Kurs_am_Stichtag_und_Preis_des_sichtbaren_Felds()
    {
        // Pflichtfall TR-04: q 7, p 100, k 0.9345, r 10.
        var header = _world.Header() with { CurrencyId = _world.EurId };

        var home = await CalculateAsync(new InvoiceCalculationInput
        {
            Header = header,
            Lines = [_world.ManualLine(_world.SalesItemId, 7m, 100m, discount: 10m)],
        });
        var foreign = await CalculateAsync(new InvoiceCalculationInput
        {
            Header = header,
            Lines = [_world.ManualLine(_world.SalesItemId, 1m, 0m) with { UnitPriceForeign = 100m, IsForeignPriceLeading = true }],
        });

        home.IsForeignCurrency.Should().BeTrue();
        home.ExchangeRate.Should().Be(0.9345m);
        home.CurrencyIsoCode.Should().Be("EUR");
        home.Lines.Single().UnitPriceForeign.Should().Be(107.01m);
        home.Totals.GrossAmount.Should().Be(681.05m);
        home.Totals.GrossAmountForeign.Should().Be(728.77m);

        foreign.Lines.Single().UnitPrice.Should().Be(93.45m, "in der Fremdwährungsansicht führt der Fremdwährungspreis (R-47)");
        foreign.Lines.Single().IsForeignPriceLeading.Should().BeTrue();
    }

    [Fact]
    public async Task F16_Kurs_des_Auftrags_gilt_wenn_die_Waehrung_vom_Auftrag_stammt()
    {
        _world.Orders.Headers.Clear();
        _world.Orders.Headers.Add(_world.OrderHeader(_world.EurId, 0.95m));
        var header = _world.Header() with { CurrencyId = _world.EurId };
        var line = _world.OrderLine(Guid.NewGuid(), _world.SalesItemId, 1m, 95m) with { UnitPriceForeign = 100m };

        var result = await CalculateAsync(new InvoiceCalculationInput { Header = header, Lines = [line] });

        result.ExchangeRate.Should().Be(0.95m, "nicht der Tageskurs 0.9345 der Währung (R-45)");
        result.Lines.Single().UnitPriceForeign.Should().Be(100m, "Preise des Auftrags bleiben unverändert (R-46)");
    }

    [Fact]
    public async Task F13_Akontoposition_erkennt_die_Einstellung_nicht_eine_fest_eingebaute_Kontonummer()
    {
        _world.Settings = InvoiceSettings.Default with { AdvanceAccountNumbers = ["2030"] };
        var advance = _world.ManualLine(_world.SalesItemId, 1m, 500m) with { LedgerAccountId = _world.AdvanceAccountId };
        var normal = _world.ManualLine(_world.SalesItemId, 1m, 500m);

        var result = await CalculateAsync(new InvoiceCalculationInput { Header = _world.Header(), Lines = [advance, normal] });

        result.Lines[0].IsAdvance.Should().BeTrue();
        result.Lines[0].LedgerAccountNumber.Should().Be("2030");
        result.Lines[1].IsAdvance.Should().BeFalse();
    }

    [Fact]
    public async Task F12_Gewaehlte_Akontorechnungen_ergeben_das_Akonto_hoechstens_ihren_Rest()
    {
        var advanceInvoice = Guid.NewGuid();
        _world.ReadStore.Advances.Add(new AdvanceInvoiceRow(advanceInvoice, 1256001, InvoiceWorld.Today.AddDays(-20), _world.ChfId, 1000m, 1000m, 400m, 400m));
        var line = _world.ManualLine(_world.SalesItemId, 1m, 925.07m);

        var result = await CalculateAsync(new InvoiceCalculationInput
        {
            Header = _world.Header(),
            Lines = [line],
            Advances = [new InvoiceAdvanceInput(advanceInvoice, 600m)],
        });
        var tooMuch = await new CalculateInvoiceHandler(_world.Composer, _world.User).Handle(
            new CalculateInvoice(new InvoiceCalculationInput
            {
                Header = _world.Header(),
                Lines = [line],
                Advances = [new InvoiceAdvanceInput(advanceInvoice, 600.01m)],
            }),
            None);

        result.Totals.GrossAmount.Should().Be(1000.00m);
        result.Totals.AdvanceAmount.Should().Be(600m);
        result.Totals.PayableAmount.Should().Be(400m, "Akonto mindert nur den Zahlbetrag (R-37, R-51)");
        tooMuch.IsFailed.Should().BeTrue();
        tooMuch.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceRuleNames.AdvanceInvalid);
    }

    [Fact]
    public async Task Akonto_von_Hand_darf_nicht_negativ_sein_und_ueber_dem_Betrag_bleibt_nichts_zu_zahlen()
    {
        var line = _world.ManualLine(_world.SalesItemId, 1m, 100m);

        var over = await CalculateAsync(new InvoiceCalculationInput { Header = _world.Header() with { AdvanceAmount = 1200m }, Lines = [line] });
        var negative = await new CalculateInvoiceHandler(_world.Composer, _world.User).Handle(
            new CalculateInvoice(new InvoiceCalculationInput { Header = _world.Header() with { AdvanceAmount = -1m }, Lines = [line] }),
            None);

        over.Totals.PayableAmount.Should().Be(0m);
        negative.IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task F04_Gesamtrabatt_von_ungleich_null_auf_null_setzt_den_Rabatt_berechtigter_Positionen_auf_null()
    {
        var notAllowed = Guid.NewGuid();
        _world.Items.Items.Add(new InvoiceItem(notAllowed, "3000", "Versicherung", 1, PriceLineKind.Fee, _world.AccountId, false, false, false, false, true));

        var result = await CalculateAsync(new InvoiceCalculationInput
        {
            Header = _world.Header() with { DiscountPercent = 0m },
            Lines =
            [
                _world.ManualLine(_world.SalesItemId, 1m, 100m, discount: 10m),
                _world.ManualLine(notAllowed, 1m, 100m, discount: 10m),
            ],
            PreviousDiscountPercent = 10m,
        });
        var unchanged = await CalculateAsync(new InvoiceCalculationInput
        {
            Header = _world.Header() with { DiscountPercent = 0m },
            Lines = [_world.ManualLine(_world.SalesItemId, 1m, 100m, discount: 10m)],
        });

        result.Lines[0].DiscountPercent.Should().Be(0m);
        result.Totals.DiscountAmount.Should().Be(0m);
        unchanged.Lines[0].DiscountPercent.Should().Be(10m, "ohne Wechsel des Gesamtrabatts gilt der Rabatt der Position weiter (Vertrag RK-4)");
    }

    [Fact]
    public async Task F14_Interner_Kunde_erhaelt_beim_Waehlen_den_MwSt_Code_der_Einstellung()
    {
        var internalCode = Guid.NewGuid();
        _world.Finance.VatRates.Add(new InvoiceVatRate(internalCode, "intern", "0", 0m));
        _world.Settings = InvoiceSettings.Default with { InternalVatCodeId = internalCode };
        _world.Customers.Items[0] = _world.Customer(accountProposal: 20);
        var input = new InvoiceCalculationInput
        {
            Header = _world.Header(),
            Lines = [_world.ManualLine(_world.SalesItemId, 1m, 100m)],
            ApplyCustomerDefaults = true,
        };

        var chosen = await CalculateAsync(input);
        var later = await CalculateAsync(input with { ApplyCustomerDefaults = false });

        chosen.IsInternalCustomer.Should().BeTrue();
        chosen.VatCodeId.Should().Be(internalCode);
        chosen.Lines.Single().VatCodeId.Should().Be(internalCode);
        chosen.Totals.VatAmount.Should().Be(0m);
        later.VatCodeId.Should().Be(_world.VatId, "der Code wird nur beim Wählen des Kunden gesetzt (R-44)");
    }

    [Fact]
    public async Task Sprache_folgt_der_Rechnungsadresse_und_ohne_Adresse_gilt_Deutsch()
    {
        var french = Guid.NewGuid();
        _world.Addresses.Items.Add(new InvoiceAddress(french, 4712, "Exemple SA", ["Exemple SA"], "Rue 1", "9998", "Exempleville", "CH", "fr", string.Empty, true, false, []));

        var withAddress = await CalculateAsync(new InvoiceCalculationInput { Header = _world.Header() with { InvoiceAddressId = french } });
        var without = await CalculateAsync(new InvoiceCalculationInput { Header = _world.Header() with { InvoiceAddressId = null, CustomerId = null } });

        withAddress.Language.Should().Be("fr");
        without.Language.Should().Be("de");
    }

    [Fact]
    public async Task Rechnen_verlangt_das_Leserecht_und_schreibt_nichts()
    {
        _world.User.Granted.Clear();

        var denied = await new CalculateInvoiceHandler(_world.Composer, _world.User).Handle(new CalculateInvoice(new InvoiceCalculationInput()), None);

        denied.IsFailed.Should().BeTrue();
        denied.Errors[0].Should().BeOfType<ForbiddenError>();
        _world.Repository.Added.Should().BeEmpty();
        _world.Orders.WriteCalls.Should().Be(0);
    }

    [Fact]
    public void Reihenfolge_beim_Speichern_Stichtag_Auftrag_Dokument_Art_Artikelnummer_von_Hand_am_Ende()
    {
        InvoiceLineData Line(string number, PriceLineKind kind, int order, int document, InvoiceLineOrigin origin, DateOnly? date = null) => new()
        {
            Id = InvoiceLineId.New(),
            ItemNumber = number,
            Kind = kind,
            OrderNumber = order,
            DocumentNumber = document,
            Origin = origin,
            ServiceDate = date,
        };

        var manual = Line("0500", PriceLineKind.Service, 30000001, 1, InvoiceLineOrigin.Manual);
        var sales = Line("2000", PriceLineKind.Sales, 30000001, 1, InvoiceLineOrigin.OrderPosition);
        var service = Line("1000", PriceLineKind.Service, 30000001, 1, InvoiceLineOrigin.Feedback);
        var secondDocument = Line("1000", PriceLineKind.Service, 30000001, 2, InvoiceLineOrigin.OrderPosition);
        var earlier = Line("9000", PriceLineKind.Other, 30000009, 1, InvoiceLineOrigin.OrderPosition, InvoiceWorld.Today.AddDays(-5));

        var ordered = InvoiceComposer.Sequence([manual, sales, secondDocument, service, earlier], InvoiceWorld.Today);

        ordered.Select(line => line.Id).Should().Equal(earlier.Id, service.Id, sales.Id, manual.Id, secondDocument.Id);
        ordered.Select(line => line.Sequence).Should().Equal(1, 2, 3, 4, 5);
    }
}
