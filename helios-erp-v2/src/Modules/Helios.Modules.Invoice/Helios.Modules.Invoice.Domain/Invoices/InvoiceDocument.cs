using System.Globalization;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Invoice.Domain.Invoices;

/// <summary>
/// Die Rechnung (Tabelle <c>invoice.invoices</c>; Altsystem <c>tblInvoice</c>; Entwurf 3.1). Sie wird
/// mit ihren Positionen als Ganzes geladen und gespeichert. Der Typ heisst nicht <c>Invoice</c>,
/// weil der Compiler diesen Namen im Modul als Namensraum liest.
/// </summary>
/// <remarks>
/// <para>
/// Statusmodell (3.7, R-70): Entwurf 35 → definitiv 45, kein Weg zurück. Jede Änderung einer
/// Rechnung im Status 40 oder 45 lehnt das Aggregat ab, auch das Löschen – der Schutz liegt hier und
/// nicht nur in der Oberfläche (F-10). Ausgenommen sind das Journal und der Stand der Übergabe.
/// </para>
/// <para>
/// Gerechnet wird ausserhalb (<see cref="InvoiceAmounts.Calculate"/>); das Aggregat übernimmt das
/// Ergebnis. Übernommene definitive Rechnungen tragen die Beträge des Altsystems und werden nie neu
/// gerechnet (7.2). <see cref="Revision"/> zählt die Änderungen, damit auch eine Änderung nur an
/// Positionen die Versionsmarke der Rechnung wechselt.
/// </para>
/// </remarks>
public sealed class InvoiceDocument : AuditableEntity<InvoiceDocumentId>, ISoftDeleteStamp
{
    private readonly List<InvoiceLine> _lines = [];
    private readonly List<InvoiceVatTotal> _vatTotals = [];
    private readonly List<InvoiceAdvanceDeduction> _advanceDeductions = [];
    private readonly List<InvoiceJournalEntry> _journal = [];

    private InvoiceDocument(InvoiceDocumentId id)
        : base(id)
    {
    }

    private InvoiceDocument()
    {
    }

    /// <summary>Rechnungsnummer; leer, solange Entwurf (R-60).</summary>
    public long? Number { get; private set; }

    public InvoiceKind Kind { get; private set; } = InvoiceKind.Invoice;

    /// <summary>Status: <see cref="InvoiceStatus"/> (35, 45; 40 nur aus Altdaten).</summary>
    public int Status { get; private set; } = InvoiceStatus.Draft;

    /// <summary>«Gutschrifts-Dossier». Leer (<see cref="Guid.Empty"/>) nur bei übernommenen Rechnungen ohne Dossier.</summary>
    public Guid DossierId { get; private set; }

    /// <summary>«Belastungs-Dossier».</summary>
    public Guid? TargetDossierId { get; private set; }

    public Guid DepartmentId { get; private set; }

    public Guid? BranchId { get; private set; }

    public Guid ResponsibleUserId { get; private set; }

    public Guid CustomerId { get; private set; }

    /// <summary>Rechnungsadresse; leer = Kundenadresse.</summary>
    public Guid? InvoiceAddressId { get; private set; }

    public Guid? InvoiceContactId { get; private set; }

    /// <summary>«Adresse (alternativ)»: reiner Text; ersetzt im Druck den Adressblock, wenn er druckbare Zeichen enthält.</summary>
    public string AddressText { get; private set; } = string.Empty;

    public string Language { get; private set; } = InvoiceLanguages.Default;

    public DateOnly InvoiceDate { get; private set; }

    public DateOnly? ValueDate { get; private set; }

    public DateOnly PeriodEndDate { get; private set; }

    public int PaymentTermNumber { get; private set; }

    public Guid CurrencyId { get; private set; }

    /// <summary>Voller Kurs, <c>decimal(18,6)</c>.</summary>
    public decimal ExchangeRate { get; private set; } = 1m;

    /// <summary>MwSt.-Code des Kopfs: Vorgabe für die Positionen (R-40).</summary>
    public Guid VatCodeId { get; private set; }

    public Guid BankId { get; private set; }

    public PaymentSlipKind PaymentSlipKind { get; private set; } = PaymentSlipKind.Qr;

    public PaymentReferenceType PaymentReferenceType { get; private set; }

    /// <summary>Zahlungsreferenz ohne Leerzeichen; gesetzt ab Status 45 mit Zahlteil.</summary>
    public string PaymentReference { get; private set; } = string.Empty;

    public decimal DiscountPercent { get; private set; }
    public decimal Discount2Percent { get; private set; }
    public decimal Discount3Percent { get; private set; }
    public decimal Discount4Percent { get; private set; }

    /// <summary>Kopftext, formatierter Text.</summary>
    public string HeaderText { get; private set; } = string.Empty;

    /// <summary>Fusstext, formatierter Text.</summary>
    public string FooterText { get; private set; } = string.Empty;

    public decimal NetAmount { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal VatAmount { get; private set; }
    public decimal GrossAmount { get; private set; }

    /// <summary>Akonto: eine Eingabe, die nur den Zahlbetrag mindert (R-51).</summary>
    public decimal AdvanceAmount { get; private set; }

    public decimal NetAmountForeign { get; private set; }
    public decimal DiscountAmountForeign { get; private set; }
    public decimal VatAmountForeign { get; private set; }
    public decimal GrossAmountForeign { get; private set; }
    public decimal AdvanceAmountForeign { get; private set; }

    /// <summary>Rundung: Betrag, der zum Gesamtbetrag führt (R-36; im Original mit umgekehrtem Vorzeichen).</summary>
    public decimal RoundingDifference { get; private set; }

    public bool IsSeries { get; private set; }

    public Guid? SeriesRunId { get; private set; }

    /// <summary>Rechnung, aus der die Gutschrift entstand (R-76).</summary>
    public Guid? SourceInvoiceId { get; private set; }

    public DateTimeOffset? FinalizedAt { get; private set; }

    public Guid? FinalizedByUserId { get; private set; }

    /// <summary>Momentaufnahme des Debitors; ab Status 45, bei übernommenen leer (3.6, 7.2).</summary>
    public InvoiceDebtorSnapshot? DebtorSnapshot { get; private set; }

    /// <summary>Momentaufnahme der Zahlungsangaben; ab Status 45, bei übernommenen leer.</summary>
    public InvoicePaymentSnapshot? PaymentSnapshot { get; private set; }

    public LedgerExportState LedgerExportState { get; private set; }

    public DateTimeOffset? LedgerExportedAt { get; private set; }

    /// <summary>Übernommene Rechnung, deren Beträge nie neu gerechnet werden; ein übernommener Entwurf verliert das Kennzeichen beim ersten Speichern.</summary>
    public bool IsLegacy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intInvoiceID</c>).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Zähler der Änderungen (wechselt die Versionsmarke auch bei Änderungen nur an Unterzeilen).</summary>
    public int Revision { get; private set; }

    /// <summary>Die Positionen in ihrer Reihenfolge (nur nach <c>GetWithLinesAsync</c> geladen).</summary>
    public IReadOnlyList<InvoiceLine> Lines => [.. _lines.OrderBy(line => line.Sequence).ThenBy(line => line.Id.Value)];

    /// <summary>MwSt.-Summen je Code und Satz: höchster Satz zuerst, ohne Satz zuletzt.</summary>
    public IReadOnlyList<InvoiceVatTotal> VatTotals =>
        [.. _vatTotals.OrderByDescending(total => total.RatePercent.HasValue).ThenByDescending(total => total.RatePercent).ThenBy(total => total.VatCodeId)];

    /// <summary>Abzüge von Akontorechnungen (R-52).</summary>
    public IReadOnlyCollection<InvoiceAdvanceDeduction> AdvanceDeductions => _advanceDeductions.AsReadOnly();

    /// <summary>
    /// Journaleinträge, die in diesem Arbeitsgang angefügt wurden. Das gespeicherte Journal liefert
    /// <c>IInvoiceRepository.ListJournalAsync</c>; es wird nicht mit der Rechnung geladen.
    /// </summary>
    public IReadOnlyCollection<InvoiceJournalEntry> Journal => _journal.AsReadOnly();

    /// <summary>Übergabesatz an die Buchhaltung; leer, solange keiner besteht.</summary>
    public InvoiceLedgerExport? LedgerExport { get; private set; }

    /// <summary>Entwurf (Status 35): änderbar und löschbar.</summary>
    public bool IsDraft => InvoiceStatusRules.CanEdit(Status);

    /// <summary>Definitiv (Status 45).</summary>
    public bool IsFinal => Status == InvoiceStatus.Final;

    /// <summary>Gesperrt: Status 40 oder 45 (R-70).</summary>
    public bool IsLocked => InvoiceStatusRules.IsLocked(Status);

    /// <summary>Zu bezahlen: <c>max(0, GrossAmount − AdvanceAmount)</c> (R-37).</summary>
    public decimal PayableAmount => Math.Max(0m, GrossAmount - AdvanceAmount);

    /// <summary>Zu bezahlen in Fremdwährung.</summary>
    public decimal PayableAmountForeign => Math.Max(0m, GrossAmountForeign - AdvanceAmountForeign);

    /// <summary>
    /// Auftragspositionen, die diese Rechnung besetzt hält: Zeilen mit <c>OrderPositionId</c>, ausser
    /// den Abschriften einer Gutschrift (R-73, R-76: der Bezug bleibt bei der ursprünglichen Rechnung; F-25).
    /// </summary>
    public IReadOnlyList<Guid> ReservedOrderPositionIds =>
        [.. _lines.Where(line => line.ReservesOrderPosition).Select(line => line.OrderPositionId!.Value).Distinct()];

    /// <summary>Legt einen Entwurf ohne Positionen an (Status 35, ohne Nummer, alle Beträge 0).</summary>
    /// <param name="id">Id der Rechnung; entsteht vor dem ersten Aufruf des Auftrags (5.4).</param>
    /// <param name="header">Kopf; die Pflichtfelder aus R-71 müssen gesetzt sein.</param>
    public static InvoiceDocument CreateDraft(InvoiceDocumentId id, InvoiceHeaderData header)
    {
        ArgumentNullException.ThrowIfNull(header);
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Rechnung braucht eine Id.", nameof(id));
        }

        var invoice = new InvoiceDocument(id) { Status = InvoiceStatus.Draft, LedgerExportState = LedgerExportState.NotRequired };
        invoice.ApplyHeader(header, lenient: false);
        return invoice;
    }

    /// <summary>
    /// Ersetzt Kopf, Zeilen, Perioden, Abzüge und Beträge eines Entwurfs. Bestehende Zeilen (gleiche
    /// <see cref="InvoiceLineData.Id"/>) werden geändert, fehlende entfernt, neue angefügt. Die Beträge
    /// kommen aus <paramref name="amounts"/> (Schlüssel = Id der Zeile); Beträge aus einer Anfrage
    /// werden nie übernommen (5.3).
    /// </summary>
    /// <exception cref="Helios.Shared.Domain.Exceptions.BusinessRuleViolationException">
    /// Status ≠ 35 (<see cref="InvoiceRules.NotEditable"/>), fehlendes Pflichtfeld, doppelte Zeile,
    /// Beträge passen nicht zu den Zeilen, ungültiger Akonto-Abzug.
    /// </exception>
    public void ReplaceDraft(
        InvoiceHeaderData header,
        IReadOnlyList<InvoiceLineData> lines,
        IReadOnlyList<InvoiceAdvanceDeductionData> deductions,
        InvoiceAmountsResult amounts)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(deductions);
        ArgumentNullException.ThrowIfNull(amounts);
        EnsureDraft();

        var amountsByKey = MatchAmounts(lines.Select(line => line.Id.Value).ToList(), amounts);

        ApplyHeader(header, lenient: false);
        SyncLines(lines, amountsByKey);
        SyncDeductions(deductions);
        ApplyTotals(amounts);

        // Ein übernommener Entwurf ist ab dem ersten Speichern eine gewöhnliche Rechnung (7.2).
        IsLegacy = false;
        Revision++;
    }

    /// <summary>
    /// Schliesst den Entwurf ab (R-74, R-75): übernimmt die neu gerechneten Beträge, setzt Nummer,
    /// Rechnungsdatum, Referenz, Momentaufnahmen und Status 45, legt den Übergabesatz an und schreibt
    /// das Journal. Aufzurufen innerhalb von <c>IInvoiceFinalizeTransaction</c>.
    /// </summary>
    /// <param name="number">Rechnungsnummer aus <see cref="IInvoiceNumberAllocator"/>; grösser als 0.</param>
    /// <param name="invoiceDate">Rechnungsdatum (heute).</param>
    /// <param name="referenceType">Referenzart; <see cref="PaymentReferenceType.None"/> ohne Zahlteil.</param>
    /// <param name="paymentReference">Referenz ohne Leerzeichen; geprüft nach R-62 bzw. R-64.</param>
    /// <param name="debtor">Momentaufnahme des Debitors.</param>
    /// <param name="payment">Momentaufnahme der Zahlungsangaben.</param>
    /// <param name="amounts">Neu gerechnete Beträge zu den gespeicherten Zeilen.</param>
    /// <param name="userId">Wer abschliesst.</param>
    /// <param name="at">Zeitpunkt.</param>
    /// <param name="queueLedgerExport">Übergabesatz «wartet» anlegen (<c>InvoiceSettings.LedgerExportEnabled</c>).</param>
    /// <exception cref="Helios.Shared.Domain.Exceptions.BusinessRuleViolationException">Eine Bedingung aus R-74 ist verletzt.</exception>
    public void Finalize(
        long number,
        DateOnly invoiceDate,
        PaymentReferenceType referenceType,
        string paymentReference,
        InvoiceDebtorSnapshot debtor,
        InvoicePaymentSnapshot payment,
        InvoiceAmountsResult amounts,
        Guid userId,
        DateTimeOffset at,
        bool queueLedgerExport)
    {
        ArgumentNullException.ThrowIfNull(debtor);
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(amounts);
        EnsureDraft();

        if (number <= 0)
        {
            throw InvoiceRules.Violation(InvoiceRules.NumberInvalid, "Die Rechnungsnummer muss grösser als 0 sein.");
        }

        var obstacle = InvoiceStatusRules.FinalizeObstacles(this, amounts).FirstOrDefault();
        if (obstacle is not null)
        {
            throw InvoiceRules.Violation(obstacle.Rule, obstacle.Message);
        }

        var reference = CheckReference(referenceType, paymentReference);
        CheckPaymentSlip(referenceType, reference, debtor, payment);
        var amountsByKey = MatchAmounts(_lines.Select(line => line.Id.Value).ToList(), amounts);
        foreach (var line in _lines)
        {
            line.ApplyAmounts(amountsByKey[line.Id.Value]);
        }

        ApplyTotals(amounts);

        Number = number;
        InvoiceDate = invoiceDate;
        PaymentReferenceType = referenceType;
        PaymentReference = reference;
        DebtorSnapshot = debtor;
        PaymentSnapshot = payment;
        Status = InvoiceStatus.Final;
        FinalizedAt = at.ToUniversalTime();
        FinalizedByUserId = InvoiceValues.OptionalId(userId);
        IsLegacy = false;
        LedgerExportedAt = null;

        var numberText = number.ToString(CultureInfo.InvariantCulture);
        AddJournal(InvoiceJournalKind.Finalized, at, userId, $"Rechnung Nr. {numberText} definitiv erstellt.");

        if (queueLedgerExport)
        {
            LedgerExport = InvoiceLedgerExport.Queue(Id, at);
            LedgerExportState = LedgerExportState.Pending;
            AddJournal(InvoiceJournalKind.LedgerQueued, at, userId, "Übergabe an die Buchhaltung wartet.");
        }
        else
        {
            LedgerExportState = LedgerExportState.NotRequired;
        }

        Revision++;
    }

    /// <summary>
    /// Die Buchhaltung hat die Rechnung übernommen (4.13): Zustand <see cref="LedgerExportState.Exported"/>.
    /// Wiederholbar: Ein bereits bestätigter Satz bleibt unverändert.
    /// </summary>
    public void ConfirmLedgerExport(DateTimeOffset at, string externalReference)
    {
        var export = RequireLedgerExport();
        if (export.State == LedgerExportState.Exported)
        {
            return;
        }

        export.Confirm(at, externalReference);
        LedgerExportState = LedgerExportState.Exported;
        LedgerExportedAt = export.ExportedAt;
        AddJournal(InvoiceJournalKind.LedgerExported, at, null, export.ExternalReference);
        Revision++;
    }

    /// <summary>
    /// Die Übergabe ist gescheitert (4.13): Zustand <see cref="LedgerExportState.Failed"/>, Zähler der
    /// Versuche + 1. Wiederholbar. Ein bestätigter Satz wird nicht mehr als gescheitert gemeldet.
    /// </summary>
    /// <param name="message">Meldung der Schnittstelle.</param>
    /// <param name="at">Zeitpunkt für das Journal; ohne Angabe entsteht kein Journaleintrag.</param>
    public void FailLedgerExport(string message, DateTimeOffset? at = null)
    {
        var export = RequireLedgerExport();
        if (export.State == LedgerExportState.Exported)
        {
            throw InvoiceRules.Violation(InvoiceRules.LedgerAlreadyExported, "Die Rechnung ist bereits an die Buchhaltung übergeben.");
        }

        export.Fail(message);
        LedgerExportState = LedgerExportState.Failed;
        if (at is { } failedAt)
        {
            AddJournal(InvoiceJournalKind.LedgerFailed, failedAt, null, export.LastError);
        }

        Revision++;
    }

    /// <summary>
    /// Stellt die Übergabe wieder ein (nur Administratoren, 4.13): Zustand
    /// <see cref="LedgerExportState.Pending"/>. Eine definitive Rechnung ohne Übergabesatz (Übergabe
    /// war ausgeschaltet) erhält einen. Übernommene Rechnungen werden nie erneut geliefert.
    /// </summary>
    /// <param name="at">Zeitpunkt des Einstellens; ohne Angabe bleibt der bisherige bzw. gilt der des Abschliessens.</param>
    public void RequeueLedgerExport(DateTimeOffset? at = null)
    {
        if (Status != InvoiceStatus.Final || IsLegacy || LedgerExportState == LedgerExportState.LegacyAssumed)
        {
            throw InvoiceRules.Violation(InvoiceRules.LedgerNotQueued, "Nur eine im Nachbau abgeschlossene Rechnung kann an die Buchhaltung übergeben werden.");
        }

        if (LedgerExport is null)
        {
            LedgerExport = InvoiceLedgerExport.Queue(Id, at ?? FinalizedAt ?? CreatedAt);
        }
        else
        {
            LedgerExport.Requeue(at);
        }

        LedgerExportState = LedgerExportState.Pending;
        LedgerExportedAt = null;
        if (at is { } queuedAt)
        {
            AddJournal(InvoiceJournalKind.LedgerQueued, queuedAt, null, "Übergabe an die Buchhaltung erneut eingestellt.");
        }

        Revision++;
    }

    /// <summary>
    /// Bereitet das Löschen vor (R-78): nur aus Status 35; entfernt die Akonto-Abzüge. Gelöscht wird
    /// logisch über <c>IInvoiceRepository.Remove</c>, das diese Methode selbst aufruft.
    /// </summary>
    /// <exception cref="Helios.Shared.Domain.Exceptions.BusinessRuleViolationException">Status ≠ 35 (<see cref="InvoiceRules.NotDeletable"/>).</exception>
    public void MarkDeleted()
    {
        EnsureDeletable();
        if (_advanceDeductions.Count > 0)
        {
            _advanceDeductions.Clear();
            Revision++;
        }
    }

    /// <summary>
    /// Der Löschstempel der Persistenz. Er prüft den Status selbst: Eine Rechnung im Status 40 oder 45
    /// lässt sich auf keinem Weg löschen (F-10).
    /// </summary>
    public new void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        EnsureDeletable();
        base.MarkDeleted(deletedAt, deletedBy);
    }

    /// <inheritdoc cref="MarkDeleted(DateTimeOffset, string)" />
    void ISoftDeleteStamp.MarkDeleted(DateTimeOffset deletedAt, string deletedBy) => MarkDeleted(deletedAt, deletedBy);

    /// <summary>Fügt einen Journaleintrag an (in jedem Status: gedruckt, gemailt, Gutschrift angelegt, Aufträge geschlossen, gelöscht).</summary>
    public InvoiceJournalEntry AddJournal(InvoiceJournalKind kind, DateTimeOffset at, Guid? userId, string? text)
    {
        var entry = InvoiceJournalEntry.Create(Id, kind, at, userId, text);
        _journal.Add(entry);
        return entry;
    }

    /// <summary>
    /// Übernahme (7.2, 7.4): legt eine Rechnung des Altsystems an, ohne Regeln und ohne Rechnen. Kopf,
    /// Positionen, Perioden und alle Beträge bleiben wie gespeichert; zu lange Texte werden gekürzt,
    /// leere Verweise sind zulässig, Momentaufnahmen nur, wenn die Übernahme sie mitgibt (nie bei einem
    /// Entwurf). Status 40 und 45 sind unveränderliche
    /// Belege; ein Entwurf (35) wird beim ersten Speichern im Nachbau neu gerechnet.
    /// </summary>
    public static InvoiceDocument ImportLegacy(InvoiceLegacyData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var status = data.Status is InvoiceStatus.Draft or InvoiceStatus.LegacyClosed or InvoiceStatus.Final
            ? data.Status
            : data.Number is > 0 ? InvoiceStatus.Final : InvoiceStatus.Draft;

        var invoice = new InvoiceDocument(data.Id.IsEmpty ? InvoiceDocumentId.New() : data.Id)
        {
            IsLegacy = true,
            LegacyId = data.LegacyId,
            Status = status,
            Number = data.Number is > 0 ? data.Number : null,
        };

        invoice.ApplyHeader(data.Header ?? new InvoiceHeaderData(), lenient: true);

        invoice.NetAmount = LegacyMoney(data.NetAmount);
        invoice.DiscountAmount = LegacyMoney(data.DiscountAmount);
        invoice.VatAmount = LegacyMoney(data.VatAmount);
        invoice.GrossAmount = LegacyMoney(data.GrossAmount);
        invoice.NetAmountForeign = LegacyMoney(data.NetAmountForeign);
        invoice.DiscountAmountForeign = LegacyMoney(data.DiscountAmountForeign);
        invoice.VatAmountForeign = LegacyMoney(data.VatAmountForeign);
        invoice.GrossAmountForeign = LegacyMoney(data.GrossAmountForeign);
        invoice.RoundingDifference = Math.Clamp(
            Math.Round(data.RoundingDifference, InvoiceValues.MoneyScale, MidpointRounding.AwayFromZero),
            -InvoiceValues.RoundingMax,
            InvoiceValues.RoundingMax);

        invoice.PaymentReferenceType = data.PaymentReferenceType;
        invoice.PaymentReference = InvoiceValues.Truncate((data.PaymentReference ?? string.Empty).Trim(), InvoiceValues.PaymentReferenceMaxLength);
        invoice.FinalizedAt = status == InvoiceStatus.Draft ? null : data.FinalizedAt?.ToUniversalTime();
        invoice.LedgerExportState = data.LedgerExportState
            ?? (status == InvoiceStatus.Final ? LedgerExportState.LegacyAssumed : LedgerExportState.NotRequired);

        // Nachzug N1 (Bericht E-uebernahme): Momentaufnahmen, die die Übernahme bilden kann, gelten
        // unverändert; ein Entwurf hat keine (er erhält sie erst beim Abschliessen im Nachbau).
        invoice.DebtorSnapshot = status == InvoiceStatus.Draft ? null : data.DebtorSnapshot;
        invoice.PaymentSnapshot = status == InvoiceStatus.Draft ? null : data.PaymentSnapshot;

        foreach (var legacyLine in data.Lines ?? [])
        {
            var line = InvoiceLine.Create(invoice.Id, legacyLine.Line ?? new InvoiceLineData(), lenient: true);
            line.ApplyLegacyAmounts(legacyLine);
            invoice._lines.Add(line);
        }

        foreach (var group in data.VatTotals ?? [])
        {
            invoice._vatTotals.Add(InvoiceVatTotal.Create(invoice.Id, group, invoice.VatKeyOf(group.VatCodeId)));
        }

        return invoice;
    }

    /// <summary>Der Kopf als Datensatz (für Vorschlag, Anzeige und teilweise Änderung).</summary>
    public InvoiceHeaderData ToHeaderData() => new()
    {
        Kind = Kind,
        DossierId = DossierId,
        TargetDossierId = TargetDossierId,
        DepartmentId = DepartmentId,
        BranchId = BranchId,
        ResponsibleUserId = ResponsibleUserId,
        CustomerId = CustomerId,
        InvoiceAddressId = InvoiceAddressId,
        InvoiceContactId = InvoiceContactId,
        AddressText = AddressText,
        Language = Language,
        InvoiceDate = InvoiceDate,
        ValueDate = ValueDate,
        PeriodEndDate = PeriodEndDate,
        PaymentTermNumber = PaymentTermNumber,
        CurrencyId = CurrencyId,
        ExchangeRate = ExchangeRate,
        VatCodeId = VatCodeId,
        BankId = BankId,
        PaymentSlipKind = PaymentSlipKind,
        DiscountPercent = DiscountPercent,
        Discount2Percent = Discount2Percent,
        Discount3Percent = Discount3Percent,
        Discount4Percent = Discount4Percent,
        HeaderText = HeaderText,
        FooterText = FooterText,
        AdvanceAmount = AdvanceAmount,
        AdvanceAmountForeign = AdvanceAmountForeign,
        IsSeries = IsSeries,
        SeriesRunId = SeriesRunId,
        SourceInvoiceId = SourceInvoiceId,
    };

    /// <summary>
    /// Die gespeicherten Zeilen als Eingabe des Rechenwegs (Neuberechnung beim Abschliessen, R-75).
    /// </summary>
    /// <param name="roundTotalsToFiveCentimes">Die Hauswährung ist CHF.</param>
    public InvoiceAmountsInput ToAmountsInput(bool roundTotalsToFiveCentimes) => new(
        DiscountPercent,
        Discount2Percent,
        Discount3Percent,
        Discount4Percent,
        ExchangeRate,
        roundTotalsToFiveCentimes,
        AdvanceAmount,
        AdvanceAmountForeign,
        [.. Lines.Select(line => line.ToData().ToAmountsLine())]);

    /// <summary>
    /// Die gespeicherten Beträge im Format des Rechenwegs, ohne neu zu rechnen (Anzeige, Druck,
    /// übernommene Rechnungen).
    /// </summary>
    public InvoiceAmountsResult ToStoredAmounts() => new(
        [.. Lines.Select(line => line.ToAmounts())],
        [.. VatTotals.Select(total => total.ToGroup())],
        NetAmount,
        DiscountAmount,
        VatAmount,
        GrossAmount,
        RoundingDifference,
        PayableAmount,
        NetAmountForeign,
        DiscountAmountForeign,
        VatAmountForeign,
        GrossAmountForeign,
        PayableAmountForeign,
        _lines.Count(line => line.VatCodeId is null),
        _vatTotals.Count(total => total.VatCodeId is not null && total.RatePercent is null));

    private void EnsureDraft()
    {
        if (!InvoiceStatusRules.CanEdit(Status))
        {
            throw InvoiceRules.Violation(
                InvoiceRules.NotEditable,
                "Die Rechnung ist abgeschlossen und kann nicht mehr geändert werden. Korrigiert wird mit einer Gutschrift.");
        }
    }

    private void EnsureDeletable()
    {
        if (!InvoiceStatusRules.CanDelete(Status))
        {
            throw InvoiceRules.Violation(
                InvoiceRules.NotDeletable,
                "Die Rechnung ist abgeschlossen und kann nicht gelöscht werden. Korrigiert wird mit einer Gutschrift.");
        }
    }

    private InvoiceLedgerExport RequireLedgerExport() =>
        LedgerExport is not null && Status == InvoiceStatus.Final
            ? LedgerExport
            : throw InvoiceRules.Violation(InvoiceRules.LedgerNotQueued, "Für diese Rechnung besteht keine Übergabe an die Buchhaltung.");

    private void ApplyHeader(InvoiceHeaderData header, bool lenient)
    {
        if (!lenient)
        {
            Require(header.DossierId, "dossier", "Das Gutschrifts-Dossier");
            Require(header.DepartmentId, "department", "Der Bereich");
            Require(header.ResponsibleUserId, "responsible_user", "Der Sachbearbeiter");
            Require(header.CustomerId, "customer", "Der Kunde");
            Require(header.CurrencyId, "currency", "Die Währung");
            Require(header.VatCodeId, "vat_code", "Die MwSt.");
            Require(header.BankId, "bank", "Die Bank");
            if (header.PaymentTermNumber <= 0)
            {
                throw InvoiceRules.Violation(InvoiceRules.RequiredPrefix + "payment_term", "Die Zahlungskondition ist ein Pflichtfeld.");
            }

            if (header.InvoiceDate == default)
            {
                throw InvoiceRules.Violation(InvoiceRules.RequiredPrefix + "invoice_date", "Das Rechnungsdatum ist ein Pflichtfeld.");
            }

            if (header.PeriodEndDate == default)
            {
                throw InvoiceRules.Violation(InvoiceRules.RequiredPrefix + "period_end_date", "Das Periodendatum ist ein Pflichtfeld.");
            }

            if (!Enum.IsDefined(header.Kind) || header.PaymentSlipKind is not (PaymentSlipKind.None or PaymentSlipKind.Qr))
            {
                throw InvoiceRules.Violation(InvoiceRules.ValueOutOfRange, "Rechnungsart oder Zahlteil ist ungültig.");
            }

            if (header.AdvanceAmount < 0m || header.AdvanceAmountForeign < 0m)
            {
                throw InvoiceRules.Violation(InvoiceRules.AdvanceNegative, "Das Akonto darf nicht negativ sein.");
            }
        }

        Kind = Enum.IsDefined(header.Kind) ? header.Kind : InvoiceKind.Invoice;
        DossierId = header.DossierId;
        TargetDossierId = InvoiceValues.OptionalId(header.TargetDossierId);
        DepartmentId = header.DepartmentId;
        BranchId = InvoiceValues.OptionalId(header.BranchId);
        ResponsibleUserId = header.ResponsibleUserId;
        CustomerId = header.CustomerId;
        InvoiceAddressId = InvoiceValues.OptionalId(header.InvoiceAddressId);
        InvoiceContactId = InvoiceValues.OptionalId(header.InvoiceContactId);
        InvoiceDate = header.InvoiceDate;
        ValueDate = header.ValueDate;
        PeriodEndDate = header.PeriodEndDate;
        PaymentTermNumber = header.PaymentTermNumber;
        CurrencyId = header.CurrencyId;
        VatCodeId = header.VatCodeId;
        BankId = header.BankId;
        PaymentSlipKind = Enum.IsDefined(header.PaymentSlipKind) ? header.PaymentSlipKind : PaymentSlipKind.None;
        IsSeries = header.IsSeries;
        SeriesRunId = InvoiceValues.OptionalId(header.SeriesRunId);
        SourceInvoiceId = InvoiceValues.OptionalId(header.SourceInvoiceId);

        if (lenient)
        {
            AddressText = InvoiceValues.Truncate((header.AddressText ?? string.Empty).Trim(), InvoiceValues.AddressTextMaxLength);
            Language = InvoiceLanguages.NormalizeOrDefault(header.Language);
            ExchangeRate = header.ExchangeRate > 0m
                ? Math.Min(Math.Round(header.ExchangeRate, InvoiceValues.RateScale, MidpointRounding.AwayFromZero), InvoiceValues.RateMax)
                : 1m;
            DiscountPercent = LegacyPercent(header.DiscountPercent);
            Discount2Percent = LegacyPercent(header.Discount2Percent);
            Discount3Percent = LegacyPercent(header.Discount3Percent);
            Discount4Percent = LegacyPercent(header.Discount4Percent);
            HeaderText = InvoiceValues.Truncate(header.HeaderText, InvoiceValues.RichTextMaxLength);
            FooterText = InvoiceValues.Truncate(header.FooterText, InvoiceValues.RichTextMaxLength);
            AdvanceAmount = LegacyMoney(header.AdvanceAmount);
            AdvanceAmountForeign = LegacyMoney(header.AdvanceAmountForeign);
            return;
        }

        AddressText = InvoiceValues.PlainText(header.AddressText, InvoiceValues.AddressTextMaxLength, InvoiceRules.TextTooLong, "Die Adresse (alternativ)");
        Language = InvoiceLanguages.Normalize(header.Language);
        ExchangeRate = InvoiceValues.Rate(header.ExchangeRate, InvoiceRules.ValueOutOfRange, "Der Kurs");
        DiscountPercent = InvoiceValues.Percent(header.DiscountPercent, InvoiceRules.ValueOutOfRange, "Der Gesamtrabatt");
        Discount2Percent = InvoiceValues.Percent(header.Discount2Percent, InvoiceRules.ValueOutOfRange, "Die Rabattstufe 2");
        Discount3Percent = InvoiceValues.Percent(header.Discount3Percent, InvoiceRules.ValueOutOfRange, "Die Rabattstufe 3");
        Discount4Percent = InvoiceValues.Percent(header.Discount4Percent, InvoiceRules.ValueOutOfRange, "Die Rabattstufe 4");
        HeaderText = InvoiceValues.FormattedText(header.HeaderText, InvoiceRules.TextTooLong, "Der Kopftext");
        FooterText = InvoiceValues.FormattedText(header.FooterText, InvoiceRules.TextTooLong, "Der Fusstext");
        AdvanceAmount = InvoiceValues.Money(header.AdvanceAmount, InvoiceRules.ValueOutOfRange, "Das Akonto");
        AdvanceAmountForeign = InvoiceValues.Money(header.AdvanceAmountForeign, InvoiceRules.ValueOutOfRange, "Das Akonto in Fremdwährung");
    }

    private void SyncLines(IReadOnlyList<InvoiceLineData> lines, Dictionary<Guid, InvoiceLineAmounts> amountsByKey)
    {
        var kept = new HashSet<InvoiceLineId>();
        foreach (var data in lines)
        {
            if (data.Id.IsEmpty)
            {
                throw InvoiceRules.Violation(InvoiceRules.AmountsMismatch, "Jede Position braucht eine Id (Schlüssel ihrer Beträge).");
            }

            if (!kept.Add(data.Id))
            {
                throw InvoiceRules.Violation(InvoiceRules.DuplicateLine, "Dieselbe Position steht zweimal in der Rechnung.");
            }

            var line = _lines.Find(existing => existing.Id == data.Id);
            if (line is null)
            {
                line = InvoiceLine.Create(Id, data, lenient: false);
                _lines.Add(line);
            }
            else
            {
                line.Apply(data, lenient: false);
            }

            line.ApplyAmounts(amountsByKey[data.Id.Value]);
        }

        _lines.RemoveAll(line => !kept.Contains(line.Id));
    }

    private void SyncDeductions(IReadOnlyList<InvoiceAdvanceDeductionData> deductions)
    {
        var kept = new HashSet<InvoiceDocumentId>();
        foreach (var data in deductions)
        {
            var advanceId = InvoiceDocumentId.From(data.AdvanceInvoiceId);
            if (advanceId.IsEmpty || advanceId == Id || data.Amount < 0m || data.AmountForeign < 0m || !kept.Add(advanceId))
            {
                throw InvoiceRules.Violation(
                    InvoiceRules.AdvanceDeductionInvalid,
                    "Ein Akonto-Abzug ist ungültig: Er braucht eine andere Rechnung, jede Akontorechnung nur einmal und einen Betrag ab 0.");
            }

            var existing = _advanceDeductions.Find(deduction => deduction.AdvanceInvoiceId == advanceId);
            if (existing is null)
            {
                _advanceDeductions.Add(InvoiceAdvanceDeduction.Create(Id, data));
            }
            else
            {
                existing.Apply(data);
            }
        }

        _advanceDeductions.RemoveAll(deduction => !kept.Contains(deduction.AdvanceInvoiceId));
    }

    private void ApplyTotals(InvoiceAmountsResult amounts)
    {
        NetAmount = Total(amounts.NetAmount, "Der Nettobetrag");
        DiscountAmount = Total(amounts.DiscountAmount, "Der Rabattbetrag");
        VatAmount = Total(amounts.VatAmount, "Der MwSt.-Betrag");
        GrossAmount = Total(amounts.GrossAmount, "Der Gesamtbetrag");
        NetAmountForeign = Total(amounts.NetAmountForeign, "Der Nettobetrag in Fremdwährung");
        DiscountAmountForeign = Total(amounts.DiscountAmountForeign, "Der Rabattbetrag in Fremdwährung");
        VatAmountForeign = Total(amounts.VatAmountForeign, "Der MwSt.-Betrag in Fremdwährung");
        GrossAmountForeign = Total(amounts.GrossAmountForeign, "Der Gesamtbetrag in Fremdwährung");

        var rounding = Math.Round(amounts.RoundingDifference, InvoiceValues.MoneyScale, MidpointRounding.AwayFromZero);
        RoundingDifference = Math.Abs(rounding) <= InvoiceValues.RoundingMax
            ? rounding
            : throw InvoiceRules.Violation(InvoiceRules.ValueOutOfRange, "Die Rundung liegt ausserhalb des zulässigen Bereichs.");

        var groups = amounts.VatGroups ?? [];
        foreach (var group in groups)
        {
            var key = VatKeyOf(group.VatCodeId);
            var existing = _vatTotals.Find(total => total.Matches(group));
            if (existing is null)
            {
                _vatTotals.Add(InvoiceVatTotal.Create(Id, group, key));
            }
            else
            {
                existing.Apply(group, key);
            }
        }

        _vatTotals.RemoveAll(total => !groups.Any(total.Matches));
    }

    /// <summary>Ordnet jeder Zeile genau ein Ergebnis zu; fehlende, doppelte und überzählige Schlüssel sind ein Fehler.</summary>
    private static Dictionary<Guid, InvoiceLineAmounts> MatchAmounts(List<Guid> lineKeys, InvoiceAmountsResult amounts)
    {
        var byKey = new Dictionary<Guid, InvoiceLineAmounts>();
        foreach (var line in amounts.Lines ?? [])
        {
            if (!byKey.TryAdd(line.Key, line))
            {
                throw InvoiceRules.Violation(InvoiceRules.AmountsMismatch, "Die gerechneten Beträge enthalten eine Position doppelt.");
            }
        }

        if (byKey.Count != lineKeys.Count || lineKeys.Exists(key => !byKey.ContainsKey(key)))
        {
            throw InvoiceRules.Violation(InvoiceRules.AmountsMismatch, "Die gerechneten Beträge passen nicht zu den Positionen der Rechnung.");
        }

        return byKey;
    }

    private string CheckReference(PaymentReferenceType referenceType, string? paymentReference)
    {
        var reference = (paymentReference ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
        switch (referenceType)
        {
            case PaymentReferenceType.None:
                return string.Empty;

            case PaymentReferenceType.Qrr when Kind == InvoiceKind.Invoice && Calculation.PaymentReference.IsValidQrr(reference):
            case PaymentReferenceType.Scor when Kind == InvoiceKind.Invoice && Calculation.PaymentReference.IsValidScor(reference):
                return reference;

            default:
                throw Kind == InvoiceKind.CreditNote
                    ? InvoiceRules.Violation(InvoiceRules.CreditNoteWithoutSlip, "Eine Gutschrift erhält keinen Zahlteil und keine Zahlungsreferenz.")
                    : InvoiceRules.Violation(
                        InvoiceRules.PaymentReferenceInvalid,
                        "Die Zahlungsreferenz ist ungültig (QR-Referenz: 27 Ziffern mit Prüfziffer; SCOR: «RF» mit Prüfziffern).");
        }
    }

    /// <summary>
    /// R-61, R-65, R-74: Ist ein QR-Zahlteil fällig, muss er sich mit den festgeschriebenen Angaben
    /// drucken lassen – die Rechnung ist danach unveränderlich. Die Momentaufnahme trägt dieselbe
    /// Referenz wie die Rechnung (eine Referenz für Rechnung, Druck und Zahlteil, F-07), und ihre
    /// Angaben genügen der Norm; zu lange Angaben werden gemeldet, nicht gekürzt (F-19, F-20).
    /// </summary>
    /// <remarks>
    /// Geprüft werden die Angaben so, wie der Druck sie in den Zahlteil schreibt: bereinigt nach
    /// <see cref="QrBillPayload.Clean"/> (’ zu ', – zu -, Zeilenumbruch zu Leerzeichen), aber ungekürzt
    /// (<see cref="PaymentSlipData.FromSnapshots"/>). Berichtigt (zahlteil/B1): Vorher wurden die
    /// ungereinigten Momentaufnahmen geprüft, und eine aus Word oder Outlook kopierte Adresse verhinderte
    /// das Abschliessen, obwohl Vorprüfung und Druck den Zahlteil sauber bilden.
    /// </remarks>
    private void CheckPaymentSlip(PaymentReferenceType referenceType, string reference, InvoiceDebtorSnapshot debtor, InvoicePaymentSnapshot payment)
    {
        if (!PaymentSlipData.IsDue(Kind, PaymentSlipKind, payment))
        {
            return;
        }

        var snapshotReference = (payment.Reference ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).Trim();
        if (payment.ReferenceType != referenceType || !string.Equals(snapshotReference, reference, StringComparison.OrdinalIgnoreCase))
        {
            throw InvoiceRules.Violation(
                InvoiceRules.PaymentSlipInvalid,
                "Die Zahlungsreferenz der Momentaufnahme weicht von der Referenz der Rechnung ab.");
        }

        // Dieselbe bereinigte Schreibweise wie Vorprüfung (InvoicePaymentSlipCheck) und Druck.
        var findings = QrBillPayload.Validate(PaymentSlipData.FromSnapshots(debtor, payment));
        if (findings.Count > 0)
        {
            throw InvoiceRules.Violation(
                InvoiceRules.PaymentSlipInvalid,
                "Der QR-Zahlteil liesse sich mit diesen Angaben nicht drucken: " + string.Join(" ", findings));
        }
    }

    private string VatKeyOf(Guid? vatCodeId) =>
        vatCodeId is null
            ? string.Empty
            : _lines.Where(line => line.VatCodeId == vatCodeId && line.VatKey.Length > 0)
                .OrderBy(line => line.Sequence)
                .Select(line => line.VatKey)
                .FirstOrDefault() ?? string.Empty;

    private static void Require(Guid value, string field, string fieldName) =>
        InvoiceValues.RequiredId(value, InvoiceRules.RequiredPrefix + field, fieldName);

    private static decimal Total(decimal value, string fieldName) =>
        InvoiceValues.Money(value, InvoiceRules.ValueOutOfRange, fieldName);

    private static decimal LegacyMoney(decimal value) =>
        Math.Clamp(Math.Round(value, InvoiceValues.MoneyScale, MidpointRounding.AwayFromZero), -InvoiceValues.MoneyMax, InvoiceValues.MoneyMax);

    private static decimal LegacyPercent(decimal value) =>
        Math.Clamp(Math.Round(value, InvoiceValues.PercentScale, MidpointRounding.AwayFromZero), -999.99m, 999.99m);
}
