using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Domain;

/// <summary>Regeln «fakturierbar», Menge und Dokumentennummer (Entwurf 4.3, 4.4): Pflichtfälle TR-11 und TR-12.</summary>
public sealed class InvoiceBillingRulesTests
{
    private static readonly InvoiceBillingOptions Defaults = InvoiceBillingOptions.Default;

    [Theory]
    [InlineData(PriceLineKind.Sales, 20, false)]
    [InlineData(PriceLineKind.Sales, 21, true)]
    [InlineData(PriceLineKind.Service, 15, true)]
    [InlineData(PriceLineKind.WarehouseRent, 15, true)]
    [InlineData(PriceLineKind.Rent, 15, false)]
    [InlineData(PriceLineKind.Rent, 21, true)]
    [InlineData(PriceLineKind.Service, 14, false)]
    [InlineData(PriceLineKind.Service, 34, true)]
    [InlineData(PriceLineKind.Service, 35, false)]
    [InlineData(PriceLineKind.Sales, 35, false)]
    [InlineData(PriceLineKind.Fee, 45, false)]
    [InlineData(PriceLineKind.Service, 99, false)]
    [InlineData(PriceLineKind.Sales, 99, false)]
    public void TR11_Fakturierbar_nach_Art_und_Status(PriceLineKind kind, int status, bool expected)
    {
        InvoiceBillingRules.IsBillable(kind, status, Defaults).Should().Be(expected);
    }

    [Fact]
    public void F15_Liste_und_Vorschlag_verwenden_dieselbe_Untergrenze_und_sie_ist_einstellbar()
    {
        var untilWarehouse = new InvoiceBillingOptions(SalesBillableFromStatus: 15, RentBillableFromStatus: 15, SalesUseDeliveredQuantity: false);

        InvoiceBillingRules.IsBillable(PriceLineKind.Sales, 15, untilWarehouse).Should().BeTrue();
        InvoiceBillingRules.IsBillable(PriceLineKind.Rent, 15, untilWarehouse).Should().BeTrue();
        InvoiceBillingRules.FromStatus(PriceLineKind.Sales, Defaults).Should().Be(21);
        InvoiceBillingRules.FromStatus(PriceLineKind.Rent, Defaults).Should().Be(21);
        InvoiceBillingRules.FromStatus(PriceLineKind.WarehouseRent, Defaults).Should().Be(15);
        InvoiceBillingRules.FromStatus(PriceLineKind.Other, Defaults).Should().Be(15);
    }

    [Theory]
    [InlineData(PriceLineKind.Sales, 5, 3, 3)]
    [InlineData(PriceLineKind.Sales, 5, 0, 0)]
    [InlineData(PriceLineKind.Service, 5, 0, 5)]
    [InlineData(PriceLineKind.Service, 5, 2, 2)]
    public void TR12_Menge_des_Vorschlags(PriceLineKind kind, int quantity, int delivered, int expected)
    {
        InvoiceBillingRules.Quantity(kind, quantity, delivered, Defaults).Should().Be(expected);
    }

    [Fact]
    public void Ohne_Lager_gilt_fuer_Verkauf_die_bestellte_Menge_wenn_nichts_geliefert_ist()
    {
        var untilWarehouse = Defaults with { SalesUseDeliveredQuantity = false };

        InvoiceBillingRules.Quantity(PriceLineKind.Sales, 5m, 0m, untilWarehouse).Should().Be(5m);
        InvoiceBillingRules.Quantity(PriceLineKind.Sales, 5m, 3m, untilWarehouse).Should().Be(3m);
    }

    [Fact]
    public void R13_Dokumentennummer_aus_den_Arten_der_Positionen()
    {
        InvoiceBillingRules.DocumentLabel([PriceLineKind.Service], 3).Should().Be("A3");
        InvoiceBillingRules.DocumentLabel([PriceLineKind.Sales, PriceLineKind.Rent, PriceLineKind.WarehouseRent], 3).Should().Be("M3");
        InvoiceBillingRules.DocumentLabel([PriceLineKind.Fee], 3).Should().Be("3");
        InvoiceBillingRules.DocumentLabel([PriceLineKind.Fee, PriceLineKind.Sales, PriceLineKind.Service, PriceLineKind.Service], 12).Should().Be("A12, M12, 12");
        InvoiceBillingRules.DocumentLabel([], 7).Should().Be("7");
    }
}

/// <summary>Statusregeln (Entwurf 3.7, R-70) und Einstellungen (8.6).</summary>
public sealed class InvoiceStatusRulesTests
{
    [Theory]
    [InlineData(35, true, true, false)]
    [InlineData(40, false, false, true)]
    [InlineData(45, false, false, true)]
    public void R70_F10_Nur_der_Entwurf_ist_aenderbar_und_loeschbar(int status, bool canEdit, bool canDelete, bool isLocked)
    {
        InvoiceStatusRules.CanEdit(status).Should().Be(canEdit);
        InvoiceStatusRules.CanDelete(status).Should().Be(canDelete);
        InvoiceStatusRules.IsLocked(status).Should().Be(isLocked);
    }

    [Fact]
    public void Die_Statuswerte_sind_die_des_Originals()
    {
        (InvoiceStatus.Draft, InvoiceStatus.LegacyClosed, InvoiceStatus.Final).Should().Be((35, 40, 45));
        ((int)InvoiceKind.Invoice, (int)InvoiceKind.CreditNote).Should().Be((1, 2));
        ((int)PaymentSlipKind.None, (int)PaymentSlipKind.LegacyEsr, (int)PaymentSlipKind.Qr).Should().Be((0, 1, 2));
        ((int)LedgerExportState.NotRequired, (int)LedgerExportState.Pending, (int)LedgerExportState.Exported, (int)LedgerExportState.Failed, (int)LedgerExportState.LegacyAssumed)
            .Should().Be((0, 1, 2, 3, 9));
    }
}

/// <summary>Einstellungen und Rechte (Entwurf 3.8, 8.6): Vorgaben und die Ablösung fest eingebauter Werte (F-13, F-14).</summary>
public sealed class InvoiceSettingsTests
{
    [Fact]
    public void Die_Vorgaben_entsprechen_dem_Entwurf()
    {
        var settings = InvoiceSettings.Default;

        settings.SalesBillableFromStatus.Should().Be(21);
        settings.RentBillableFromStatus.Should().Be(21);
        settings.SalesUseDeliveredQuantity.Should().BeTrue();
        settings.AdvanceAccountNumbers.Should().BeEmpty();
        settings.InternalVatCodeId.Should().BeNull();
        settings.CreditNotePaymentTermNumber.Should().Be(8);
        settings.PaymentTermByDepartmentNumber.Should().BeEmpty();
        settings.DefaultItemNumbersByDepartmentNumber.Should().BeEmpty();
        settings.MailDeliveryTypeNumbers.Should().BeEmpty();
        settings.ProfitAccountFrom.Should().Be(3000);
        settings.LedgerExportEnabled.Should().BeTrue();
        settings.BillingOptions.Should().Be(InvoiceBillingOptions.Default);
        InvoiceMailSettings.Default.SendAsClerk.Should().BeFalse();
        InvoiceSettings.SectionName.Should().Be("Helios:Invoice");
        InvoiceMailSettings.SectionName.Should().Be("Helios:Invoice:Mail");
    }

    [Fact]
    public void F13_Akontokonten_sind_eine_Einstellung_an_einer_Stelle()
    {
        var settings = new InvoiceSettings { AdvanceAccountNumbers = ["9100", " 9150 "] };

        settings.IsAdvanceAccount("9100").Should().BeTrue();
        settings.IsAdvanceAccount(" 9150").Should().BeTrue();
        settings.IsAdvanceAccount("3400").Should().BeFalse();
        settings.IsAdvanceAccount(string.Empty).Should().BeFalse();
        InvoiceSettings.Default.IsAdvanceAccount("9100").Should().BeFalse("ohne Einstellung ist kein Konto ein Akontokonto");
    }

    [Fact]
    public void F14_Zahlungskondition_Standardartikel_und_Versandart_je_Bereich_sind_Einstellungen()
    {
        var settings = new InvoiceSettings
        {
            PaymentTermByDepartmentNumber = new Dictionary<int, int> { [150] = 3, [160] = 0 },
            DefaultItemNumbersByDepartmentNumber = new Dictionary<int, string[]> { [150] = ["A-1", "A-2"] },
            MailDeliveryTypeNumbers = [4],
            SalesBillableFromStatus = 15,
            RentBillableFromStatus = 15,
            SalesUseDeliveredQuantity = false,
        };

        settings.PaymentTermFor(150).Should().Be(3);
        settings.PaymentTermFor(160).Should().BeNull("0 ist keine Zahlungskondition");
        settings.PaymentTermFor(170).Should().BeNull();
        settings.DefaultItemNumbersFor(150).Should().Equal("A-1", "A-2");
        settings.DefaultItemNumbersFor(170).Should().BeEmpty();
        settings.IsMailDeliveryType(4).Should().BeTrue();
        settings.IsMailDeliveryType(1).Should().BeFalse();
        settings.BillingOptions.Should().Be(new InvoiceBillingOptions(15, 15, false));
    }

    [Fact]
    public void Die_Rechte_folgen_den_Menueschluesseln()
    {
        InvoicePermissions.View.Should().Be("invoice.invoices.view");
        InvoicePermissions.Edit.Should().Be("invoice.invoices.edit");
        InvoicePermissions.Delete.Should().Be("invoice.invoices.delete");
        InvoicePermissions.SeriesView.Should().Be("invoice.series.view");
        InvoicePermissions.SeriesEdit.Should().Be("invoice.series.edit");
        InvoicePermissions.Administrator.Should().Be("system.administrator");
    }

    [Fact]
    public void Fehler_tragen_den_Regelnamen_fuer_die_Oberflaeche()
    {
        var error = InvoiceErrors.NotEditable();

        error.Metadata.Should().ContainKey("rule").WhoseValue.Should().Be(InvoiceRules.NotEditable);
        InvoiceErrors.DossierInvalid().Message.Should().Be("Kein gültiges oder aktives Gutschrifts-Dossier!");
        InvoiceErrors.TargetDossierInvalid().Message.Should().Be("Kein gültiges oder aktives Belastungs-Dossier!");
        InvoiceErrors.FromObstacles([new InvoiceFinalizeObstacle(InvoiceRules.NoLines, "x")]).Should().ContainSingle()
            .Which.Metadata["rule"].Should().Be(InvoiceRules.NoLines);
    }
}
