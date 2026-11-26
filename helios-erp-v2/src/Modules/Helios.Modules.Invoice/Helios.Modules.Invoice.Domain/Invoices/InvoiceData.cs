using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Domain.Invoices;

/// <summary>
/// Die änderbaren Felder des Kopfs einer Rechnung (Entwurf 3.1, 8.3). Beträge stehen nicht hier: sie
/// kommen aus <see cref="InvoiceAmountsResult"/>; einzige Ausnahme ist das Akonto, das eine Eingabe
/// ist (R-51).
/// </summary>
public sealed record InvoiceHeaderData
{
    /// <summary>Rechnungsart.</summary>
    public InvoiceKind Kind { get; init; } = InvoiceKind.Invoice;

    /// <summary>«Gutschrifts-Dossier» → Modul Dossier. Pflicht.</summary>
    public Guid DossierId { get; init; }

    /// <summary>«Belastungs-Dossier»; Pflicht bei internem Kunden (R-72; prüft der Befehl).</summary>
    public Guid? TargetDossierId { get; init; }

    /// <summary>Bereich → Systemverwaltung. Pflicht.</summary>
    public Guid DepartmentId { get; init; }

    /// <summary>Sparte.</summary>
    public Guid? BranchId { get; init; }

    /// <summary>Sachbearbeiter → Benutzer. Pflicht.</summary>
    public Guid ResponsibleUserId { get; init; }

    /// <summary>Kunde. Pflicht.</summary>
    public Guid CustomerId { get; init; }

    /// <summary>Rechnungsadresse; leer = Kundenadresse.</summary>
    public Guid? InvoiceAddressId { get; init; }

    /// <summary>Kontakt der Rechnungsadresse.</summary>
    public Guid? InvoiceContactId { get; init; }

    /// <summary>«Adresse (alternativ)»: reiner Text, mehrzeilig, höchstens 500 Zeichen.</summary>
    public string AddressText { get; init; } = string.Empty;

    /// <summary>Sprache: <c>de</c>, <c>fr</c>, <c>it</c>, <c>en</c>; leer = <c>de</c>.</summary>
    public string Language { get; init; } = InvoiceLanguages.Default;

    /// <summary>Rechnungsdatum. Pflicht.</summary>
    public DateOnly InvoiceDate { get; init; }

    /// <summary>Valutadatum.</summary>
    public DateOnly? ValueDate { get; init; }

    /// <summary>Periodendatum. Pflicht.</summary>
    public DateOnly PeriodEndDate { get; init; }

    /// <summary>Zahlungskondition (Typgruppe 1273). Pflicht (grösser als 0).</summary>
    public int PaymentTermNumber { get; init; }

    /// <summary>Währung → Finanzen. Pflicht.</summary>
    public Guid CurrencyId { get; init; }

    /// <summary>Voller Kurs; Hauswährung 1.</summary>
    public decimal ExchangeRate { get; init; } = 1m;

    /// <summary>MwSt.-Code des Kopfs (Vorgabe für die Positionen, R-40). Pflicht.</summary>
    public Guid VatCodeId { get; init; }

    /// <summary>Bank → Finanzen. Pflicht.</summary>
    public Guid BankId { get; init; }

    /// <summary>Art des Zahlteils.</summary>
    public PaymentSlipKind PaymentSlipKind { get; init; } = PaymentSlipKind.Qr;

    /// <summary>Gesamtrabatt in Prozent (Stufe 1), 0 bis 100.</summary>
    public decimal DiscountPercent { get; init; }

    public decimal Discount2Percent { get; init; }

    public decimal Discount3Percent { get; init; }

    public decimal Discount4Percent { get; init; }

    /// <summary>Kopftext, formatierter Text.</summary>
    public string HeaderText { get; init; } = string.Empty;

    /// <summary>Fusstext, formatierter Text.</summary>
    public string FooterText { get; init; } = string.Empty;

    /// <summary>Akonto in Hauswährung, 0 oder grösser (R-51).</summary>
    public decimal AdvanceAmount { get; init; }

    /// <summary>Akonto in Fremdwährung.</summary>
    public decimal AdvanceAmountForeign { get; init; }

    /// <summary>Rechnung der Serienfakturierung.</summary>
    public bool IsSeries { get; init; }

    /// <summary>Lauf der Serienfakturierung.</summary>
    public Guid? SeriesRunId { get; init; }

    /// <summary>Rechnung, aus der die Gutschrift entstand (R-76).</summary>
    public Guid? SourceInvoiceId { get; init; }
}

/// <summary>
/// Eine Rechnungsposition ohne Beträge (Entwurf 3.2, 8.3). <see cref="Id"/> ist zugleich der
/// Schlüssel der Zeile in <see cref="InvoiceAmountsInput"/> und <see cref="InvoiceAmountsResult"/>.
/// </summary>
public sealed record InvoiceLineData
{
    /// <summary>
    /// Id der Zeile. Bestehende Zeilen behalten ihre Id; für neue vergibt der Aufrufer eine mit
    /// <see cref="InvoiceLineId.New"/>. <c>Id.Value</c> ist der Schlüssel der Beträge.
    /// </summary>
    public InvoiceLineId Id { get; init; }

    /// <summary>Reihenfolge innerhalb der Rechnung (R-90).</summary>
    public int Sequence { get; init; }

    public InvoiceLineOrigin Origin { get; init; }

    /// <summary>Auftrag → Modul Auftrag.</summary>
    public Guid? OrderId { get; init; }

    /// <summary>Auftragsnummer als Kopie für Liste und Druck; 0 = ohne Auftrag.</summary>
    public int OrderNumber { get; init; }

    /// <summary>Kundenreferenz des Auftrags als Kopie, höchstens 100 Zeichen.</summary>
    public string OrderReference { get; init; } = string.Empty;

    /// <summary>Etappe.</summary>
    public Guid? OrderTaskId { get; init; }

    /// <summary>Etappennummer («Dokumentnr.»); 0 = ohne.</summary>
    public int DocumentNumber { get; init; }

    /// <summary>Auftragsposition.</summary>
    public Guid? OrderPositionId { get; init; }

    /// <summary>Artikel → Modul Artikel. Pflicht.</summary>
    public Guid ItemId { get; init; }

    public string ItemNumber { get; init; } = string.Empty;

    /// <summary>Bezeichnung in der Sprache der Rechnung bzw. der Text des Benutzers, höchstens 500 Zeichen.</summary>
    public string ItemName { get; init; } = string.Empty;

    /// <summary>Einheit (Nummer des Typwerts).</summary>
    public int UnitNumber { get; init; }

    public bool IsOverwritable { get; init; }

    public bool IsDiscountAllowed { get; init; }

    public bool IsFlatPrice { get; init; }

    /// <summary>Art der Position (V 4.2).</summary>
    public PriceLineKind Kind { get; init; }

    /// <summary>Textblock, formatierter Text.</summary>
    public string TextBlock { get; init; } = string.Empty;

    /// <summary>Buchungskonto → Finanzen.</summary>
    public Guid? LedgerAccountId { get; init; }

    /// <summary>Kontonummer als Text, höchstens 20 Zeichen; Pflicht ab Status 45.</summary>
    public string LedgerAccountNumber { get; init; } = string.Empty;

    public decimal Quantity { get; init; }

    /// <summary>Stunden bzw. Periode.</summary>
    public decimal Factor { get; init; }

    public decimal UnitPrice { get; init; }

    public decimal UnitPriceForeign { get; init; }

    /// <summary>Rabatt der Zeile in Prozent; gespeichert wird der wirksame Rabatt aus der Rechnung (V RK-4).</summary>
    public decimal DiscountPercent { get; init; }

    public Guid? VatCodeId { get; init; }

    /// <summary>Satz am Stichtag; leer = kein Satz (R-43).</summary>
    public decimal? VatRatePercent { get; init; }

    /// <summary>Schlüssel des MwSt.-Codes für die Übergabe, höchstens 20 Zeichen.</summary>
    public string VatKey { get; init; } = string.Empty;

    /// <summary>Stichtag des MwSt.-Satzes und Lieferdatum der Übergabe (R-41).</summary>
    public DateOnly? ServiceDate { get; init; }

    /// <summary>Miete: Datum von.</summary>
    public DateOnly? DateFrom { get; init; }

    /// <summary>Miete: Datum bis.</summary>
    public DateOnly? DateTo { get; init; }

    /// <summary>Miete: «Abschlussrechnung».</summary>
    public bool IsFinalInvoice { get; init; }

    /// <summary>Miete: es gibt Rücklieferungen.</summary>
    public bool HasReturns { get; init; }

    /// <summary>Das Konto ist ein Akontokonto (R-50).</summary>
    public bool IsAdvance { get; init; }

    /// <summary>Mietperioden der Zeile.</summary>
    public IReadOnlyList<InvoiceLinePeriodData> Periods { get; init; } = [];

    /// <summary>Die Zeile als Eingabe des Rechenwegs (<see cref="InvoiceAmounts.Calculate"/>); Schlüssel = <c>Id.Value</c>.</summary>
    public InvoiceAmountsLine ToAmountsLine() => new(
        Id.Value,
        Kind,
        Quantity,
        Factor,
        UnitPrice,
        UnitPriceForeign,
        DiscountPercent,
        IsDiscountAllowed,
        IsFlatPrice,
        VatCodeId,
        VatRatePercent);
}

/// <summary>Eine Mietperiode einer Rechnungsposition (Entwurf 3.3).</summary>
public sealed record InvoiceLinePeriodData
{
    /// <summary>Id der gespeicherten Periode; leer = neu.</summary>
    public InvoiceLinePeriodId? Id { get; init; }

    public Guid? OrderId { get; init; }

    public Guid ItemId { get; init; }

    /// <summary>Position des Mietkontos, sobald es gebaut ist.</summary>
    public Guid? RentAccountLineId { get; init; }

    /// <summary>Position des Mietkontos im Altsystem (<c>intRentAccountDID</c>).</summary>
    public int? LegacyRentAccountLineId { get; init; }

    /// <summary>Periode mit zwei Stellen (F-23: im Original ganzzahlig).</summary>
    public decimal Period { get; init; }

    public decimal Quantity { get; init; }

    public DateOnly DateFrom { get; init; }

    public DateOnly DateTo { get; init; }

    public bool IsFinalInvoice { get; init; }

    /// <summary>Schlüssel im Altsystem (<c>intInvoiceItemPeriodID</c>); nur bei der Übernahme.</summary>
    public int? LegacyId { get; init; }
}

/// <summary>Abzug einer Akontorechnung (R-52).</summary>
/// <param name="AdvanceInvoiceId">Die angerechnete Akontorechnung.</param>
/// <param name="Amount">Angerechneter Betrag in Hauswährung.</param>
/// <param name="AmountForeign">Angerechneter Betrag in Fremdwährung.</param>
public sealed record InvoiceAdvanceDeductionData(Guid AdvanceInvoiceId, decimal Amount, decimal AmountForeign);

/// <summary>
/// Momentaufnahme des Debitors beim Abschliessen (Entwurf 3.6): was Druck und Übergabe unverändert
/// brauchen. Abgelegt als <c>jsonb</c>.
/// </summary>
public sealed record InvoiceDebtorSnapshot
{
    public int CustomerNumber { get; init; }

    public string CustomerName { get; init; } = string.Empty;

    /// <summary>Adressnummer des Kunden.</summary>
    public int CustomerAddressNumber { get; init; }

    /// <summary>Adressnummer der Rechnungsadresse.</summary>
    public int InvoiceAddressNumber { get; init; }

    /// <summary>Kontaktnummer der Rechnungsadresse; 0 = ohne Kontakt.</summary>
    public int InvoiceContactNumber { get; init; }

    /// <summary>Zeilen des Adressblocks, wie gedruckt.</summary>
    public IReadOnlyList<string> AddressLines { get; init; } = [];

    public string Street { get; init; } = string.Empty;

    public string HouseNumber { get; init; } = string.Empty;

    public string PostalCode { get; init; } = string.Empty;

    public string City { get; init; } = string.Empty;

    /// <summary>ISO-Code des Landes (zwei Buchstaben).</summary>
    public string CountryIsoCode { get; init; } = string.Empty;

    /// <summary>Kontierungsvorschlag des Kunden (20 und 30 = intern).</summary>
    public int AccountProposalNumber { get; init; }

    public long DossierNumber { get; init; }

    /// <summary>Nummer des Belastungs-Dossiers.</summary>
    public long? TargetDossierNumber { get; init; }

    public int DepartmentNumber { get; init; }

    public int? BranchNumber { get; init; }

    /// <summary>ISO-Code der Rechnungswährung.</summary>
    public string CurrencyIsoCode { get; init; } = string.Empty;

    /// <summary>Die Rechnungswährung ist die Hauswährung.</summary>
    public bool IsBaseCurrency { get; init; } = true;

    /// <summary>
    /// Nummer des Erstellers des Entwurfs in der Buchhaltung (Abacus, «CreatedBy» der Übergabezeilen;
    /// Original <c>intCreatedBy</c>, <c>usp_INVO_SaveInvoice.sql:1284</c>), nicht des abschliessenden
    /// Benutzers. Leer, solange die Benutzer keine führen.
    /// </summary>
    public int? CreatorLedgerNumber { get; init; }

    /// <summary>
    /// Nummer des abschliessenden Benutzers in der Buchhaltung («ModifiedBy»; Original
    /// <c>intUpdatedBy</c>, <c>:1286</c>). Leer, solange die Benutzer keine führen.
    /// </summary>
    public int? FinalizerLedgerNumber { get; init; }

    /// <summary>
    /// Dossier-Nummer des Referenzauftrags des ersten Auftrags der Rechnung: Ersatz für das
    /// Belastungs-Dossier in «Projekt Belastung» (<c>:1150-1154</c>). Leer ohne Referenzauftrag.
    /// </summary>
    public long? ReferenceOrderDossierNumber { get; init; }

    /// <summary>
    /// Bereichsnummer des Kunden: «Projekt Belastung» interner Kunden ohne Referenz (<c>:1241-1247</c>).
    /// Leer, solange der Kunde keinen Bereich nennt.
    /// </summary>
    public int? CustomerDepartmentNumber { get; init; }
}

/// <summary>
/// Momentaufnahme der Zahlungsangaben beim Abschliessen (Entwurf 3.6, 4.11). Abgelegt als <c>jsonb</c>.
/// </summary>
public sealed record InvoicePaymentSnapshot
{
    /// <summary>Name der Firma (Zahlungsempfänger).</summary>
    public string CreditorName { get; init; } = string.Empty;

    public string CreditorStreet { get; init; } = string.Empty;

    public string CreditorHouseNumber { get; init; } = string.Empty;

    public string CreditorPostalCode { get; init; } = string.Empty;

    public string CreditorCity { get; init; } = string.Empty;

    public string CreditorCountryIsoCode { get; init; } = string.Empty;

    /// <summary>Name der Bank (für den Text ohne Zahlteil).</summary>
    public string BankName { get; init; } = string.Empty;

    /// <summary>Verwendete Kontonummer: IBAN oder QR-IBAN, ohne Leerzeichen.</summary>
    public string Account { get; init; } = string.Empty;

    public PaymentReferenceType ReferenceType { get; init; }

    /// <summary>Referenz ohne Leerzeichen.</summary>
    public string Reference { get; init; } = string.Empty;

    /// <summary>Zahlbetrag in der Währung des Zahlteils (R-65).</summary>
    public decimal PayableAmount { get; init; }

    /// <summary>Währung des Zahlteils (ISO-Code).</summary>
    public string CurrencyIsoCode { get; init; } = string.Empty;

    /// <summary>Text der Zahlungskondition in der Sprache der Rechnung.</summary>
    public string PaymentTermText { get; init; } = string.Empty;

    /// <summary>Ohne Kontoangaben (Protokolle).</summary>
    public override string ToString() => $"InvoicePaymentSnapshot {{ {CurrencyIsoCode} {ReferenceType} }}";
}

/// <summary>
/// Eine übernommene Rechnung (Entwurf 7.2, 7.4) für <see cref="InvoiceDocument.ImportLegacy"/>: Kopf,
/// Positionen und alle Beträge wie im Altsystem gespeichert. Nichts wird geprüft oder neu gerechnet.
/// </summary>
public sealed record InvoiceLegacyData
{
    public InvoiceDocumentId Id { get; init; }

    /// <summary>Schlüssel im Altsystem (<c>intInvoiceID</c>).</summary>
    public int LegacyId { get; init; }

    /// <summary>Rechnungsnummer; 0 oder kleiner gilt als leer.</summary>
    public long? Number { get; init; }

    /// <summary>Status wie umgesetzt (35, 40, 45).</summary>
    public int Status { get; init; } = InvoiceStatus.Final;

    /// <summary>Kopf. Pflicht-Verweise dürfen leer (<see cref="Guid.Empty"/>) sein.</summary>
    public InvoiceHeaderData Header { get; init; } = new();

    public decimal NetAmount { get; init; }
    public decimal DiscountAmount { get; init; }
    public decimal VatAmount { get; init; }
    public decimal GrossAmount { get; init; }
    public decimal NetAmountForeign { get; init; }
    public decimal DiscountAmountForeign { get; init; }
    public decimal VatAmountForeign { get; init; }
    public decimal GrossAmountForeign { get; init; }

    /// <summary>Rundung mit dem Vorzeichen des Nachbaus (R-36): der Befehl kehrt das alte Vorzeichen um.</summary>
    public decimal RoundingDifference { get; init; }

    public PaymentReferenceType PaymentReferenceType { get; init; }

    public string PaymentReference { get; init; } = string.Empty;

    /// <summary>Stand der Übergabe; leer = nach Status (45 → <see cref="LedgerExportState.LegacyAssumed"/>, sonst <see cref="LedgerExportState.NotRequired"/>).</summary>
    public LedgerExportState? LedgerExportState { get; init; }

    /// <summary>Zeitpunkt des Abschliessens, soweit bekannt.</summary>
    public DateTimeOffset? FinalizedAt { get; init; }

    /// <summary>
    /// Momentaufnahme des Debitors, wenn die Übernahme eine bilden kann, unverändert für
    /// <see cref="InvoiceDocument.ImportLegacy"/>. Der Befehl «invoices» lässt sie nach Entwurf 7.2 leer.
    /// </summary>
    public InvoiceDebtorSnapshot? DebtorSnapshot { get; init; }

    /// <summary>Momentaufnahme der Zahlungsangaben, wie <see cref="DebtorSnapshot"/>; nach Entwurf 7.2 leer.</summary>
    public InvoicePaymentSnapshot? PaymentSnapshot { get; init; }

    public IReadOnlyList<InvoiceLegacyLineData> Lines { get; init; } = [];

    /// <summary>MwSt.-Summen je Code und Satz, wie aus den Zeilen gebildet (7.4).</summary>
    public IReadOnlyList<InvoiceVatGroup> VatTotals { get; init; } = [];
}

/// <summary>Eine übernommene Rechnungsposition mit ihren gespeicherten Beträgen (Entwurf 7.4).</summary>
public sealed record InvoiceLegacyLineData
{
    /// <summary>Felder der Position; <c>ItemId</c> darf leer sein.</summary>
    public InvoiceLineData Line { get; init; } = new();

    /// <summary>Schlüssel im Altsystem (<c>intInvoiceDID</c>).</summary>
    public int? LegacyId { get; init; }

    /// <summary>Netto, Rabatte 1 bis 4 und Total in Hauswährung, wie gespeichert.</summary>
    public PriceAmounts Home { get; init; } = PriceAmounts.Zero;

    /// <summary>Dasselbe in Fremdwährung.</summary>
    public PriceAmounts Foreign { get; init; } = PriceAmounts.Zero;

    public decimal VatAmount { get; init; }
    public decimal VatAmountForeign { get; init; }
    public decimal GrossAmount { get; init; }
    public decimal GrossAmountForeign { get; init; }
}
