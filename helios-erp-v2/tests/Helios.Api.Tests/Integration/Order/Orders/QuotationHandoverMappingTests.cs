using FluentAssertions;
using Helios.Api.Integration.Order.Orders;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Pricing;

namespace Helios.Api.Tests.Integration.Order.Orders;

/// <summary>
/// Zuordnung Offerte → Auftrag nach Geschäftskern-Vertrag 2.7 (<see cref="QuotationHandoverMapping"/>,
/// Paket V3-A): jedes Feld des Snapshots an seinem Platz, die Vorgaben für Felder, die die Offerte
/// nicht führt, und die unveränderten Beträge.
/// </summary>
public sealed class QuotationHandoverMappingTests
{
    private static readonly Guid Offer = Guid.Parse("5a7b0000-0000-4000-8000-000000000001");
    private static readonly Guid Department = Guid.Parse("5a7b0000-0000-4000-8000-000000000002");
    private static readonly Guid Branch = Guid.Parse("5a7b0000-0000-4000-8000-000000000003");
    private static readonly Guid Customer = Guid.Parse("5a7b0000-0000-4000-8000-000000000004");
    private static readonly Guid Address = Guid.Parse("5a7b0000-0000-4000-8000-000000000005");
    private static readonly Guid Contact = Guid.Parse("5a7b0000-0000-4000-8000-000000000006");
    private static readonly Guid InvoiceAddress = Guid.Parse("5a7b0000-0000-4000-8000-000000000007");
    private static readonly Guid InvoiceContact = Guid.Parse("5a7b0000-0000-4000-8000-000000000008");
    private static readonly Guid BookingAddress = Guid.Parse("5a7b0000-0000-4000-8000-000000000009");
    private static readonly Guid BookingContact = Guid.Parse("5a7b0000-0000-4000-8000-00000000000a");
    private static readonly Guid OriginAddress = Guid.Parse("5a7b0000-0000-4000-8000-00000000000b");
    private static readonly Guid OriginContact = Guid.Parse("5a7b0000-0000-4000-8000-00000000000c");
    private static readonly Guid DestinationAddress = Guid.Parse("5a7b0000-0000-4000-8000-00000000000d");
    private static readonly Guid DestinationContact = Guid.Parse("5a7b0000-0000-4000-8000-00000000000e");
    private static readonly Guid Clerk = Guid.Parse("5a7b0000-0000-4000-8000-0000000000a1");
    private static readonly Guid Consultant = Guid.Parse("5a7b0000-0000-4000-8000-0000000000a2");
    private static readonly Guid Seller = Guid.Parse("5a7b0000-0000-4000-8000-0000000000a3");
    private static readonly Guid PriceList = Guid.Parse("5a7b0000-0000-4000-8000-0000000000b1");
    private static readonly Guid Euro = Guid.Parse("5a7b0000-0000-4000-8000-0000000000b2");
    private static readonly Guid Dollar = Guid.Parse("5a7b0000-0000-4000-8000-0000000000b3");
    private static readonly Guid Cleaner = Guid.Parse("5a7b0000-0000-4000-8000-0000000000b4");
    private static readonly Guid Switzerland = Guid.Parse("5a7b0000-0000-4000-8000-0000000000c1");
    private static readonly Guid Item = Guid.Parse("5a7b0000-0000-4000-8000-0000000000d1");
    private static readonly Guid Vat = Guid.Parse("5a7b0000-0000-4000-8000-0000000000d2");
    private static readonly Guid Shipping = Guid.Parse("5a7b0000-0000-4000-8000-0000000000e1");
    private static readonly Guid ShippingContact = Guid.Parse("5a7b0000-0000-4000-8000-0000000000e2");
    private static readonly Guid TemplateLine = Guid.Parse("5a7b0000-0000-4000-8000-0000000000f1");
    private static readonly Guid Agent = Guid.Parse("5a7b0000-0000-4000-8000-0000000000f2");

    // ---- Kopf ------------------------------------------------------------------------------------

    [Fact]
    public void Der_Kopf_traegt_Nummer_Version_Bereich_und_Kunde_der_Offerte()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot());

        handover.QuotationId.Should().Be(Offer);
        handover.QuotationNumber.Should().Be("26-0815");
        handover.Version.Should().Be(3);
        handover.DepartmentId.Should().Be(Department);
        handover.BranchId.Should().Be(Branch);
        handover.CustomerId.Should().Be(Customer, "der Auftrag nimmt ihn nur ohne Dossier als Debitor");
        handover.Title.Should().Be("Umzug Muster");
        handover.Language.Should().Be("fr");
    }

    [Fact]
    public void Adressen_und_Kontakte_wechseln_auf_die_Namen_des_Auftrags()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot());

        handover.CustomerAddressId.Should().Be(Address);
        handover.CustomerContactId.Should().Be(Contact);
        handover.AccountAddressId.Should().Be(InvoiceAddress);
        handover.AccountContactId.Should().Be(InvoiceContact);
        handover.BookingAgentAddressId.Should().Be(BookingAddress);
        handover.BookingAgentContactId.Should().Be(BookingContact);
        handover.OriginAgentAddressId.Should().Be(OriginAddress);
        handover.OriginAgentContactId.Should().Be(OriginContact);
        handover.DestinationAgentAddressId.Should().Be(DestinationAddress);
        handover.DestinationAgentContactId.Should().Be(DestinationContact);
        handover.CleaningCompanyAddressId.Should().Be(Cleaner);
        handover.CleaningStatusNumber.Should().Be(2);
    }

    [Fact]
    public void Die_drei_Zustaendigen_folgen_K_5()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot());

        handover.ResponsibleUserId.Should().Be(Clerk);
        handover.ExternalUserId.Should().Be(Consultant);
        handover.AccountManagerUserId.Should().Be(Seller);
        handover.Responsibles.Should().Be(new BusinessResponsibles(Clerk, Consultant, Seller));
    }

    [Fact]
    public void Kontaktangaben_gehen_auf_die_Felder_des_Auftrags_das_Fax_wird_Int_KST()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot());

        handover.Contact1.Should().Be("Anna Muster");
        handover.Contact2.Should().Be("Beat Muster");
        handover.Phone1.Should().Be("044 111 11 11");
        handover.Phone2.Should().Be("044 222 22 22");
        handover.Mobile.Should().Be("079 333 33 33");
        handover.InternalCostCenter.Should().Be("KST 4711");
        handover.Email.Should().Be("anna@muster.ch");
        handover.ReachableFrom.Should().Be(new TimeOnly(8, 0));
        handover.ReachableTo.Should().Be(new TimeOnly(17, 30));
        handover.ContactTypeNumber.Should().Be(4);
        handover.CustomerReference.Should().Be("Ref. 99");
        handover.IsVisitRequired.Should().BeTrue();
        handover.FirstContactDate.Should().Be(new DateOnly(2026, 10, 1));
        handover.SurveyDate.Should().Be(new DateOnly(2026, 10, 5));
    }

    [Fact]
    public void Preisliste_Waehrung_und_Kurs_werden_uebernommen_nicht_neu_gelesen()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot());

        handover.PriceListId.Should().Be(PriceList);
        handover.CurrencyId.Should().Be(Euro);
        handover.ExchangeRate.Should().Be(0.9375m);
        handover.PaymentTermNumber.Should().Be(30);
        handover.DeliveryTypeNumber.Should().Be(5);
        handover.IsFlatRate.Should().BeTrue();
        handover.FlatTotal.Should().Be(12_345.65m);
        handover.FlatTotalForeign.Should().Be(11_573.05m);
    }

    [Fact]
    public void Nur_die_erste_Rabattstufe_kommt_aus_der_Offerte()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot());

        handover.DiscountPercent.Should().Be(7.5m);
        handover.Discount2Percent.Should().Be(0m);
        handover.Discount3Percent.Should().Be(0m);
        handover.Discount4Percent.Should().Be(0m);
    }

    [Fact]
    public void Felder_die_die_Offerte_nicht_fuehrt_erhalten_ihre_Vorgabe()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot());

        handover.OrderTypeNumber.Should().Be(0);
        handover.ResponsiblePerson.Should().BeEmpty();
        handover.IsCashInvoice.Should().BeFalse();
    }

    [Fact]
    public void Die_sieben_Kopftexte_gehen_formatiert_und_unveraendert_hinueber()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot());

        handover.TextIntroduction.Should().Be("<p>Einleitung</p>");
        handover.TextOurServices.Should().Be("<p>Unsere Leistungen</p>");
        handover.TextYourServices.Should().Be("<p>Ihre Leistungen</p>");
        handover.TextSpecial.Should().Be("<p>Spezielles</p>");
        handover.TextRemarks.Should().Be("<p>Bemerkungen</p>");
        handover.TextClosing.Should().Be("<p>Schluss</p>");
        handover.TextFreight.Should().Be("<p>Fracht</p>");
        handover.InternalNotes.Should().Be("intern");
        handover.ObjectDescription.Should().Be("4½-Zimmer-Wohnung");
        handover.Volume.Should().Be("35 m³");
    }

    [Fact]
    public void Jedes_Feld_des_Kopfs_ist_belegt_ausser_den_Vorgaben_aus_2_7()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot());

        // Fehlt in der Zuordnung ein Feld (etwa ein neues Feld der Übergabe), bleibt es auf der Vorgabe.
        string[] fixedDefaults =
        [
            nameof(QuotationHandover.OrderTypeNumber),
            nameof(QuotationHandover.ResponsiblePerson),
            nameof(QuotationHandover.IsCashInvoice),
            nameof(QuotationHandover.Discount2Percent),
            nameof(QuotationHandover.Discount3Percent),
            nameof(QuotationHandover.Discount4Percent),
        ];
        DefaultProperties(handover).Should().BeEquivalentTo(fixedDefaults);
    }

    // ---- Etappen und Adressen -------------------------------------------------------------------

    [Fact]
    public void Etappen_behalten_Reihenfolge_und_Optionen_die_Zeiten_werden_Kunden_Zeiten()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot());

        handover.Tasks.Select(task => task.Number).Should().Equal(1, 2);
        var first = handover.Tasks[0];
        first.Name.Should().Be("Packen");
        first.Description.Should().Be("<p>Weitere Angaben</p>");
        first.IsOption.Should().BeFalse();
        first.DateFrom.Should().Be(new DateOnly(2026, 12, 1));
        first.DateTo.Should().Be(new DateOnly(2026, 12, 2));
        first.CustomerTimeFrom.Should().Be(new TimeOnly(7, 30));
        first.CustomerTimeTo.Should().Be(new TimeOnly(16, 0));
        first.DateTimeText.Should().Be("ab 7.30 Uhr");

        var option = handover.Tasks[1];
        option.IsOption.Should().BeTrue();
        option.DateFrom.Should().BeNull("das Datum ergänzt der Auftrag mit dem Auftragsdatum");
        option.CustomerTimeFrom.Should().BeNull();
        option.Addresses.Should().BeEmpty();
        option.Positions.Should().BeEmpty();
    }

    [Fact]
    public void Adressen_wechseln_auf_die_Namen_des_Auftrags()
    {
        var address = QuotationHandoverMapping.FromSnapshot(Snapshot()).Tasks[0].Addresses.Should().ContainSingle().Which;

        address.Should().Be(new QuotationHandoverAddress(
            SortOrder: 1,
            Kind: 2,
            Company: "Muster AG",
            Name: "Muster",
            FirstName: "Anna",
            Street: "Bahnhofstrasse 1",
            AddressLine2: "Postfach",
            Zip: "8001",
            City: "Zürich",
            CountryId: Switzerland,
            Phone1: "044 100 00 00",
            Phone2: "044 200 00 00",
            Mobile: "079 300 00 00",
            Floor: "3. OG",
            Distance: "20 m",
            Elevator: "ja",
            Remarks: "Hintereingang"));
    }

    // ---- Positionen -----------------------------------------------------------------------------

    [Fact]
    public void Positionen_tragen_die_Momentaufnahmen_der_Offerte_und_die_Periode_als_Faktor()
    {
        var position = QuotationHandoverMapping.FromSnapshot(Snapshot()).Tasks[0].Positions[0];

        position.ItemId.Should().Be(Item);
        position.ItemNumber.Should().Be("DL-100");
        position.ItemName.Should().Be("Équipe de déménagement");
        position.UnitNumber.Should().Be(3);
        position.IsDiscountAllowed.Should().BeTrue();
        position.IsFlatPrice.Should().BeFalse();
        position.VatCodeId.Should().Be(Vat);
        position.Quantity.Should().Be(3m);
        position.Factor.Should().Be(8.5m);
        position.UnitPrice.Should().Be(95m);
        position.UnitPriceForeign.Should().Be(89.06m);
        position.DiscountPercent.Should().Be(7.5m);
        position.GroupTypeNumber.Should().Be(2);
        position.IsWarehouseRent.Should().BeFalse();
        position.ToPositionItem().Should().Be(new OrderPositionItem(Item, "DL-100", "Équipe de déménagement", 3, 2, false, true, false, Vat));
    }

    [Fact]
    public void Die_Betraege_gehen_unveraendert_hinueber_auch_wenn_sie_nicht_aufgehen()
    {
        // Absichtlich nicht nachgerechnet (Netto − Rabatt ≠ Total): Der Auftrag übernimmt die Zeile wie sie ist.
        var position = QuotationHandoverMapping.FromSnapshot(Snapshot()).Tasks[0].Positions[0];

        position.NetAmount.Should().Be(2_422.50m);
        position.Discount1Amount.Should().Be(181.70m);
        position.Discount2Amount.Should().Be(1.01m);
        position.Discount3Amount.Should().Be(1.02m);
        position.Discount4Amount.Should().Be(1.03m);
        position.TotalAmount.Should().Be(2_240.85m);
        position.NetAmountForeign.Should().Be(2_271.04m);
        position.Discount1AmountForeign.Should().Be(170.33m);
        position.Discount2AmountForeign.Should().Be(2.01m);
        position.Discount3AmountForeign.Should().Be(2.02m);
        position.Discount4AmountForeign.Should().Be(2.03m);
        position.TotalAmountForeign.Should().Be(2_100.70m);
    }

    [Fact]
    public void Positionen_behalten_die_Reihenfolge_des_Snapshots()
    {
        var positions = QuotationHandoverMapping.FromSnapshot(Snapshot()).Tasks[0].Positions;

        positions.Select(position => position.ItemNumber).Should().Equal("DL-100", "VK-200", "LM-300");
    }

    [Theory]
    [InlineData(PriceLineKind.Other, 0, false)]
    [InlineData(PriceLineKind.Sales, 1, false)]
    [InlineData(PriceLineKind.Service, 2, false)]
    [InlineData(PriceLineKind.Rent, 3, false)]
    [InlineData(PriceLineKind.Fee, 4, false)]
    [InlineData(PriceLineKind.FlatNational, 6, false)]
    [InlineData(PriceLineKind.FlatInternational, 7, false)]
    [InlineData(PriceLineKind.WarehouseRent, 3, true)]
    public void Die_Art_der_Offerte_wird_Art_der_Artikelgruppe_Lagermiete_mit_Kennzeichen(PriceLineKind kind, int groupTypeNumber, bool isWarehouseRent)
    {
        var snapshot = Snapshot();
        var stage = snapshot.Stages[0] with { Positions = [Position(kind, "X-1")] };

        var position = QuotationHandoverMapping.FromSnapshot(snapshot with { Stages = [stage] }).Tasks[0].Positions.Should().ContainSingle().Which;

        position.GroupTypeNumber.Should().Be(groupTypeNumber);
        position.IsWarehouseRent.Should().Be(isWarehouseRent);
    }

    // ---- Verkehrsträger und Kalkulation ---------------------------------------------------------

    [Fact]
    public void Der_Verkehrstraeger_traegt_alle_aenderbaren_Angaben_mit_Collis_als_Stueckzahl()
    {
        var carrier = QuotationHandoverMapping.FromSnapshot(Snapshot()).Carriers.Should().ContainSingle().Which.Carrier;

        carrier.Should().Be(new OrderCarrierData
        {
            SortOrder = 1,
            CarrierTypeNumber = 2,
            ShippingAddressId = Shipping,
            ShippingContactId = ShippingContact,
            Duration = "30 Tage",
            VolumeM3 = 35m,
            VolumeCuft = 1_236m,
            WeightKg = 4_200m,
            WeightLbs = 9_259m,
            WeightCuft = 7m,
            PieceCount = 120,
            PickupDate = new DateOnly(2026, 12, 3),
            DeliveryDate = new DateOnly(2027, 1, 10),
            PackingDate = new DateOnly(2026, 12, 1),
            Airline = "LX",
            ShipName = "MSC Aurora",
            Awb = "724-1234",
            BillOfLadingNo = "BL-1",
            SealNo = "S-1",
            ContainerNo = "MSCU1234567",
            EtsDate = new DateOnly(2026, 12, 5),
            EtsCity = "Antwerpen",
            EtaDate = new DateOnly(2027, 1, 5),
            EtaCity = "New York",
            ChargeableWeightText = "9300",
            MotorVehicleText = "VW Golf",
            LiftvanCount = 4,
            SkyboxCount = 1,
        });
        DefaultProperties(carrier).Should().BeEmpty();
    }

    [Fact]
    public void Die_gesperrten_Werte_kommen_mit_den_Namen_des_Auftrags_der_Rest_bleibt_der_Altdaten_Uebernahme()
    {
        var values = QuotationHandoverMapping.FromSnapshot(Snapshot()).Carriers[0].Values;

        values.Description.Should().Be("Seefracht");
        values.AmountForeign.Should().Be(3_000m);
        values.Amount.Should().Be(3_200m);
        values.ProfitPercent.Should().Be(25m);
        values.ProfitAmount.Should().Be(800m);
        values.SellAmount.Should().Be(4_000m);
        values.IsPrint.Should().BeTrue();
        values.IsActive.Should().BeTrue();
        values.IsApproved.Should().BeTrue();
        DefaultProperties(values).Should().BeEquivalentTo(
            nameof(OrderCarrierQuotationValues.CurrencyId),
            nameof(OrderCarrierQuotationValues.SellPrice),
            nameof(OrderCarrierQuotationValues.VatCodeId),
            nameof(OrderCarrierQuotationValues.ActualQuantity),
            nameof(OrderCarrierQuotationValues.ActualAmount));
    }

    [Fact]
    public void Ohne_gemeinsame_Waehrung_ist_der_Fremdwaehrungsbetrag_0()
    {
        var snapshot = Snapshot();
        var carrier = snapshot.Carriers[0] with { CostAmountForeign = null };

        var values = QuotationHandoverMapping.FromSnapshot(snapshot with { Carriers = [carrier] }).Carriers[0].Values;

        values.AmountForeign.Should().Be(0m);
        values.Amount.Should().Be(3_200m);
    }

    [Fact]
    public void Die_Kalkulationszeilen_gehen_als_Abschrift_mit_Schemazeile_und_Reihenfolge_hinueber()
    {
        var lines = QuotationHandoverMapping.FromSnapshot(Snapshot()).Carriers[0].CalculationLines;

        lines.Select(line => line.SortOrder).Should().Equal(1, 2);
        lines[0].Should().Be(new OrderCarrierCalculationLineData
        {
            Kind = 0,
            TemplateLineId = TemplateLine,
            SortOrder = 1,
            Description = "Seefracht Antwerpen",
            AgentCustomerId = Agent,
            CurrencyId = Dollar,
            ExchangeRate = 0.8812m,
            CalcCode = "C",
            Quantity = 2m,
            PriceForeign = 1_500m,
            AmountForeign = 3_000m,
            Price = 1_321.80m,
            Amount = 2_643.60m,
            MarginPercent = 20m,
            MarginAmount = 528.72m,
            IsMarginPercentManual = true,
            IsMarginAmountManual = true,
            SalesPrice = 1_586.16m,
            SalesAmount = 3_172.32m,
            VatCodeId = Vat,
            VatRatePercent = 8.1m,
            VatAmount = 256.96m,
            ActualQuantity = 1m,
            ActualAmount = 1_400m,
            IsIncluded = true,
            CostSource = 1,
        });

        // Art 0 ist die Kostenzeile; jedes andere Feld trägt seinen Wert aus der Offerte.
        DefaultProperties(lines[0]).Should().Equal(nameof(OrderCarrierCalculationLineData.Kind));
    }

    [Fact]
    public void Eine_Kalkulationszeile_ohne_MwSt_Satz_traegt_0_und_Profit_und_Total_behalten_ihre_Art()
    {
        var lines = QuotationHandoverMapping.FromSnapshot(Snapshot()).Carriers[0].CalculationLines;

        lines[1].Kind.Should().Be(2);
        lines[1].VatRatePercent.Should().Be(0m);
        lines[1].TemplateLineId.Should().BeNull();
        lines[1].CostSource.Should().Be(0);
        lines[1].IsIncluded.Should().BeFalse();
    }

    // ---- Grenzfälle -----------------------------------------------------------------------------

    [Fact]
    public void Eine_Offerte_ohne_Etappen_und_Verkehrstraeger_ergibt_leere_Listen()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot() with { Stages = [], Carriers = [] });

        handover.Tasks.Should().BeEmpty();
        handover.Carriers.Should().BeEmpty();
    }

    [Fact]
    public void Eine_Offerte_ohne_Fremdwaehrung_und_ohne_Zustaendige_bleibt_leer()
    {
        var handover = QuotationHandoverMapping.FromSnapshot(Snapshot() with
        {
            CurrencyId = null,
            ExchangeRate = 1m,
            BranchId = null,
            CustomerId = null,
            Responsibles = new BusinessResponsibles(null, null, null),
        });

        handover.CurrencyId.Should().BeNull();
        handover.ExchangeRate.Should().Be(1m);
        handover.BranchId.Should().BeNull();
        handover.CustomerId.Should().BeNull();
        handover.ResponsibleUserId.Should().BeNull();
        handover.ExternalUserId.Should().BeNull();
        handover.AccountManagerUserId.Should().BeNull();
    }

    [Fact]
    public void Eine_Abschrift_aus_Altdaten_wird_ebenso_unveraendert_uebernommen()
    {
        var current = QuotationHandoverMapping.FromSnapshot(Snapshot());
        var legacy = QuotationHandoverMapping.FromSnapshot(Snapshot() with { IsLegacySnapshot = true });

        legacy.Tasks[0].Positions.Should().Equal(current.Tasks[0].Positions);
        legacy.Carriers[0].CalculationLines.Should().Equal(current.Carriers[0].CalculationLines);
    }

    [Fact]
    public void Ohne_Snapshot_bricht_die_Zuordnung_ab()
    {
        var act = () => QuotationHandoverMapping.FromSnapshot(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    // ---- Testdaten ------------------------------------------------------------------------------

    /// <summary>Namen der öffentlichen Eigenschaften, die ihre Vorgabe tragen (0, leer, <c>false</c>, <c>null</c>).</summary>
    private static string[] DefaultProperties(object value) =>
        value.GetType()
            .GetProperties()
            .Where(property => property.GetIndexParameters().Length == 0 && property.CanWrite)
            .Where(property => IsDefault(property.GetValue(value)))
            .Select(property => property.Name)
            .ToArray();

    private static bool IsDefault(object? value) => value switch
    {
        null => true,
        string text => text.Length == 0,
        bool flag => !flag,
        int number => number == 0,
        decimal amount => amount == 0m,
        Guid id => id == Guid.Empty,
        System.Collections.ICollection list => list.Count == 0,
        _ => false,
    };

    /// <summary>Eine Offerte, in der jedes Feld einen eigenen, von der Vorgabe verschiedenen Wert trägt.</summary>
    private static OfferSnapshotDto Snapshot() => new()
    {
        OfferId = Offer,
        Number = "26-0815",
        EditionNumber = 3,
        Language = "fr",
        OfferDate = new DateOnly(2026, 11, 2),
        StatusNumber = 3,
        DepartmentId = Department,
        BranchId = Branch,
        Title = "Umzug Muster",
        Reference = "Ref. 99",
        CustomerId = Customer,
        AddressId = Address,
        ContactId = Contact,
        InvoiceAddressId = InvoiceAddress,
        InvoiceContactId = InvoiceContact,
        BookingAgentAddressId = BookingAddress,
        BookingAgentContactId = BookingContact,
        OriginAgentAddressId = OriginAddress,
        OriginAgentContactId = OriginContact,
        DestinationAgentAddressId = DestinationAddress,
        DestinationAgentContactId = DestinationContact,
        Responsibles = new BusinessResponsibles(Clerk, Consultant, Seller),
        FirstContactDate = new DateOnly(2026, 10, 1),
        IsSurveyRequired = true,
        SurveyDate = new DateOnly(2026, 10, 5),
        ContactPerson1 = "Anna Muster",
        ContactPerson2 = "Beat Muster",
        ContactPhone1 = "044 111 11 11",
        ContactPhone2 = "044 222 22 22",
        ContactMobile = "079 333 33 33",
        ContactFax = "KST 4711",
        ContactEmail = "anna@muster.ch",
        ReachableFrom = new TimeOnly(8, 0),
        ReachableTo = new TimeOnly(17, 30),
        ContactTypeNumber = 4,
        DeliveryTypeNumber = 5,
        PaymentTermNumber = 30,
        PriceListId = PriceList,
        CurrencyId = Euro,
        ExchangeRate = 0.9375m,
        IsFlatRate = true,
        FlatTotal = 12_345.65m,
        FlatTotalForeign = 11_573.05m,
        DiscountPercent = 7.5m,
        IntroText = "<p>Einleitung</p>",
        OurServicesText = "<p>Unsere Leistungen</p>",
        YourServicesText = "<p>Ihre Leistungen</p>",
        SpecialText = "<p>Spezielles</p>",
        RemarksText = "<p>Bemerkungen</p>",
        ClosingText = "<p>Schluss</p>",
        FreightText = "<p>Fracht</p>",
        InternalNotes = "intern",
        VolumeText = "35 m³",
        ObjectText = "4½-Zimmer-Wohnung",
        CleaningCompanyAddressId = Cleaner,
        CleaningStatusNumber = 2,
        IsLegacySnapshot = false,
        Stages =
        [
            new OfferSnapshotStage(
                Guid.Parse("5a7b0000-0000-4000-8000-000000000101"),
                1,
                "Packen",
                "<p>Weitere Angaben</p>",
                false,
                new DateOnly(2026, 12, 1),
                new DateOnly(2026, 12, 2),
                new TimeOnly(7, 30),
                new TimeOnly(16, 0),
                "ab 7.30 Uhr",
                [
                    new OfferSnapshotAddress(1, 2, "Muster AG", "Muster", "Anna", "Bahnhofstrasse 1", "Postfach", "8001", "Zürich", Switzerland,
                        "044 100 00 00", "044 200 00 00", "079 300 00 00", "3. OG", "20 m", "ja", "Hintereingang"),
                ],
                [
                    new OfferSnapshotPosition(
                        SortOrder: 1,
                        Kind: PriceLineKind.Service,
                        ItemId: Item,
                        ItemNumber: "DL-100",
                        ItemName: "Équipe de déménagement",
                        UnitNumber: 3,
                        IsDiscountAllowed: true,
                        IsFlatPrice: false,
                        VatCodeId: Vat,
                        Quantity: 3m,
                        Period: 8.5m,
                        UnitPrice: 95m,
                        UnitPriceForeign: 89.06m,
                        DiscountPercent: 7.5m,
                        Home: new PriceAmounts(2_422.50m, 181.70m, 1.01m, 1.02m, 1.03m, 2_240.85m),
                        Foreign: new PriceAmounts(2_271.04m, 170.33m, 2.01m, 2.02m, 2.03m, 2_100.70m)),
                    Position(PriceLineKind.Sales, "VK-200"),
                    Position(PriceLineKind.WarehouseRent, "LM-300"),
                ]),
            new OfferSnapshotStage(
                Guid.Parse("5a7b0000-0000-4000-8000-000000000102"),
                2,
                "Option Reinigung",
                string.Empty,
                true,
                null,
                null,
                null,
                null,
                string.Empty,
                [],
                []),
        ],
        Carriers =
        [
            new OfferSnapshotCarrier
            {
                CarrierId = Guid.Parse("5a7b0000-0000-4000-8000-000000000201"),
                SortOrder = 1,
                CarrierTypeNumber = 2,
                Description = "Seefracht",
                ShippingAddressId = Shipping,
                ShippingContactId = ShippingContact,
                Duration = "30 Tage",
                VolumeM3 = 35m,
                VolumeCuft = 1_236m,
                WeightCuft = 7m,
                WeightKg = 4_200m,
                WeightLbs = 9_259m,
                CollisCount = 120,
                PickupDate = new DateOnly(2026, 12, 3),
                DeliveryDate = new DateOnly(2027, 1, 10),
                PackingDate = new DateOnly(2026, 12, 1),
                Airline = "LX",
                ShipName = "MSC Aurora",
                Awb = "724-1234",
                BillOfLadingNo = "BL-1",
                SealNo = "S-1",
                ContainerNo = "MSCU1234567",
                EtsDate = new DateOnly(2026, 12, 5),
                EtsCity = "Antwerpen",
                EtaDate = new DateOnly(2027, 1, 5),
                EtaCity = "New York",
                ChargeableWeightText = "9300",
                MotorVehicleText = "VW Golf",
                LiftvanCount = 4,
                SkyboxCount = 1,
                IsPrint = true,
                IsActive = true,
                IsApproved = true,
                CostAmountForeign = 3_000m,
                CostAmount = 3_200m,
                MarginPercent = 25m,
                MarginAmount = 800m,
                SalesAmount = 4_000m,
                ExtrasSalesAmount = 150m,
                VatAmount = 336m,
                Lines =
                [
                    new OfferSnapshotCalculationLine
                    {
                        Kind = 0,
                        TemplateLineId = TemplateLine,
                        SortOrder = 1,
                        Description = "Seefracht Antwerpen",
                        AgentCustomerId = Agent,
                        CurrencyId = Dollar,
                        ExchangeRate = 0.8812m,
                        CalcCode = "C",
                        Quantity = 2m,
                        PriceForeign = 1_500m,
                        AmountForeign = 3_000m,
                        Price = 1_321.80m,
                        Amount = 2_643.60m,
                        MarginPercent = 20m,
                        MarginAmount = 528.72m,
                        IsMarginPercentManual = true,
                        IsMarginAmountManual = true,
                        SalesPrice = 1_586.16m,
                        SalesAmount = 3_172.32m,
                        VatCodeId = Vat,
                        VatRatePercent = 8.1m,
                        VatAmount = 256.96m,
                        ActualQuantity = 1m,
                        ActualAmount = 1_400m,
                        IsIncluded = true,
                        CostSource = 1,
                    },
                    new OfferSnapshotCalculationLine
                    {
                        Kind = 2,
                        TemplateLineId = null,
                        SortOrder = 2,
                        Description = "Total",
                        AgentCustomerId = null,
                        CurrencyId = null,
                        ExchangeRate = 1m,
                        CalcCode = string.Empty,
                        Quantity = 0m,
                        PriceForeign = 0m,
                        AmountForeign = 0m,
                        Price = 0m,
                        Amount = 2_643.60m,
                        MarginPercent = 0m,
                        MarginAmount = 0m,
                        IsMarginPercentManual = false,
                        IsMarginAmountManual = false,
                        SalesPrice = 0m,
                        SalesAmount = 3_172.32m,
                        VatCodeId = null,
                        VatRatePercent = null,
                        VatAmount = 0m,
                        ActualQuantity = 0m,
                        ActualAmount = 0m,
                        IsIncluded = false,
                        CostSource = 0,
                    },
                ],
            },
        ],
    };

    private static OfferSnapshotPosition Position(PriceLineKind kind, string itemNumber) =>
        new(
            SortOrder: 2,
            Kind: kind,
            ItemId: Item,
            ItemNumber: itemNumber,
            ItemName: "Artikel " + itemNumber,
            UnitNumber: 1,
            IsDiscountAllowed: false,
            IsFlatPrice: true,
            VatCodeId: null,
            Quantity: 1m,
            Period: 1m,
            UnitPrice: 10m,
            UnitPriceForeign: 9.38m,
            DiscountPercent: 0m,
            Home: new PriceAmounts(10m, 0m, 0m, 0m, 0m, 10m),
            Foreign: new PriceAmounts(9.38m, 0m, 0m, 0m, 0m, 9.38m));
}
