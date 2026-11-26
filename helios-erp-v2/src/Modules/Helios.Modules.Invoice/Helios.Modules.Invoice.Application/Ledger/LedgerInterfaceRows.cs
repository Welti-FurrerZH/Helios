using System.Globalization;
using FluentResults;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Application.Ledger;

// Die Zeilen der Zwischendatenbank der Buchhaltung, Feld für Feld wie das Original sie schreibt
// (Reg. C-070: die Zwischendatenbank bleibt bestehen). Fundstelle aller Felder:
// output/db/XS_ERP_V250_Welti/sql/procedures/usp_INVO_SaveInvoice.sql, Kopf :1174-1289,
// Position :1397-1529, Rundungszeile :1560-1660. Das Original fügt ohne Spaltenliste ein; die
// Reihenfolge der Felder hier ist deshalb die Reihenfolge der Spalten der Tabellen nach deren
// Identitätsspalte ID. Die Namen stammen aus den Kommentaren der Prozedur; «RechnungsNr» und
// «Mandant» sind als Spaltennamen belegt (usp_LazyAdminReexportInvoice.sql:25-26).
//
// Das Schreiben in die fremde Datenbank baut ein späteres Paket; es ruft Build und fügt die Zeilen
// unverändert ein.
//
// Rückweg: Das Original liest aus der Zwischendatenbank keinen Stand und keine Zahlung zurück. Die
// Liste der offenen Akonti (usp_PROJ_LL_GetOpenAkonto) liest offene Posten nur unter dem
// Datenbanknamen eines anderen Betriebs, das Lesen der Zahlungen in usp_INVOv2_InitGetInvoice ist
// auskommentiert. Gelesen wird nur beim erneuten Übergeben (usp_LazyAdminReexportInvoice): Besteht
// schon eine Kopf- oder Positionszeile mit demselben Mandanten und derselben Rechnungsnummer, bricht
// es ab. Dieser Schlüssel ist ExternalReference; die Rückmeldung an den Nachbau geschieht nur über
// ConfirmLedgerExport bzw. FailLedgerExport.

/// <summary>Was die Schnittstelle zur Buchhaltung festlegt (im Original fest eingebaut, F-14).</summary>
public sealed record LedgerInterfaceOptions
{
    /// <summary>Mandant der Buchhaltung: eine feste Zahl je Firma (<c>:1184-1187</c>). Pflicht.</summary>
    public int ClientNumber { get; init; }

    /// <summary>
    /// Konto der Zeile «Rundungsdifferenz». Leer = wie das Original das Konto der ersten Position
    /// samt deren Kostenstelle und Projekt; mit eigenem Konto gilt die Regel des Bilanzkontos für
    /// dieses Konto (Entwurf 4.13: das Konto legt das Schnittstellen-Paket fest).
    /// </summary>
    public string? RoundingAccountNumber { get; init; }
}

/// <summary>Eine Zeile der Tabelle <c>trtFakturaKopfDe</c> (Kopf der Rechnung), in der Reihenfolge der Spalten.</summary>
/// <param name="Status">Fest 1.</param>
/// <param name="TAart">Transaktionsart, fest 150.</param>
/// <param name="ExpTArt">Transaktionsart des Exports, fest 151.</param>
/// <param name="Mandant">Mandant der Buchhaltung.</param>
/// <param name="GB">Fest 0.</param>
/// <param name="BelegArt">«R» Rechnung, «G» Gutschrift.</param>
/// <param name="RechnungsNr">Rechnungsnummer.</param>
/// <param name="DebitorenNr">Debitorennummer des Kunden.</param>
/// <param name="DebitorenAdrNr">Adressnummer des Kunden.</param>
/// <param name="KontaktDebitor">Fest 0.</param>
/// <param name="FakturaAdressNr">Adressnummer der Rechnungsadresse, ohne eigene die des Kunden.</param>
/// <param name="KontaktFakturaAdr">Kontaktnummer der Rechnungsadresse; 0 ohne.</param>
/// <param name="KontierungsVorschlag">Kontierungsvorschlag des Kunden; ohne Angabe 1.</param>
/// <param name="ProjektNrBelastung">«Projekt Belastung» nach <see cref="LedgerInterfaceRows.ChargedProject"/>; leer möglich.</param>
/// <param name="FakturaDatum">Rechnungsdatum.</param>
/// <param name="FibuDatum">Valutadatum; leer, wenn die Rechnung keines trägt.</param>
/// <param name="DispoDatum">Rechnungsdatum.</param>
/// <param name="ZahlkonditionNr">Nummer der Zahlungskondition.</param>
/// <param name="ISO">ISO-Code der Währung (drei Zeichen).</param>
/// <param name="BelegTotalBW">Belegtotal in Belegwährung; bei der Gutschrift negativ.</param>
/// <param name="BelegTotalLW">Belegtotal in Landeswährung; bei der Gutschrift negativ.</param>
/// <param name="Kurs">Kurs × 100, mit allen Stellen (F-21).</param>
/// <param name="Bereich">Nummer des Bereichs.</param>
/// <param name="ESRVerfahren">1 nur beim Zahlschein «ESR» (Altdaten), sonst 0.</param>
/// <param name="ESRNr">Zahlungsreferenz; auch die QR-Referenz (Reg. C-002, F-21).</param>
/// <param name="Bemerkung">Dossier-Nummer, wenn die Rechnung Positionen aus Aufträgen trägt; sonst leer (60 Zeichen).</param>
/// <param name="Referenz">Name des Kunden (60 Zeichen).</param>
/// <param name="AbaVersion">Fest 0.</param>
/// <param name="BiUpdateMode">Fest 0 (Spalte <c>biUpdateMode</c>).</param>
/// <param name="BiLocked">Fest 0 (Spalte <c>biLocked</c>).</param>
/// <param name="BiCheck">Fest 0 (Spalte <c>biCheck</c>).</param>
/// <param name="Created">Angelegt am (Ortszeit).</param>
/// <param name="CreatedBy">Nummer des Erstellers in der Buchhaltung; 0 ohne.</param>
/// <param name="Modified">Abgeschlossen am (Ortszeit).</param>
/// <param name="ModifiedBy">Nummer des abschliessenden Benutzers in der Buchhaltung; 0 ohne.</param>
public sealed record LedgerHeadRow(
    int Status,
    int TAart,
    int ExpTArt,
    int Mandant,
    int GB,
    string BelegArt,
    long RechnungsNr,
    int DebitorenNr,
    int DebitorenAdrNr,
    int KontaktDebitor,
    int FakturaAdressNr,
    int KontaktFakturaAdr,
    int KontierungsVorschlag,
    long? ProjektNrBelastung,
    DateTime FakturaDatum,
    DateTime? FibuDatum,
    DateTime DispoDatum,
    int ZahlkonditionNr,
    string ISO,
    decimal BelegTotalBW,
    decimal BelegTotalLW,
    decimal Kurs,
    int Bereich,
    int ESRVerfahren,
    string ESRNr,
    string Bemerkung,
    string Referenz,
    int AbaVersion,
    int BiUpdateMode,
    int BiLocked,
    int BiCheck,
    DateTime Created,
    int CreatedBy,
    DateTime Modified,
    int ModifiedBy);

/// <summary>Eine Zeile der Tabelle <c>trtFakturaPositionDe</c> (Position der Rechnung), in der Reihenfolge der Spalten.</summary>
/// <param name="Status">Fest 1.</param>
/// <param name="TArt">Transaktionsart, fest 160.</param>
/// <param name="ExpTArt">Transaktionsart des Exports, fest 161.</param>
/// <param name="Mandant">Mandant der Buchhaltung.</param>
/// <param name="GB">Fest 0.</param>
/// <param name="RechnungsNr">Rechnungsnummer.</param>
/// <param name="PosNr">Laufende Nummer je Rechnung.</param>
/// <param name="Konto">Kontonummer der Position als Zahl.</param>
/// <param name="Kostenstelle">Kostenstelle; 0 bei Bilanzkonto.</param>
/// <param name="Projekt">Dossier-Nummer, ohne Dossier die Kostenstelle; 0 bei Bilanzkonto.</param>
/// <param name="BetragPositionBW">Gesamtbetrag der Zeile mit MwSt. in Belegwährung; bei der Gutschrift negativ.</param>
/// <param name="BetragPositionLW">Dasselbe in Landeswährung.</param>
/// <param name="BetragMWStBW">MwSt. der Zeile × −1 in Belegwährung; bei der Gutschrift positiv.</param>
/// <param name="BetragMWStLW">Dasselbe in Landeswährung.</param>
/// <param name="MWStCode">Schlüssel des MwSt.-Codes.</param>
/// <param name="MWStSatz">Satz der Zeile.</param>
/// <param name="Lieferdatum">Lieferdatum.</param>
/// <param name="Bemerkung">30 Zeichen des Positionstexts; in der Rundungszeile «Rundungsdifferenz».</param>
/// <param name="AbaVersion">Fest 0.</param>
/// <param name="BiUpdateMode">Fest 0 (Spalte <c>biUpdateMode</c>).</param>
/// <param name="BiLocked">Fest 0 (Spalte <c>biLocked</c>).</param>
/// <param name="BiCheck">Fest 0 (Spalte <c>biCheck</c>).</param>
/// <param name="Created">Angelegt am (Ortszeit).</param>
/// <param name="CreatedBy">Nummer des Erstellers in der Buchhaltung; 0 ohne.</param>
/// <param name="Modified">Abgeschlossen am (Ortszeit).</param>
/// <param name="ModifiedBy">Nummer des abschliessenden Benutzers in der Buchhaltung; 0 ohne.</param>
public sealed record LedgerPositionRow(
    int Status,
    int TArt,
    int ExpTArt,
    int Mandant,
    int GB,
    long RechnungsNr,
    int PosNr,
    int Konto,
    int Kostenstelle,
    long Projekt,
    decimal BetragPositionBW,
    decimal BetragPositionLW,
    decimal BetragMWStBW,
    decimal BetragMWStLW,
    string MWStCode,
    decimal MWStSatz,
    DateTime Lieferdatum,
    string Bemerkung,
    int AbaVersion,
    int BiUpdateMode,
    int BiLocked,
    int BiCheck,
    DateTime Created,
    int CreatedBy,
    DateTime Modified,
    int ModifiedBy);

/// <summary>Die Zeilen einer Rechnung für die beiden Tabellen der Zwischendatenbank.</summary>
/// <param name="Head">Die Kopfzeile.</param>
/// <param name="Positions">Die Positionszeilen in der Reihenfolge ihrer Nummer.</param>
public sealed record LedgerInterfaceRowSet(LedgerHeadRow Head, IReadOnlyList<LedgerPositionRow> Positions);

/// <summary>
/// Bildet aus dem neutralen Übergabesatz die Zeilen der beiden Tabellen (reine Funktion). Setzt, was
/// nach Entwurf 4.13 die Schnittstelle setzt: feste Transaktionsarten, Mandant, Vorzeichen der
/// Gutschrift, Vorzeichen der MwSt., Wahl der Belegwährung und «Projekt Belastung».
/// </summary>
public static class LedgerInterfaceRows
{
    public const string TableHead = "trtFakturaKopfDe";

    public const string TablePosition = "trtFakturaPositionDe";

    /// <summary>Status jeder neuen Zeile.</summary>
    public const int NewStatus = 1;

    public const int HeadTransactionKind = 150;

    public const int HeadExportTransactionKind = 151;

    public const int PositionTransactionKind = 160;

    public const int PositionExportTransactionKind = 161;

    public const string InvoiceDocumentKind = "R";

    public const string CreditNoteDocumentKind = "G";

    public const string RoundingText = "Rundungsdifferenz";

    public const int HeadTextMaxLength = 60;

    public const int PositionTextMaxLength = 30;

    public const int IsoCodeLength = 3;

    /// <summary>Kontierungsvorschlag, wenn der Kunde keinen trägt (<c>:1197</c>).</summary>
    public const int DefaultAccountProposal = 1;

    /// <summary>Kontogrenze, wenn der Übergabesatz keine nennt (Vorgabe von <c>InvoiceSettings.ProfitAccountFrom</c>).</summary>
    public const int DefaultProfitAccountFrom = 3000;

    public const string ClientMissingRule = "invoice.ledger.client_missing";

    public const string NumberMissingRule = "invoice.ledger.number_missing";

    public const string AccountInvalidRule = "invoice.ledger.account_invalid";

    // Das Original schreibt Ortszeit ohne Zeitzone (datetime).
    private static readonly TimeZoneInfo _swissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>
    /// Die Zeilen einer Rechnung. Scheitert, wenn der Mandant oder die Rechnungsnummer fehlt oder eine
    /// Kontonummer keine Zahl ist (das Original bricht dort mit einem Umwandlungsfehler ab).
    /// </summary>
    public static Result<LedgerInterfaceRowSet> Build(InvoiceLedgerRecordDto record, LedgerInterfaceOptions options)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(options);
        if (options.ClientNumber <= 0)
        {
            return Result.Fail<LedgerInterfaceRowSet>(LedgerErrors.Rule(ClientMissingRule, "Der Mandant der Buchhaltung ist nicht eingestellt."));
        }

        if (record.Number <= 0)
        {
            return Result.Fail<LedgerInterfaceRowSet>(LedgerErrors.Rule(NumberMissingRule, "Die Rechnung trägt keine Nummer und kann nicht übergeben werden."));
        }

        var sign = record.Kind == InvoiceKind.Invoice ? 1m : -1m;
        var useHomeAmounts = record.ExchangeRate == 1m;
        var created = ToLocal(record.CreatedAt == default ? record.FinalizedAt : record.CreatedAt);
        var modified = ToLocal(record.FinalizedAt);
        var createdBy = record.CreatorLedgerNumber ?? 0;
        var modifiedBy = record.FinalizerLedgerNumber ?? createdBy;

        var positions = new List<LedgerPositionRow>(record.Lines.Count);
        foreach (var line in record.Lines)
        {
            var ownRoundingAccount = line.IsRounding && !string.IsNullOrWhiteSpace(options.RoundingAccountNumber);
            var accountText = ownRoundingAccount ? options.RoundingAccountNumber : line.AccountNumber;
            if (!TryAccount(accountText, out var account))
            {
                return Result.Fail<LedgerInterfaceRowSet>(LedgerErrors.Rule(
                    AccountInvalidRule,
                    string.Create(CultureInfo.InvariantCulture, $"Position {line.PositionNumber}: Die Kontonummer «{accountText}» ist keine Zahl.")));
            }

            // Mit eigenem Konto gilt die Regel des Bilanzkontos für dieses Konto, nicht für das der ersten Position.
            var (project, costCenter) = ownRoundingAccount
                ? LedgerCostCenter.Project(
                    record.DossierNumber,
                    record.CostCenter,
                    accountText,
                    record.ProfitAccountFrom > 0 ? record.ProfitAccountFrom : DefaultProfitAccountFrom)
                : (line.Project, line.CostCenter);

            // Die Rundungszeile entsteht nur in Hauswährung und trägt in beiden Spalten denselben Betrag (:1612-1613).
            var amountDocument = line.IsRounding || useHomeAmounts ? line.GrossAmount : line.GrossAmountForeign;
            var vatDocument = line.IsRounding ? 0m : useHomeAmounts ? line.VatAmount : line.VatAmountForeign;
            var vatHome = line.IsRounding ? 0m : line.VatAmount;
            positions.Add(new LedgerPositionRow(
                NewStatus,
                PositionTransactionKind,
                PositionExportTransactionKind,
                options.ClientNumber,
                0,
                record.Number,
                line.PositionNumber,
                account,
                costCenter,
                project,
                Money(amountDocument * sign),
                Money(line.GrossAmount * sign),
                Money(vatDocument * -1m * sign),
                Money(vatHome * -1m * sign),
                line.VatKey ?? string.Empty,
                line.VatRatePercent,
                line.ServiceDate.ToDateTime(TimeOnly.MinValue),
                line.IsRounding ? RoundingText : Limit(line.Text, PositionTextMaxLength),
                0,
                0,
                0,
                0,
                created,
                createdBy,
                modified,
                modifiedBy));
        }

        var totalDocument = useHomeAmounts || record.IsBaseCurrency ? record.GrossAmount : record.GrossAmountForeign;
        var invoiceDate = record.InvoiceDate.ToDateTime(TimeOnly.MinValue);
        var head = new LedgerHeadRow(
            NewStatus,
            HeadTransactionKind,
            HeadExportTransactionKind,
            options.ClientNumber,
            0,
            record.Kind == InvoiceKind.Invoice ? InvoiceDocumentKind : CreditNoteDocumentKind,
            record.Number,
            record.CustomerNumber,
            record.CustomerAddressNumber,
            0,
            record.InvoiceAddressNumber != 0 ? record.InvoiceAddressNumber : record.CustomerAddressNumber,
            record.InvoiceContactNumber,
            record.AccountProposalNumber > 0 ? record.AccountProposalNumber : DefaultAccountProposal,
            ChargedProject(
                record.HasOrderLines,
                record.AccountProposalNumber,
                record.TargetDossierNumber,
                record.ReferenceOrderDossierNumber,
                record.CustomerDepartmentNumber,
                record.DossierNumber),
            invoiceDate,
            record.ValueDate?.ToDateTime(TimeOnly.MinValue),
            invoiceDate,
            record.PaymentTermNumber,
            Limit(record.CurrencyIsoCode, IsoCodeLength),
            Money(totalDocument * sign),
            Money(record.GrossAmount * sign),
            record.ExchangeRate * 100m,
            record.DepartmentNumber,
            record.PaymentSlipKind == PaymentSlipKind.LegacyEsr ? 1 : 0,
            record.PaymentReference ?? string.Empty,
            record.HasOrderLines && record.DossierNumber != 0
                ? record.DossierNumber.ToString(CultureInfo.InvariantCulture)
                : string.Empty,
            Limit(record.CustomerName, HeadTextMaxLength),
            0,
            0,
            0,
            0,
            created,
            createdBy,
            modified,
            modifiedBy);

        return Result.Ok(new LedgerInterfaceRowSet(head, positions));
    }

    /// <summary>
    /// «Projekt Belastung» der Kopfzeile (<c>usp_INVO_SaveInvoice.sql:1150-1155</c>, <c>:1230-1260</c>):
    /// Referenz ist die Nummer des Belastungs-Dossiers, ohne sie die Dossier-Nummer des Referenzauftrags
    /// des ersten Auftrags. Mit Referenz gilt immer sie. Ohne Referenz: bei einer Rechnung mit
    /// Auftragspositionen an einen internen Kunden (Kontierungsvorschlag 20 oder 30) die Nummer des
    /// Bereichs des Kunden (leer, wenn er keinen hat), sonst die Dossier-Nummer der Rechnung.
    /// </summary>
    public static long? ChargedProject(
        bool hasOrderLines,
        int accountProposalNumber,
        long? targetDossierNumber,
        long? referenceOrderDossierNumber,
        int? customerDepartmentNumber,
        long dossierNumber)
    {
        var reference = targetDossierNumber is { } target && target != 0 ? target : referenceOrderDossierNumber ?? 0;
        if (reference != 0)
        {
            return reference;
        }

        return hasOrderLines && accountProposalNumber is 20 or 30
            ? customerDepartmentNumber
            : dossierNumber;
    }

    /// <summary>
    /// Kennung der übergebenen Rechnung in der Zwischendatenbank: Mandant und Rechnungsnummer, der
    /// Schlüssel, über den das Original eine doppelte Übergabe erkennt
    /// (<c>usp_LazyAdminReexportInvoice.sql:25-27</c>). Gedacht für <see cref="ConfirmLedgerExport"/>.
    /// </summary>
    public static string ExternalReference(LedgerHeadRow head)
    {
        ArgumentNullException.ThrowIfNull(head);
        return string.Create(CultureInfo.InvariantCulture, $"{head.Mandant}-{head.RechnungsNr}");
    }

    /// <summary>Kontonummer als Zahl (<c>:1424</c>); leer ergibt 0.</summary>
    private static bool TryAccount(string? accountNumber, out int account)
    {
        account = 0;
        var text = (accountNumber ?? string.Empty).Trim();
        return text.Length == 0 || int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out account);
    }

    private static decimal Money(decimal value) => Math.Round(value, InvoiceValues.MoneyScale, MidpointRounding.AwayFromZero);

    private static string Limit(string? value, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    private static DateTime ToLocal(DateTimeOffset moment) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(moment, _swissTime).DateTime, DateTimeKind.Unspecified);
}
