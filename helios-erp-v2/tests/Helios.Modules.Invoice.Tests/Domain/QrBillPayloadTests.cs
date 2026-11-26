using FluentAssertions;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Invoice.Tests.Domain;

/// <summary>
/// Inhalt des QR-Codes und Prüfung seiner Angaben (Entwurf 4.11, 4.18; F-19, F-20): 31 Zeilen, CR LF,
/// ohne Abschluss nach <c>EPD</c>; nie still gekürzt; dieselben Befunde wie der Druckbaustein (R3).
/// Alle Konten, Nummern und Namen sind erfunden.
/// </summary>
public sealed class QrBillPayloadTests
{
    /// <summary>Erfundene QR-IBAN mit gültigen Prüfziffern (Instituts-Identifikation 30000).</summary>
    private const string QrIban = "CH3130000000000000001";

    /// <summary>Erfundene gewöhnliche IBAN mit gültigen Prüfziffern.</summary>
    private const string Iban = "CH0900000000000000001";

    private const string Qrr = "123456000125696500200000017";
    private const string Scor = "RF6000012300000001256965";

    private static PaymentSlipParty Creditor => new("Beispiel Transporte AG", "Musterweg", "12a", "8000", "Zürich", "ch");

    private static PaymentSlipParty Debtor => new("Muster Empfang AG", "Beispielstrasse 7", string.Empty, "3000", "Bern", "CH");

    private static PaymentSlipData Data(
        PaymentReferenceType type = PaymentReferenceType.Qrr,
        string? reference = null,
        string currency = "CHF",
        string debtorCountry = "CH",
        string debtorName = "Muster Empfang AG",
        string? account = null) => new(
            account ?? (type == PaymentReferenceType.Qrr ? "CH31 3000 0000 0000 0000 1" : Iban),
            Creditor,
            Debtor with { Name = debtorName, CountryIsoCode = debtorCountry },
            1949.75m,
            currency,
            type,
            reference ?? type switch
            {
                PaymentReferenceType.Qrr => Qrr,
                PaymentReferenceType.Scor => Scor,
                _ => string.Empty,
            },
            string.Empty);

    /// <summary>Dieselben Angaben als Druckbaustein des Zahlteils (so übergibt sie Paket R4).</summary>
    private static PrintPaymentSlip ToPrint(PaymentSlipData data) => new(
        data.Account,
        Party(data.Creditor),
        QrBillPayload.HasParty(data.Debtor) ? Party(data.Debtor) : null,
        data.Amount,
        data.CurrencyIsoCode,
        QrBillPayload.ReferenceTypeCode(data.ReferenceType),
        data.Reference,
        PaymentReference.Format(data.Reference, data.ReferenceType),
        data.Message,
        QrBillPayload.Build(data));

    private static PrintPaymentParty Party(PaymentSlipParty party) =>
        new(party.Name, party.Street, party.HouseNumber, party.PostalCode, party.City, party.CountryIsoCode);

    [Fact]
    public void Der_Inhalt_hat_31_Zeilen_in_der_Reihenfolge_der_Norm()
    {
        var payload = QrBillPayload.Build(Data());

        var lines = payload.Split("\r\n");
        lines.Should().HaveCount(QrBillPayload.LineCount);
        lines[..4].Should().Equal("SPC", "0200", "1", QrIban);
        lines[4..11].Should().Equal("S", "Beispiel Transporte AG", "Musterweg", "12a", "8000", "Zürich", "CH");
        lines[11..18].Should().OnlyContain(line => line.Length == 0, "endgültiger Zahlungsempfänger ist leer");
        lines[18..20].Should().Equal("1949.75", "CHF");
        lines[20..27].Should().Equal("S", "Muster Empfang AG", "Beispielstrasse 7", string.Empty, "3000", "Bern", "CH");
        lines[27..].Should().Equal("QRR", Qrr, string.Empty, "EPD");
        payload.Should().EndWith("EPD", "ohne Abschluss nach EPD");
        payload.Replace("\r\n", string.Empty, StringComparison.Ordinal).Should().NotContain("\n").And.NotContain("\r");
        QrBillPayload.Lines(Data()).Should().Equal(lines);
    }

    [Fact]
    public void F20_Waehrung_Land_und_Referenzart_kommen_aus_der_Rechnung_und_sind_nicht_fest()
    {
        var payload = QrBillPayload.Build(Data(PaymentReferenceType.Scor, "rf60 0001 2300 0000 0125 6965", "eur", "de"));

        var lines = payload.Split("\r\n");
        lines[19].Should().Be("EUR", "im Original fest CHF");
        lines[26].Should().Be("DE", "im Original fest CH");
        lines[27].Should().Be("SCOR", "im Original fest QRR");
        lines[28].Should().Be(Scor, "ohne Leerraum, in Grossbuchstaben wie im Zahlteil");
    }

    [Fact]
    public void Ohne_Referenz_steht_NON_und_ohne_jede_Angabe_zum_Zahlungspflichtigen_stehen_sieben_leere_Zeilen()
    {
        var data = Data(PaymentReferenceType.None, "wird nicht übernommen") with
        {
            Debtor = new PaymentSlipParty(" ", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty),
        };

        var lines = QrBillPayload.Build(data).Split("\r\n");

        lines.Should().HaveCount(QrBillPayload.LineCount);
        lines[20..27].Should().OnlyContain(line => line.Length == 0);
        lines[27..29].Should().Equal("NON", string.Empty);
        QrBillPayload.Validate(data).Should().ContainSingle().Which.Should().Be("Ohne Referenzart (NON) darf keine Referenz angegeben sein.");
    }

    [Fact]
    public void Ein_Zahlungspflichtiger_ohne_Namen_steht_mit_seinen_Angaben_im_Inhalt_und_wird_gemeldet()
    {
        var data = Data(debtorName: string.Empty);

        var lines = QrBillPayload.Build(data).Split("\r\n");

        lines[20..27].Should().Equal(
            new[] { "S", string.Empty, "Beispielstrasse 7", string.Empty, "3000", "Bern", "CH" },
            "wie der Zahlteil: eine Partei mit einer Angabe ist angegeben");
        QrBillPayload.Validate(data).Should().Equal("Zahlungspflichtiger: Der Name fehlt.");
    }

    [Fact]
    public void F19_F20_Zu_lange_Angaben_werden_nicht_gekuerzt_sondern_gemeldet()
    {
        var name = new string('N', 71);
        var city = new string('O', 36);
        var data = Data() with
        {
            Creditor = Creditor with { Name = name },
            Debtor = Debtor with { City = city },
            Message = new string('m', 141),
        };

        var lines = QrBillPayload.Build(data).Split("\r\n");

        lines[5].Should().Be(name, "nie still auf die Normlänge gekürzt");
        lines[25].Should().Be(city);
        lines[29].Should().HaveLength(141);
        QrBillPayload.Validate(data).Should().Equal(
            "Zahlungsempfänger: Der Name ist länger als 70 Zeichen (71).",
            "Zahlungspflichtiger: Der Ort ist länger als 35 Zeichen (36).",
            "Die Mitteilung ist länger als 140 Zeichen (141).");
    }

    [Fact]
    public void Ein_zu_langer_Inhalt_des_QR_Codes_wird_gemeldet()
    {
        var data = Data() with { Creditor = Creditor with { Street = new string('S', 900) } };

        QrBillPayload.Build(data).Length.Should().BeGreaterThan(QrBillPayload.MaxPayloadLength);
        QrBillPayload.Validate(data).Should().Contain(finding => finding.StartsWith("Der Inhalt des QR-Codes hat ", StringComparison.Ordinal));
    }

    [Fact]
    public void Zeilenumbrueche_in_Angaben_brechen_den_Aufbau_nicht_werden_aber_als_unerlaubte_Zeichen_gemeldet()
    {
        var data = Data() with
        {
            Amount = 100m,
            Message = "Zeile 1\r\nZeile 2",
            Debtor = Debtor with { Name = "Muster\nEmpfang AG" },
        };

        var lines = QrBillPayload.Build(data).Split("\r\n");

        lines.Should().HaveCount(QrBillPayload.LineCount);
        lines[18].Should().Be("100.00");
        lines[21].Should().Be("Muster Empfang AG");
        lines[29].Should().Be("Zeile 1 Zeile 2");
        QrBillPayload.Validate(data).Should().Equal(
            "Zahlungspflichtiger: Der Name enthält nicht erlaubte Zeichen (U+000A).",
            "Die Mitteilung enthält nicht erlaubte Zeichen (U+000D, U+000A).");
    }

    [Fact]
    public void Gueltige_Angaben_ergeben_keinen_Befund()
    {
        QrBillPayload.Validate(Data()).Should().BeEmpty();
        QrBillPayload.Validate(Data(PaymentReferenceType.Scor)).Should().BeEmpty();
        QrBillPayload.Validate(Data(PaymentReferenceType.None)).Should().BeEmpty();
        QrBillPayload.Validate(Data(currency: "eur")).Should().BeEmpty();
        QrBillPayload.Validate(Data() with { Creditor = Creditor with { Name = "Müller & Söhne Ærø €" } }).Should().BeEmpty("Latin-1, Latin Extended-A und € sind erlaubt");
        QrBillPayload.Validate(Data() with { Reference = string.Empty }, includeReference: false).Should().BeEmpty("die Vorprüfung kennt die Referenz noch nicht");
    }

    private static readonly Dictionary<string, PaymentSlipData> CasesByName = new()
    {
        { "QRR gültig", Data() },
        { "SCOR gültig", Data(PaymentReferenceType.Scor) },
        { "NON gültig", Data(PaymentReferenceType.None) },
        { "EUR", Data(currency: "EUR") },
        { "Name zu lang", Data() with { Creditor = Creditor with { Name = new string('N', 71) } } },
        { "Strasse zu lang", Data() with { Debtor = Debtor with { Street = new string('S', 71) } } },
        { "Hausnummer zu lang", Data() with { Creditor = Creditor with { HouseNumber = new string('1', 17) } } },
        { "PLZ zu lang", Data() with { Debtor = Debtor with { PostalCode = new string('9', 17) } } },
        { "Ort zu lang", Data() with { Debtor = Debtor with { City = new string('O', 36) } } },
        { "PLZ fehlt", Data() with { Creditor = Creditor with { PostalCode = " " } } },
        { "Empfänger fehlt", Data() with { Creditor = new PaymentSlipParty(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty) } },
        { "Pflichtiger ohne Namen", Data(debtorName: string.Empty) },
        { "Land dreistellig", Data(debtorCountry: "CHE") },
        { "Land fehlt", Data() with { Creditor = Creditor with { CountryIsoCode = string.Empty } } },
        { "Zeichen", Data() with { Creditor = Creditor with { Name = "Muster\x0001AG" } } },
        { "Währung USD", Data(currency: "USD") },
        { "Betrag 0", Data() with { Amount = 0m } },
        { "Betrag zu gross", Data() with { Amount = 1_000_000_000m } },
        { "Drei Stellen", Data() with { Amount = 1.005m } },
        { "QRR mit IBAN", Data(account: Iban) },
        { "SCOR mit QR-IBAN", Data(PaymentReferenceType.Scor, account: QrIban) },
        { "NON mit QR-IBAN", Data(PaymentReferenceType.None, account: QrIban) },
        { "NON mit Referenz", Data(PaymentReferenceType.None, Qrr) },
        { "QRR Prüfziffer", Data(reference: "123456000125696500200000018") },
        { "SCOR Prüfziffer", Data(PaymentReferenceType.Scor, "RF6100012300000001256965") },
        { "Mitteilung zu lang", Data() with { Message = new string('m', 141) } },
        { "Konto fehlt", Data(account: " ") },
    };

    public static TheoryData<string> Cases()
    {
        var names = new TheoryData<string>();
        foreach (var name in CasesByName.Keys)
        {
            names.Add(name);
        }

        return names;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Rechnung_und_Zahlteil_finden_dieselben_Maengel(string name)
    {
        var data = CasesByName[name];
        PrintPaymentSlipRules.IsValidIban(QrIban).Should().BeTrue("Voraussetzung des Vergleichs");
        PrintPaymentSlipRules.IsQrIban(QrIban).Should().BeTrue();
        PrintPaymentSlipRules.IsValidIban(Iban).Should().BeTrue();
        PrintPaymentSlipRules.IsQrIban(Iban).Should().BeFalse();

        var ours = QrBillPayload.Validate(data);
        var slip = PrintPaymentSlipRules.Validate(ToPrint(data));

        (ours.Count == 0).Should().Be(slip.Count == 0, $"{name}: Rechnung {string.Join(" | ", ours)} – Zahlteil {string.Join(" | ", slip)}");
    }

    [Fact]
    public void Die_Pruefziffern_der_IBAN_prueft_die_Bank_der_Finanzen_nicht_die_Rechnung()
    {
        // Die IBAN wird beim Erfassen der Bank geprüft (Finanzen); die Rechnung prüft ihre Form.
        var data = Data(account: "CH0030000000000000001");

        QrBillPayload.Validate(data).Should().BeEmpty();
        PrintPaymentSlipRules.IsValidIban(data.Account).Should().BeFalse();
    }

    [Fact]
    public void R61_Der_Zahlteil_ist_nur_bei_einer_Rechnung_mit_QR_Betrag_Waehrung_und_Konto_faellig()
    {
        var payment = InvoiceTestData.Payment();

        PaymentSlipData.IsDue(InvoiceKind.Invoice, PaymentSlipKind.Qr, payment).Should().BeTrue();
        PaymentSlipData.IsDue(InvoiceKind.Invoice, PaymentSlipKind.Qr, payment with { CurrencyIsoCode = " eur " }).Should().BeTrue();
        PaymentSlipData.IsDue(InvoiceKind.CreditNote, PaymentSlipKind.Qr, payment).Should().BeFalse("eine Gutschrift erhält keinen Zahlteil (R-76)");
        PaymentSlipData.IsDue(InvoiceKind.Invoice, PaymentSlipKind.None, payment).Should().BeFalse();
        PaymentSlipData.IsDue(InvoiceKind.Invoice, PaymentSlipKind.LegacyEsr, payment).Should().BeFalse();
        PaymentSlipData.IsDue(InvoiceKind.Invoice, PaymentSlipKind.Qr, payment with { PayableAmount = 0m }).Should().BeFalse();
        PaymentSlipData.IsDue(InvoiceKind.Invoice, PaymentSlipKind.Qr, payment with { CurrencyIsoCode = "USD" }).Should().BeFalse();
        PaymentSlipData.IsDue(InvoiceKind.Invoice, PaymentSlipKind.Qr, payment with { Account = string.Empty }).Should().BeFalse();
    }

    [Fact]
    public void Aus_den_Momentaufnahmen_entstehen_die_Angaben_des_Zahlteils()
    {
        var debtor = InvoiceTestData.Debtor() with { AddressLines = [" ", "Muster Empfang AG", "Beispielstrasse 7"] };
        var payment = InvoiceTestData.Payment() with { CreditorCountryIsoCode = string.Empty, CurrencyIsoCode = "chf" };

        var data = PaymentSlipData.FromSnapshots(debtor, payment);

        data.Account.Should().Be(payment.Account);
        data.Creditor.Should().Be(new PaymentSlipParty("Beispiel Transporte AG", "Musterweg", "12a", "8000", "Zürich", "CH"), "ohne Land der Firma gilt CH (4.11)");
        data.Debtor.Should().Be(new PaymentSlipParty("Muster Empfang AG", "Beispielstrasse 7", string.Empty, "3000", "Bern", "CH"), "Name = erste nicht leere Zeile des Adressblocks");
        data.Amount.Should().Be(payment.PayableAmount, "ein Betrag für Maske, Druck und Zahlteil (R-65, F-07)");
        data.CurrencyIsoCode.Should().Be("CHF");
        data.ReferenceType.Should().Be(PaymentReferenceType.Qrr);
        data.Reference.Should().Be(InvoiceTestData.ValidQrr);
        data.Message.Should().BeEmpty();
        QrBillPayload.Validate(data).Should().BeEmpty();

        PaymentSlipData.FromSnapshots(debtor with { AddressLines = [] }, payment).Debtor.Name.Should().Be("Muster Empfang AG", "ohne Adressblock der Name des Kunden");
    }
}
