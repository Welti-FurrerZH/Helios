using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Application.Ledger;

// Bereitstellung der Rechnung für die Buchhaltung (Paket R8; Entwurf Rechnung 4.13 und 8.4). Der
// neutrale Übergabesatz trägt alles aus der unveränderlichen Rechnung und ihren Momentaufnahmen;
// die Zeilen der beiden Tabellen der Zwischendatenbank bildet daraus LedgerInterfaceRows.

/// <summary>
/// Der Übergabesatz einer definitiven Rechnung (Entwurf 8.4). Beträge sind positiv, wie gespeichert;
/// das Vorzeichen der Gutschrift setzt die Schnittstelle (<see cref="LedgerInterfaceRows"/>).
/// </summary>
/// <param name="InvoiceId">Die Rechnung.</param>
/// <param name="Number">Rechnungsnummer.</param>
/// <param name="Kind">Rechnung oder Gutschrift (Belegart «R» bzw. «G»).</param>
/// <param name="InvoiceDate">Rechnungsdatum (Faktura- und Dispo-Datum).</param>
/// <param name="ValueDate">Valutadatum (Fibu-Datum); leer möglich.</param>
/// <param name="CustomerNumber">Debitorennummer.</param>
/// <param name="CustomerAddressNumber">Adressnummer des Kunden.</param>
/// <param name="InvoiceAddressNumber">Adressnummer der Rechnungsadresse (ohne eigene: die des Kunden).</param>
/// <param name="InvoiceContactNumber">Kontaktnummer der Rechnungsadresse; 0 ohne.</param>
/// <param name="AccountProposalNumber">Kontierungsvorschlag des Kunden.</param>
/// <param name="CustomerName">Name des Kunden (Referenz der Kopfzeile).</param>
/// <param name="DossierNumber">Nummer des Dossiers («Projekt»); 0 ohne.</param>
/// <param name="TargetDossierNumber">Nummer des Belastungs-Dossiers.</param>
/// <param name="DepartmentNumber">Nummer des Bereichs.</param>
/// <param name="BranchNumber">Nummer der Sparte.</param>
/// <param name="PaymentTermNumber">Nummer der Zahlungskondition.</param>
/// <param name="CurrencyIsoCode">ISO-Code der Rechnungswährung.</param>
/// <param name="IsBaseCurrency">Die Rechnung lautet in Hauswährung.</param>
/// <param name="ExchangeRate">Kurs mit allen Stellen (F-21: das Original kürzt auf zwei).</param>
/// <param name="GrossAmount">
/// Belegtotal in Hauswährung: Summe der Zeilen-Gesamtbeträge, in Hauswährung samt Rundung; das
/// Akonto ist nicht abgezogen (wie das Original, <c>usp_INVO_SaveInvoice.sql:1163-1169</c>).
/// </param>
/// <param name="GrossAmountForeign">Belegtotal in Fremdwährung: Summe der Zeilen-Gesamtbeträge.</param>
/// <param name="RoundingDifference">Rundung mit dem Vorzeichen des Nachbaus (R-36): der Betrag, der zum Gesamtbetrag führt.</param>
/// <param name="AdvanceAmount">Akonto in Hauswährung (nur zur Kenntnis; wird im Original nicht übergeben).</param>
/// <param name="ReferenceType">Art der Zahlungsreferenz.</param>
/// <param name="PaymentReference">Zahlungsreferenz ohne Leerzeichen; auch bei QR-Rechnungen (Reg. C-002).</param>
/// <param name="CreatedByUserId">Benutzer, der die Rechnung abgeschlossen hat; ohne Angabe der Sachbearbeiter.</param>
/// <param name="FinalizedAt">Zeitpunkt des Abschliessens («geändert» der Übergabezeilen).</param>
/// <param name="Lines">Die Positionen in ihrer Reihenfolge, danach bei Rundung ≠ 0 in Hauswährung die Rundungszeile.</param>
public sealed record InvoiceLedgerRecordDto(
    Guid InvoiceId,
    long Number,
    InvoiceKind Kind,
    DateOnly InvoiceDate,
    DateOnly? ValueDate,
    int CustomerNumber,
    int CustomerAddressNumber,
    int InvoiceAddressNumber,
    int InvoiceContactNumber,
    int AccountProposalNumber,
    string CustomerName,
    long DossierNumber,
    long? TargetDossierNumber,
    int DepartmentNumber,
    int? BranchNumber,
    int PaymentTermNumber,
    string CurrencyIsoCode,
    bool IsBaseCurrency,
    decimal ExchangeRate,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    decimal RoundingDifference,
    decimal AdvanceAmount,
    PaymentReferenceType ReferenceType,
    string PaymentReference,
    Guid CreatedByUserId,
    DateTimeOffset FinalizedAt,
    IReadOnlyList<InvoiceLedgerLineDto> Lines)
{
    // Was die beiden Tabellen des Originals über die Signatur 8.4 hinaus brauchen.

    /// <summary>Art des Zahlteils: «ESR-Verfahren» der Kopfzeile ist nur bei <see cref="PaymentSlipKind.LegacyEsr"/> 1.</summary>
    public PaymentSlipKind PaymentSlipKind { get; init; }

    /// <summary>
    /// Mindestens eine Position stammt aus einem Auftrag: sie trägt eine Auftragsposition oder einen
    /// Auftrag (Original: grösste Auftragsposition der Rechnung ≠ 0; im Nachbau hat eine Position aus
    /// rückgemeldeten Stunden nicht immer eine Auftragsposition). Steuert «Projekt Belastung» und die
    /// Bemerkung der Kopfzeile.
    /// </summary>
    public bool HasOrderLines { get; init; }

    /// <summary>
    /// Kostenstelle der Rechnung vor der Regel des Bilanzkontos (Bereich, bei Dossier-Nummer über 999
    /// gefolgt von der dreistelligen Sparte). Daraus bildet die Schnittstelle Kostenstelle und Projekt
    /// der Rundungszeile, wenn sie ein eigenes Konto trägt.
    /// </summary>
    public int CostCenter { get; init; }

    /// <summary>Erste Kontonummer der Erfolgsrechnung, mit der Kostenstelle und Projekt gebildet sind (<c>InvoiceSettings.ProfitAccountFrom</c>).</summary>
    public int ProfitAccountFrom { get; init; }

    /// <summary>
    /// Nummer des Bereichs des Kunden: «Projekt Belastung» interner Kunden ohne Belastungs-Dossier
    /// (<c>:1241-1247</c>). Aus der Momentaufnahme; leer, solange weder sie noch der Port des Kunden ihn führt.
    /// </summary>
    public int? CustomerDepartmentNumber { get; init; }

    /// <summary>
    /// Nummer des Dossiers des Referenzauftrags des ersten Auftrags der Rechnung: Ersatz für das
    /// Belastungs-Dossier (<c>:1152-1155</c>). Aus der Momentaufnahme, sonst aus den gespeicherten
    /// Aufträgen gebildet (<see cref="InvoiceLedgerParties"/>); leer ohne Referenzauftrag.
    /// </summary>
    public long? ReferenceOrderDossierNumber { get; init; }

    /// <summary>Zeitpunkt, zu dem die Rechnung angelegt wurde («erstellt» der Übergabezeilen).</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>
    /// Nummer des Erstellers des Entwurfs in der Buchhaltung («erstellt von», Original <c>intCreatedBy</c>);
    /// leer, solange die Benutzer keine führen.
    /// </summary>
    public int? CreatorLedgerNumber { get; init; }

    /// <summary>
    /// Nummer des Benutzers, der abgeschlossen hat, in der Buchhaltung («geändert von»). Leer, solange
    /// der Benutzer keine führt; die Schnittstelle nimmt dann die des Erstellers.
    /// </summary>
    public int? FinalizerLedgerNumber { get; init; }
}

/// <summary>Eine Position des Übergabesatzes (Entwurf 8.4).</summary>
/// <param name="PositionNumber">Laufende Nummer in der Reihenfolge der gespeicherten Zeilen (F-21).</param>
/// <param name="AccountNumber">Kontonummer der Position als Text.</param>
/// <param name="CostCenter">Kostenstelle: Bereich, bei Dossier-Nummer über 999 gefolgt von der dreistelligen Sparte (ohne Sparte nur der Bereich, wie das Original); 0 bei Bilanzkonto.</param>
/// <param name="Project">Projekt: Dossier-Nummer, ohne Dossier die Kostenstelle; 0 bei Bilanzkonto.</param>
/// <param name="GrossAmount">Gesamtbetrag der Zeile <b>mit</b> MwSt. in Hauswährung.</param>
/// <param name="GrossAmountForeign">Dasselbe in Fremdwährung.</param>
/// <param name="VatAmount">MwSt. der Zeile in Hauswährung, positiv.</param>
/// <param name="VatAmountForeign">MwSt. der Zeile in Fremdwährung, positiv.</param>
/// <param name="VatKey">Schlüssel des MwSt.-Codes.</param>
/// <param name="VatRatePercent">Satz der Zeile.</param>
/// <param name="ServiceDate">
/// Lieferdatum: der Stichtag, an dem der Satz der Position gilt (R-41: Stichtag der Position, sonst
/// Valutadatum, sonst Periodendatum). Das Original zieht das Datum nachträglich in die Gültigkeit des
/// Satzes (<c>:1480-1491</c>); im Nachbau liegt es durch die Wahl des Satzes am Stichtag schon darin.
/// </param>
/// <param name="Text">Die ersten 30 Zeichen des Positionstexts.</param>
/// <param name="IsAdvance">Akontoposition (R-50).</param>
/// <param name="IsRounding">Zusatzzeile «Rundungsdifferenz».</param>
public sealed record InvoiceLedgerLineDto(
    int PositionNumber,
    string AccountNumber,
    int CostCenter,
    long Project,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    decimal VatAmount,
    decimal VatAmountForeign,
    string VatKey,
    decimal VatRatePercent,
    DateOnly ServiceDate,
    string Text,
    bool IsAdvance,
    bool IsRounding);

/// <summary>Ein Übergabesatz in der Liste der Administratoren (Entwurf 4.13, 8.4).</summary>
/// <param name="InvoiceId">Die Rechnung.</param>
/// <param name="Number">Rechnungsnummer.</param>
/// <param name="Kind">Rechnung oder Gutschrift.</param>
/// <param name="InvoiceDate">Rechnungsdatum.</param>
/// <param name="CurrencyId">Währung der Rechnung.</param>
/// <param name="GrossAmount">Gesamtbetrag in Hauswährung.</param>
/// <param name="GrossAmountForeign">Gesamtbetrag in Fremdwährung.</param>
/// <param name="State">Stand der Übergabe.</param>
/// <param name="QueuedAt">Eingestellt am.</param>
/// <param name="ExportedAt">Von der Schnittstelle bestätigt am.</param>
/// <param name="Attempts">Anzahl gescheiterter Versuche.</param>
/// <param name="LastError">Meldung des letzten gescheiterten Versuchs.</param>
/// <param name="ExternalReference">Kennung des Satzes in der Zwischendatenbank.</param>
public sealed record LedgerExportDto(
    Guid InvoiceId,
    long? Number,
    InvoiceKind Kind,
    DateOnly InvoiceDate,
    Guid CurrencyId,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    LedgerExportState State,
    DateTimeOffset QueuedAt,
    DateTimeOffset? ExportedAt,
    int Attempts,
    string LastError,
    string ExternalReference);
