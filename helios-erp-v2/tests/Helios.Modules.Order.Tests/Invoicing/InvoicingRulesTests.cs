using FluentAssertions;
using Helios.Modules.Order.Application.Integration;
using Helios.Modules.Order.Application.Integration.Invoicing;

namespace Helios.Modules.Order.Tests.Invoicing;

/// <summary>
/// Reine Regeln zwischen Auftrag und Rechnung (Entwurf Rechnung R-11, R-16, R-73) und die Aufteilung
/// der rückgemeldeten Stunden in Menge und Stunden je Einheit.
/// </summary>
public sealed class InvoicingRulesTests
{
    private static readonly BillingThresholds Original = BillingThresholds.Original;

    [Theory]
    // Verkauf (1): ab 21 bis 34.
    [InlineData(1, false, 15, false)]
    [InlineData(1, false, 20, false)]
    [InlineData(1, false, 21, true)]
    [InlineData(1, false, 34, true)]
    [InlineData(1, false, 35, false)]
    // Miete (3) ohne Lagermiete: ab 21; Lagermiete: ab 15.
    [InlineData(3, false, 15, false)]
    [InlineData(3, false, 21, true)]
    [InlineData(3, true, 15, true)]
    // Alle übrigen Arten: ab 15.
    [InlineData(2, false, 14, false)]
    [InlineData(2, false, 15, true)]
    [InlineData(4, false, 30, true)]
    [InlineData(9, false, 34, true)]
    // R-16: ab 35 nie, auch nicht «als fakturiert markiert».
    [InlineData(2, false, 45, false)]
    [InlineData(2, false, 99, false)]
    public void Fakturierbar_ist_ein_Status_von_der_Untergrenze_der_Art_bis_34(int groupType, bool isWarehouseRent, int status, bool expected)
    {
        InvoicingRules.IsBillable(groupType, isWarehouseRent, status, Original).Should().Be(expected);
    }

    [Fact]
    public void Die_Untergrenzen_von_Verkauf_und_Miete_sind_Einstellungen()
    {
        var withoutWarehouse = new BillingThresholds(15, 15);

        InvoicingRules.IsBillable(1, false, 15, withoutWarehouse).Should().BeTrue("ohne Lager erreicht keine Position 21 (Entwurf 8.6)");
        InvoicingRules.IsBillable(3, false, 15, withoutWarehouse).Should().BeTrue();
        InvoicingRules.BillableFrom(1, false, Original).Should().Be(21);
        InvoicingRules.BillableFrom(3, true, Original).Should().Be(15);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(34, 34, true)]
    [InlineData(35, 21, false)]
    [InlineData(21, -1, false)]
    public void Untergrenzen_liegen_zwischen_0_und_34(int sales, int rent, bool expected)
    {
        InvoicingRules.AreValid(new BillingThresholds(sales, rent)).Should().Be(expected);
        InvoicingRules.AreValid(null).Should().BeFalse();
    }

    [Theory]
    // Eine Position auf einer Rechnung hebt den Kopf mindestens auf ihren Status.
    [InlineData(30, 35, 35)]
    [InlineData(35, 45, 45)]
    [InlineData(45, 35, 45)]
    [InlineData(15, 35, 35)]
    // Keine Position mehr auf einer Rechnung: aus 35 bis 45 zurück auf 30, sonst unverändert.
    [InlineData(35, null, 30)]
    [InlineData(45, null, 30)]
    [InlineData(30, null, 30)]
    [InlineData(25, null, 25)]
    [InlineData(15, null, 15)]
    public void Der_Kopf_folgt_dem_hoechsten_Status_seiner_Positionen_R_73(int current, int? highest, int expected)
    {
        InvoicingRules.HeadStatus(current, highest).Should().Be(expected);
    }

    [Theory]
    [InlineData(35, 30)]
    [InlineData(40, 30)]
    [InlineData(45, 30)]
    [InlineData(99, 99)]
    [InlineData(21, 21)]
    public void Freigeben_setzt_nur_die_Stufen_der_Rechnung_auf_30(int status, int expected)
    {
        InvoicingRules.ReleasedStatus(status).Should().Be(expected);
    }

    [Theory]
    // Geht ohne Rest auf: Anzahl × Stunden je Einheit.
    [InlineData(3, 24.00, 3, 8.00)]
    [InlineData(2, 9.50, 2, 4.75)]
    [InlineData(1, 7.25, 1, 7.25)]
    // Geht nicht auf zwei Stellen auf: 1 × Summe, damit kein Rest aus der Rundung entsteht.
    [InlineData(3, 25.00, 1, 25.00)]
    [InlineData(3, 0.01, 1, 0.01)]
    // Ohne Ist-Zeilen nichts.
    [InlineData(0, 0.00, 0, 0.00)]
    public void Menge_mal_Stunden_ergibt_immer_genau_die_rueckgemeldeten_Stunden(int rows, double hours, double quantity, double perUnit)
    {
        var (actualQuantity, actualPerUnit) = ReportedHoursRules.Split(rows, (decimal)hours);

        actualQuantity.Should().Be((decimal)quantity);
        actualPerUnit.Should().Be((decimal)perUnit);
        (actualQuantity * actualPerUnit).Should().Be((decimal)hours);
    }
}
