using FluentAssertions;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Invoice.Tests.Domain;

/// <summary>
/// Zahlungsreferenz und Inhalt des QR-Codes (Entwurf 4.11, 4.18): Pflichtfälle TR-07 bis TR-09 und die
/// Berichtigungen F-19 und F-20. Alle Nummern und Konten sind erfunden.
/// </summary>
public sealed class PaymentReferenceTests
{
    [Fact]
    public void TR07_Pruefziffer_Modulo_10_rekursiv()
    {
        PaymentReference.Mod10Recursive("21000000000313947143000901").Should().Be(7);
        PaymentReference.Mod10Recursive("21 00000 00003 13947 14300 0901").Should().Be(7, "Leerzeichen werden übergangen");
        PaymentReference.Mod10Recursive(string.Empty).Should().Be(0);
    }

    [Fact]
    public void TR07_QR_Referenz_enthaelt_Bank_Rechnungsnummer_Kundennummer_und_Pruefziffer()
    {
        var result = PaymentReference.BuildQrr("123456", 1256965, 20000001, null, false);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("123456000125696500200000017");
        result.Value.Should().HaveLength(27);
        result.Value[6..16].Should().Be("0001256965", "Rechnungsnummer, 10 Stellen");
        result.Value[16..26].Should().Be("0020000001", "Kundennummer, 10 Stellen");
        PaymentReference.IsValidQrr(result.Value).Should().BeTrue();
    }

    [Fact]
    public void TR07_Ohne_Kundennummer_stehen_zehn_Nullen_vor_der_Rechnungsnummer()
    {
        var result = PaymentReference.BuildQrr("123456", 1256965, 20000001, null, true);

        result.Value.Should().Be("123456000000000000012569658");
        PaymentReference.IsValidQrr(result.Value).Should().BeTrue();
    }

    [Fact]
    public void TR08_F19_Vorsatz_mit_langer_Kundennummer_wird_abgelehnt_statt_eine_zu_lange_Referenz_zu_bilden()
    {
        var result = PaymentReference.BuildQrr("123456", 1256965, 20000001, "9", false);

        result.IsFailed.Should().BeTrue();
        result.Error.Should().Be("Referenz hat nicht 27 Stellen");
        result.Errors.Should().Equal("Referenz hat nicht 27 Stellen");
        var read = () => result.Value;
        read.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Vorsatz_mit_siebenstelliger_Kundennummer_ergibt_27_Stellen()
    {
        var result = PaymentReference.BuildQrr("123456", 1256965, 1234567, "9", false);

        result.IsSuccess.Should().BeTrue();
        result.Value[16..26].Should().Be("0091234567");
        PaymentReference.IsValidQrr(result.Value).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    public void Ohne_ESR_Kundennummer_der_Bank_beginnt_die_Referenz_mit_sechs_Nullen(string? esrCustomerId)
    {
        var result = PaymentReference.BuildQrr(esrCustomerId, 42, 7, null, false);

        result.Value.Should().StartWith("000000" + "0000000042" + "0000000007");
    }

    [Theory]
    [InlineData("1234567", 1, 1)]
    [InlineData("12A456", 1, 1)]
    [InlineData("123456", 0, 1)]
    [InlineData("123456", 12345678901, 1)]
    [InlineData("123456", 1, -1)]
    public void Ungueltige_Teile_ergeben_einen_Fehler_und_nie_eine_falsche_Referenz(string esr, long invoiceNumber, long customerNumber)
    {
        var result = PaymentReference.BuildQrr(esr, invoiceNumber, customerNumber, null, false);

        result.IsFailed.Should().BeTrue();
        result.ValueOrDefault.Should().BeEmpty();
        result.Error.Should().NotBeEmpty();
    }

    [Fact]
    public void TR09_F20_SCOR_nach_ISO_11649()
    {
        var reference = PaymentReference.BuildScor("000123", 1256965);

        reference.Should().Be("RF6000012300000001256965", "Rest 38, Prüfziffern 60");
        PaymentReference.IsValidScor(reference).Should().BeTrue();
        PaymentReference.IsValidScor("RF6100012300000001256965").Should().BeFalse();
        PaymentReference.IsValidQrr(reference).Should().BeFalse();
    }

    [Fact]
    public void SCOR_lehnt_fremde_Zeichen_und_zu_lange_Kennungen_ab()
    {
        var withSign = () => PaymentReference.BuildScor("12-3", 1);
        var tooLong = () => PaymentReference.BuildScor("12345678", 1);
        var withoutNumber = () => PaymentReference.BuildScor("123", 0);

        withSign.Should().Throw<ArgumentException>();
        tooLong.Should().Throw<ArgumentException>();
        withoutNumber.Should().Throw<ArgumentException>();
        PaymentReference.IsValidScor(PaymentReference.BuildScor("ab12", 77)).Should().BeTrue("Buchstaben zählen als 10 bis 35");
    }

    [Theory]
    [InlineData("123456000125696500200000018")]
    [InlineData("12345600012569650020000001")]
    [InlineData("12345600012569650020000001X")]
    [InlineData("")]
    [InlineData(null)]
    public void Eine_QR_Referenz_mit_falscher_Pruefziffer_oder_Laenge_ist_ungueltig(string? reference)
    {
        PaymentReference.IsValidQrr(reference).Should().BeFalse();
    }

    [Fact]
    public void R66_F20_Darstellung_in_Gruppen()
    {
        const string qrr = "123456000125696500200000017";

        PaymentReference.Format(qrr, PaymentReferenceType.Qrr).Should().Be("12 34560 00125 69650 02000 00017", "ohne Angabe 2 + 5 × 5");
        PaymentReference.Format(qrr, PaymentReferenceType.Qrr, 0).Should().Be("12 34560 00125 69650 02000 00017", "eine Bank ohne Gruppierung druckte im Original eine leere Referenz");
        PaymentReference.Format(qrr, PaymentReferenceType.Qrr, 9).Should().Be("123456000 125696500 200000017");
        PaymentReference.Format("12 34560 00125 69650 02000 00017", PaymentReferenceType.Qrr).Should().Be("12 34560 00125 69650 02000 00017");
        PaymentReference.Format("RF6000012300000001256965", PaymentReferenceType.Scor).Should().Be("RF60 0001 2300 0000 0125 6965");
        PaymentReference.Format("RF18539007547034", PaymentReferenceType.Scor).Should().Be("RF18 5390 0754 7034");
        PaymentReference.Format("abc", PaymentReferenceType.None).Should().Be("abc");
        PaymentReference.Format(null, PaymentReferenceType.Qrr).Should().BeEmpty();
    }
}

/// <summary>
/// Abstimmung mit dem Druckbaustein des Zahlteils (Paket R3, <see cref="PrintPaymentSlipRules"/>):
/// Was die Rechnung als Referenz bildet und für gültig hält, druckt der Zahlteil, und umgekehrt.
/// </summary>
public sealed class PaymentReferenceAgreesWithPaymentSlipTests
{
    [Theory]
    [InlineData("123456", 1256965L, 20000001L, null, false)]
    [InlineData("123456", 1256965L, 20000001L, null, true)]
    [InlineData("123456", 1256965L, 1234567L, "9", false)]
    [InlineData(null, 1L, 0L, null, false)]
    [InlineData("999999", 9999999999L, 9999999999L, null, false)]
    [InlineData("000001", 42L, 7L, "1", false)]
    public void Jede_gebildete_QR_Referenz_gilt_auch_im_Zahlteil(string? esr, long invoiceNumber, long customerNumber, string? prefix, bool omitCustomer)
    {
        var result = PaymentReference.BuildQrr(esr, invoiceNumber, customerNumber, prefix, omitCustomer);

        result.IsSuccess.Should().BeTrue(result.Error);
        PrintPaymentSlipRules.IsValidQrReference(result.Value).Should().BeTrue();
        PrintPaymentSlipRules.Mod10Recursive(result.Value[..^1]).Should().Be(PaymentReference.Mod10Recursive(result.Value[..^1]));
        PrintPaymentSlipRules.FormatReference(PrintPaymentSlipRules.QrReference, result.Value)
            .Should().Be(PaymentReference.Format(result.Value, PaymentReferenceType.Qrr), "die Darstellung ohne Gruppengrösse der Bank ist die der Norm");
    }

    [Fact]
    public void Die_QR_Referenz_enthaelt_erkennbar_Rechnungs_und_Kundennummer()
    {
        var reference = PaymentReference.BuildQrr("123456", 1256965, 20000001, null, false).Value;
        var shown = PrintPaymentSlipRules.FormatReference(PrintPaymentSlipRules.QrReference, reference);

        reference.Should().Contain("1256965").And.Contain("20000001");
        shown.Should().Be("12 34560 00125 69650 02000 00017", "Fünfergruppen von rechts, am Ende die Prüfziffer");
    }

    [Theory]
    [InlineData("123456000125696500200000017")]
    [InlineData("123456000125696500200000018")]
    [InlineData("12345600012569650020000001")]
    [InlineData("1234560001256965002000000170")]
    [InlineData("12345600012569650020000001X")]
    [InlineData("000000000000000000000000000")]
    [InlineData("")]
    public void Rechnung_und_Zahlteil_beurteilen_eine_QR_Referenz_gleich(string reference)
    {
        PaymentReference.IsValidQrr(reference).Should().Be(PrintPaymentSlipRules.IsValidQrReference(reference));
    }

    [Theory]
    [InlineData("000123", 1256965L)]
    [InlineData("AB12", 77L)]
    [InlineData("", 1L)]
    [InlineData("1234567", 99999999999999L)]
    public void Jede_gebildete_Creditor_Reference_gilt_auch_im_Zahlteil(string customerId, long invoiceNumber)
    {
        var reference = PaymentReference.BuildScor(customerId, invoiceNumber);

        PrintPaymentSlipRules.IsValidCreditorReference(reference).Should().BeTrue(reference);
        PaymentReference.IsValidScor(reference).Should().BeTrue();
        PrintPaymentSlipRules.FormatReference(PrintPaymentSlipRules.CreditorReference, reference)
            .Should().Be(PaymentReference.Format(reference, PaymentReferenceType.Scor));
    }
}

/// <summary>Kostenstelle und Projekt der Übergabe (Entwurf 4.13, 4.18): Pflichtfall TR-10.</summary>
public sealed class LedgerCostCenterTests
{
    [Fact]
    public void TR10_Kostenstelle_aus_Bereich_und_Sparte()
    {
        LedgerCostCenter.Compose(150, 3, 1500001).Should().Be(150003);
        LedgerCostCenter.Compose(150, 3, 999).Should().Be(150, "bis Dossier-Nummer 999 nur der Bereich");
        LedgerCostCenter.Compose(150, null, 1500001).Should().Be(150000);
        LedgerCostCenter.Compose(150, 123, 1000).Should().Be(150123);
    }

    [Fact]
    public void TR10_Projekt_und_Kostenstelle_je_Konto()
    {
        LedgerCostCenter.Project(1500001, 150003, "1100", 3000).Should().Be((0L, 0), "Bilanzkonto");
        LedgerCostCenter.Project(0, 150003, "3400", 3000).Should().Be((150003L, 150003), "ohne Dossier-Nummer die Kostenstelle");
        LedgerCostCenter.Project(1500001, 150003, "3400", 3000).Should().Be((1500001L, 150003));
        LedgerCostCenter.Project(1500001, 150003, "3000", 3000).Should().Be((1500001L, 150003), "die Grenze selbst gehört zur Erfolgsrechnung");
        LedgerCostCenter.Project(1500001, 150003, "2999", 3000).Should().Be((0L, 0));
        LedgerCostCenter.Project(1500001, 150003, "34A", 3000).Should().Be((1500001L, 150003), "keine Zahl: kein Bilanzkonto");
    }

    [Fact]
    public void F14_Die_Kontogrenze_ist_eine_Einstellung_und_nicht_fest_3000()
    {
        LedgerCostCenter.Project(1500001, 150003, "3400", 4000).Should().Be((0L, 0));
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(-1)]
    public void Eine_Sparte_mit_mehr_als_drei_Stellen_wird_abgelehnt(int branchNumber)
    {
        var act = () => LedgerCostCenter.Compose(150, branchNumber, 1500001);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
