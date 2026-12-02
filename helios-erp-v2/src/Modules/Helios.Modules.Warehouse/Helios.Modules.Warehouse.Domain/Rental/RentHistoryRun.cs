using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Rental;

/// <summary>
/// Ein Lauf des Nachtlaufs «Mietverlauf sichern» (Tabelle <c>warehouse.rent_history_runs</c>; Altsystem
/// <c>xst_trtCustRentHistory</c>; Entwurf Mietkonto 3.4, R-50 bis R-54): ein Lauf je Mandant und Tag mit
/// den Einträgen «Bestand» und «Verkauf». Summen je Lauf und je Dossier werden abgefragt, nicht gespeichert
/// (W-Mk-07).
/// </summary>
public sealed class RentHistoryRun : AuditableEntity<RentHistoryRunId>
{
    private readonly List<RentHistoryEntry> _entries = [];

    private RentHistoryRun(RentHistoryRunId id)
        : base(id)
    {
    }

    private RentHistoryRun()
    {
    }

    /// <summary>Lauftag (eindeutig je Mandant, R-50).</summary>
    public DateOnly RunDate { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>Anzahl der Einträge (auch nicht geladener).</summary>
    public int EntryCount { get; private set; }

    /// <summary>Der Lauf ist auf einen Fehler gelaufen (R-53; Original: still zurückgerollt, F-12).</summary>
    public bool Failed { get; private set; }

    /// <summary>Zähler der Änderungen (wechselt die Versionsmarke auch bei Änderungen nur an Einträgen).</summary>
    public int Revision { get; private set; }

    /// <summary>Die geladenen Einträge.</summary>
    public IReadOnlyList<RentHistoryEntry> Entries => _entries;

    /// <summary>Der Lauf ist abgeschlossen oder gescheitert.</summary>
    public bool IsFinished => CompletedAt is not null;

    /// <summary>Beginnt den Lauf eines Tages (R-50).</summary>
    /// <param name="runDate">Lauftag.</param>
    /// <param name="startedAt">Beginn; leer: der Beginn des Lauftags in Schweizer Zeit.</param>
    public static RentHistoryRun Start(DateOnly runDate, DateTimeOffset? startedAt = null) =>
        new(RentHistoryRunId.New())
        {
            RunDate = RentalValues.RequiredDate(runDate, "Der Lauftag"),
            StartedAt = (startedAt ?? RentalValues.StartOfSwissDay(runDate)).ToUniversalTime(),
        };

    /// <summary>
    /// Fügt einen Eintrag an (R-51, R-52): Betrag = R2(Saldo × Preis) bei «Bestand», R2(Menge der
    /// Journalzeile × Preis) bei «Verkauf» (Original: ganze Liefermenge, F-12).
    /// </summary>
    /// <param name="entry">Die Angaben; der Schlüssel aus <c>IRentExportKeyCounter</c> (R-54).</param>
    /// <returns>Der neue Eintrag.</returns>
    public RentHistoryEntry Add(RentHistoryEntryData entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        EnsureRunning();
        if (_entries.Exists(e => e.ExportKey == entry.ExportKey))
        {
            throw new BusinessRuleViolationException(RentalRules.HistoryKeyDuplicate, $"Der Schlüssel {entry.ExportKey} ist in diesem Lauf schon vergeben.");
        }

        var added = RentHistoryEntry.Create(Id, entry);
        _entries.Add(added);
        EntryCount++;
        Revision++;
        return added;
    }

    /// <summary>Schliesst den Lauf ab.</summary>
    public void Complete(DateTimeOffset now)
    {
        EnsureRunning();
        CompletedAt = now.ToUniversalTime();
        Revision++;
    }

    /// <summary>Protokolliert den Lauf als gescheitert (R-53).</summary>
    public void Fail(DateTimeOffset now)
    {
        EnsureRunning();
        Failed = true;
        CompletedAt = now.ToUniversalTime();
        Revision++;
    }

    /// <summary>
    /// Bestätigt die Übergabe der geladenen Einträge mit diesen Schlüsseln (R-56); wiederholbar, schon
    /// bestätigte Einträge bleiben mit ihrem ersten Bezug.
    /// </summary>
    /// <param name="exportKeys">Schlüssel.</param>
    /// <param name="reference">Bezug der Übergabe.</param>
    /// <param name="now">Zeitpunkt.</param>
    /// <returns>Anzahl neu bestätigter Einträge.</returns>
    public int MarkExported(IReadOnlyCollection<long> exportKeys, string reference, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(exportKeys);
        var text = RentalValues.Truncate(reference, RentalValues.ExportReferenceMaxLength);
        if (text.Length == 0)
        {
            throw new BusinessRuleViolationException(RentalRules.RequiredPrefix + "export_reference", "Der Bezug der Übergabe ist ein Pflichtfeld.");
        }

        var keys = exportKeys.ToHashSet();
        var marked = 0;
        foreach (var entry in _entries.Where(e => keys.Contains(e.ExportKey)))
        {
            if (entry.MarkExported(text, now))
            {
                marked++;
            }
        }

        if (marked > 0)
        {
            Revision++;
        }

        return marked;
    }

    private void EnsureRunning()
    {
        if (IsFinished)
        {
            throw new BusinessRuleViolationException(RentalRules.HistoryRunFinished, "Der Lauf des Mietverlaufs ist beendet.");
        }
    }
}

/// <summary>
/// Eintrag des Mietverlaufs (Tabelle <c>warehouse.rent_history_entries</c>; Altsystem
/// <c>xst_trtCustRentHistoryDetail</c>; Entwurf 3.4). Grundlage der Projektbuchungen an Abacus (R-55).
/// </summary>
public sealed class RentHistoryEntry : AuditableEntity<RentHistoryEntryId>
{
    private RentHistoryEntry(RentHistoryEntryId id)
        : base(id)
    {
    }

    private RentHistoryEntry()
    {
    }

    public RentHistoryRunId RunId { get; private set; }

    /// <summary>Fortlaufender Schlüssel je Mandant (R-54; <c>xsdId</c> der Zwischendatenbank).</summary>
    public long ExportKey { get; private set; }

    public RentHistoryEntryKind Kind { get; private set; }

    public RentAccountLineId LineId { get; private set; }

    /// <summary>Journalzeile, nur bei «Verkauf».</summary>
    public RentJournalEntryId? JournalEntryId { get; private set; }

    public Guid OrderId { get; private set; }

    public int OrderNumber { get; private set; }

    public Guid? DossierId { get; private set; }

    public long? DossierNumber { get; private set; }

    public Guid CustomerId { get; private set; }

    public Guid ItemId { get; private set; }

    /// <summary>Artikelbezeichnung, bei Verkauf «Verkauf » + Bezeichnung (<c>History:81</c>, <c>:114</c>).</summary>
    public string Text { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

    public decimal ReturnedQuantity { get; private set; }

    public decimal Balance { get; private set; }

    /// <summary>Preis der Auftragsposition, auf zwei Stellen gerundet (R2, wie die Preisspalte des Auftrags).</summary>
    public decimal UnitPrice { get; private set; }

    /// <summary>R2(Saldo × Preis) bzw. R2(Menge × Preis) mit dem gerundeten Preis.</summary>
    public decimal Amount { get; private set; }

    /// <summary>«Datum von» der Etappe.</summary>
    public DateOnly TaskDateFrom { get; private set; }

    /// <summary>Sachbearbeiter des Auftrags.</summary>
    public Guid? ResponsibleUserId { get; private set; }

    public Guid DepartmentId { get; private set; }

    public Guid? BranchId { get; private set; }

    /// <summary>Übergeben an die Zwischendatenbank (R-56).</summary>
    public DateTimeOffset? ExportedAt { get; private set; }

    public string? ExportReference { get; private set; }

    internal static RentHistoryEntry Create(RentHistoryRunId runId, RentHistoryEntryData data)
    {
        if (data.ExportKey <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(data), data.ExportKey, "Der Schlüssel der Projektbuchung muss grösser als 0 sein.");
        }

        if (!Enum.IsDefined(data.Kind))
        {
            throw new ArgumentOutOfRangeException(nameof(data), data.Kind, "Unbekannte Art des Eintrags.");
        }

        if (data.LineId.IsEmpty)
        {
            throw new BusinessRuleViolationException(RentalRules.RequiredPrefix + "line", "Die Position ist ein Pflichtfeld.");
        }

        var counted = data.Kind == RentHistoryEntryKind.Balance ? data.Balance : data.Quantity;

        // Der Preis hat zwei Stellen wie die Preisspalte der Auftragsposition (numeric(18,2)); gerechnet wird
        // mit dem gespeicherten Preis, damit Betrag und Preis zueinander passen.
        var unitPrice = MoneyRounding.Round2(data.UnitPrice);
        return new RentHistoryEntry(RentHistoryEntryId.New())
        {
            RunId = runId,
            ExportKey = data.ExportKey,
            Kind = data.Kind,
            LineId = data.LineId,
            JournalEntryId = data.Kind == RentHistoryEntryKind.Sale && data.JournalEntryId is { IsEmpty: false } entryId ? entryId : null,
            OrderId = RentalValues.RequiredId(data.OrderId, "order", "Der Auftrag"),
            OrderNumber = data.OrderNumber,
            DossierId = RentalValues.OptionalId(data.DossierId),
            DossierNumber = data.DossierNumber,
            CustomerId = RentalValues.RequiredId(data.CustomerId, "customer", "Der Kunde"),
            ItemId = RentalValues.RequiredId(data.ItemId, "item", "Der Artikel"),
            Text = RentalValues.Truncate(data.Text, RentalValues.TextMaxLength),
            Quantity = RentalValues.LenientQuantity(data.Quantity),
            ReturnedQuantity = RentalValues.LenientQuantity(data.ReturnedQuantity),
            Balance = RentalValues.LenientQuantity(data.Balance),
            UnitPrice = unitPrice,
            Amount = MoneyRounding.Round2(counted * unitPrice),
            TaskDateFrom = data.TaskDateFrom,
            ResponsibleUserId = RentalValues.OptionalId(data.ResponsibleUserId),
            DepartmentId = RentalValues.RequiredId(data.DepartmentId, "department", "Der Bereich"),
            BranchId = RentalValues.OptionalId(data.BranchId),
        };
    }

    internal bool MarkExported(string reference, DateTimeOffset now)
    {
        if (ExportedAt is not null)
        {
            return false;
        }

        ExportedAt = now.ToUniversalTime();
        ExportReference = reference;
        return true;
    }
}

/// <summary>Angaben eines Eintrags des Mietverlaufs (Entwurf 8.3; R-51, R-52).</summary>
/// <param name="ExportKey">Fortlaufender Schlüssel (R-54).</param>
/// <param name="Kind">«Bestand» oder «Verkauf».</param>
/// <param name="LineId">Position.</param>
/// <param name="JournalEntryId">Journalzeile (nur «Verkauf»).</param>
/// <param name="OrderId">Auftrag.</param>
/// <param name="OrderNumber">Auftragsnummer.</param>
/// <param name="DossierId">Dossier.</param>
/// <param name="DossierNumber">Dossiernummer.</param>
/// <param name="CustomerId">Kunde des Kontos.</param>
/// <param name="ItemId">Artikel.</param>
/// <param name="Text">Artikelbezeichnung, bei Verkauf «Verkauf » + Bezeichnung.</param>
/// <param name="Quantity">Menge der Position bzw. der Journalzeile.</param>
/// <param name="ReturnedQuantity">Rücknahme der Position.</param>
/// <param name="Balance">Saldo der Position.</param>
/// <param name="UnitPrice">Preis der Auftragsposition (wird auf zwei Stellen gerundet).</param>
/// <param name="TaskDateFrom">«Datum von» der Etappe.</param>
/// <param name="ResponsibleUserId">Sachbearbeiter des Auftrags.</param>
/// <param name="DepartmentId">Bereich des Auftrags (Pflicht).</param>
/// <param name="BranchId">Sparte des Auftrags.</param>
public sealed record RentHistoryEntryData(
    long ExportKey,
    RentHistoryEntryKind Kind,
    RentAccountLineId LineId,
    RentJournalEntryId? JournalEntryId,
    Guid OrderId,
    int OrderNumber,
    Guid? DossierId,
    long? DossierNumber,
    Guid CustomerId,
    Guid ItemId,
    string Text,
    decimal Quantity,
    decimal ReturnedQuantity,
    decimal Balance,
    decimal UnitPrice,
    DateOnly TaskDateFrom,
    Guid? ResponsibleUserId,
    Guid DepartmentId,
    Guid? BranchId);
