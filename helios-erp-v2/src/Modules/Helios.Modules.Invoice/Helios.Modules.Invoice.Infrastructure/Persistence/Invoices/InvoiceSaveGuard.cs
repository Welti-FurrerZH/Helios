using System.Buffers.Binary;
using System.Linq.Expressions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Invoices;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>
/// Umsetzung von <see cref="IInvoiceSaveGuard"/> (serie/B8, Nachzug N1): Sperre je Auftrag mit
/// <c>pg_advisory_xact_lock</c> in der Transaktion des Speicherns und Lesen der schon gespeicherten
/// Mietperioden über den Index auf <c>invoice_line_periods.rent_account_line_id</c>.
/// </summary>
/// <remarks>
/// Die Sperre gilt bis zum Ende der Transaktion und braucht keine Tabelle. Der Schlüssel ist ein fester
/// Namensraum und ein Wert aus der Id des Auftrags; zwei Aufträge mit gleichem Wert warten nur
/// unnötig aufeinander. Gesperrt wird in aufsteigender Reihenfolge der Werte (keine Verklemmung).
/// </remarks>
internal sealed class InvoiceSaveGuard(InvoiceDbContext context) : IInvoiceSaveGuard
{
    /// <summary>Erster Schlüssel der Sperre: Namensraum «Rechnung speichern je Auftrag».</summary>
    public const int LockNamespace = 0x494E_5631;

    /// <summary>Höchstzahl Ids je Abfrage (V K-2).</summary>
    public const int MaxIdsPerCall = 200;

    public async Task LockOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(orderIds);
        var keys = LockKeys(orderIds);
        if (keys.Count == 0)
        {
            return;
        }

        // Ohne Transaktion endete die Sperre mit der Anweisung und schützte nichts.
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Die Sperre je Auftrag gilt nur in der Transaktion des Speicherns.");
        }

        foreach (var key in keys)
        {
            await context.Database
                .ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({LockNamespace}, {key})", ct)
                .ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<BilledRentPeriodRow>> ListBilledRentPeriodsAsync(
        IReadOnlyCollection<Guid> rentAccountLineIds,
        Guid exceptInvoiceId,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rentAccountLineIds);
        var wanted = rentAccountLineIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var except = InvoiceDocumentId.From(exceptInvoiceId);
        var result = new List<BilledRentPeriodRow>();
        foreach (var chunk in wanted.Chunk(MaxIdsPerCall))
        {
            result.AddRange(await BilledPeriodsQuery([.. chunk], except).ToListAsync(ct).ConfigureAwait(false));
        }

        return result;
    }

    public async Task<IReadOnlyList<ReleasedRentPeriodRow>> ListReleasedRentPeriodsAsync(IReadOnlyCollection<Guid> rentAccountLineIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(rentAccountLineIds);
        var wanted = rentAccountLineIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var result = new List<ReleasedRentPeriodRow>();
        foreach (var chunk in wanted.Chunk(MaxIdsPerCall))
        {
            result.AddRange(await ReleasedPeriodsQuery([.. chunk]).ToListAsync(ct).ConfigureAwait(false));
        }

        return result;
    }

    /// <summary>
    /// Welche Rechnungen ihre Mietperioden halten (R-86; Bericht Mietperioden 08.12.2026, Fehler C): jede
    /// Rechnung der Art «Rechnung» des Nachbaus und jeder übernommene Entwurf. Nur übernommene verbuchte
    /// Rechnungen (Status 40, 45) bleiben draussen; ihre Zeit trägt «fakturiert bis» am Mietkonto
    /// (<c>LegacyBilledThrough</c>, seit Fehler C ohne Entwürfe des Altsystems).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ein übernommener Entwurf ist <c>IsLegacy</c> mit Status 35. <c>IsLegacy</c> setzt nur
    /// <c>InvoiceDocument.ImportLegacy</c>; das erste Speichern im Nachbau (<c>ReplaceDraft</c>) und das
    /// Abschliessen (<c>Finalize</c>) löschen es, danach zählt die Rechnung ohnehin wie jede des Nachbaus.
    /// <c>LegacyId</c> taugt nicht als Merkmal, er bleibt nach dem Speichern und Abschliessen. Status 35
    /// heisst im Altsystem «Rechnung erfasst», also nicht verbucht; die Übernahme setzt ihn nur für
    /// Rechnungen ohne Status 40 oder 45 (<c>InvoiceLegacyValues.Status</c>).
    /// </para>
    /// <para>
    /// Bisher fehlten übernommene Entwürfe ganz: Ihre Perioden gingen weder in die Sperre noch in
    /// «fakturiert bis» ein, und ein später im Nachbau verbuchter Entwurf verrechnete eine Periode ein
    /// zweites Mal. Wirkung: Speichern einer Einzelrechnung und einer Rechnung des Serienlaufs
    /// (<c>InvoiceDraftWriter</c>, vor und unter der Sperre) lehnt eine Periode ab, die ein übernommener
    /// Entwurf trägt («auf einem Rechnungsentwurf»); «fakturiert bis» je Mietkonto-Position
    /// (<c>ListRentLineBillings</c>, R-31) zählt sie, solange der Entwurf besteht. Wird er gelöscht, ist
    /// die Periode wieder frei; der Entwurf selbst bleibt mit seinen eigenen Perioden speicherbar.
    /// </para>
    /// <para>
    /// Berichtigt (Nachprüfung RU, offen 1, Paket ST): Auch «Abschliessen» (<c>InvoiceFinalizer</c>) eines
    /// übernommenen Entwurfs sperrt und prüft wie das Speichern; bisher kam ein nie gespeicherter übernommener
    /// Entwurf ungeprüft durch. Verbuchte Altrechnungen prüft die Sperre weiterhin nicht. Die Übernahme meldet
    /// zudem jede Periode eines übernommenen Entwurfs, die eine verbuchte oder die eines anderen übernommenen
    /// Entwurfs überschneidet (<c>InvoiceImportFlow.DraftPeriodOverlapsBooked</c>, <c>DraftPeriodOverlapsDraft</c>).
    /// </para>
    /// </remarks>
    internal static readonly Expression<Func<InvoiceDocument, bool>> HoldsRentPeriods =
        invoice => invoice.Kind == InvoiceKind.Invoice && (!invoice.IsLegacy || invoice.Status == InvoiceStatus.Draft);

    /// <summary>
    /// Perioden dieser Mietkonto-Positionen auf anderen nicht gelöschten Rechnungen, die ihre Perioden
    /// halten (<see cref="HoldsRentPeriods"/>), ohne die, die eine definitive Storno-Gutschrift freigegeben hat
    /// (<see cref="IsReleased"/>); Mandant und Löschkennzeichen über die Filter des Modells, auch in der Unterabfrage.
    /// </summary>
    /// <remarks>
    /// Reg. C-092 (Entscheid 08.12.2026): Eine Periode ist wieder frei, wenn eine definitive Storno-Gutschrift (Art
    /// «Gutschrift», Status 45, im Nachbau gebucht) ihrer Rechnung (<c>SourceInvoiceId</c>) eine Periode mit derselben
    /// Mietkonto-Position, demselben «von» und «bis» auf einer unveränderten Abschrift ihrer Position trägt. Die Abschrift
    /// kopiert die Perioden der Zeile; eine Teil-Gutschrift gibt nur ihre frei. Geprüft wird mit <c>NOT EXISTS</c> über
    /// die Perioden der Gutschrift, über den Index auf <c>rent_account_line_id</c> (gefiltert mit denselben Positionen wie
    /// die äussere Abfrage). Dieselbe Regel im Speicher: <c>InvoiceLinks.CreditedRentPeriods</c>,
    /// <c>InvoiceCredits.HeldRentPeriods</c>. Das Original gibt nichts frei (es zählt jede nicht gelöschte Periode).
    /// </remarks>
    internal IQueryable<BilledRentPeriodRow> BilledPeriodsQuery(List<Guid> rentAccountLineIds, InvoiceDocumentId except)
    {
        var released = IsReleased(rentAccountLineIds);
        var notReleased = Expression.Lambda<Func<PeriodOnInvoice, bool>>(Expression.Not(released.Body), released.Parameters);
        return PeriodsOn(rentAccountLineIds, context.Set<InvoiceDocument>().AsNoTracking().Where(HoldsRentPeriods))
            .Where(held => held.Period.InvoiceId != except)
            .Where(notReleased)
            .Select(held => new BilledRentPeriodRow(
                held.Invoice.Id.Value,
                held.Invoice.Number,
                held.Period.RentAccountLineId!.Value,
                held.Period.DateFrom,
                held.Period.DateTo));
    }

    /// <summary>
    /// Nachprüfung ST, offen 1: die Perioden dieser Mietkonto-Positionen auf nicht gelöschten Rechnungen der Art
    /// «Rechnung» (auch übernommenen verbuchten), die eine definitive Storno-Gutschrift freigegeben hat
    /// (<see cref="IsReleased"/>), mit ihrer Rechnung und deren Kennzeichen «übernommen».
    /// </summary>
    internal IQueryable<ReleasedRentPeriodRow> ReleasedPeriodsQuery(List<Guid> rentAccountLineIds) =>
        PeriodsOn(rentAccountLineIds, context.Set<InvoiceDocument>().AsNoTracking().Where(invoice => invoice.Kind == InvoiceKind.Invoice))
            .Where(IsReleased(rentAccountLineIds))
            .Select(held => new ReleasedRentPeriodRow(
                held.Invoice.Id.Value,
                held.Period.RentAccountLineId!.Value,
                held.Period.DateFrom,
                held.Period.DateTo,
                held.Invoice.IsLegacy));

    /// <summary>Die Perioden dieser Mietkonto-Positionen (Index auf <c>rent_account_line_id</c>) mit ihrer Rechnung aus <paramref name="owners"/>.</summary>
    private IQueryable<PeriodOnInvoice> PeriodsOn(List<Guid> rentAccountLineIds, IQueryable<InvoiceDocument> owners) =>
        context.Set<InvoiceLinePeriod>().AsNoTracking()
            .Where(period => period.RentAccountLineId != null && rentAccountLineIds.Contains(period.RentAccountLineId.Value))
            .Join(owners, period => period.InvoiceId, invoice => invoice.Id, (period, invoice) => new PeriodOnInvoice { Period = period, Invoice = invoice });

    /// <summary>
    /// Reg. C-092: Die Periode ist frei. Eine definitive, im Nachbau gebuchte Gutschrift ihrer Rechnung trägt eine Periode
    /// mit derselben Mietkonto-Position, demselben «von» und «bis», und deren Zeile ist eine unveränderte Abschrift der
    /// Zeile der Rechnung (Nachprüfung ST, offen 2: gleiche Menge, gleicher Faktor, Preis und Positionsrabatt, gleiche
    /// Gesamtrabatte; <c>InvoiceLinks.IsUnchangedCopy</c>). <c>SourceInvoiceId</c> ist eine <see cref="Guid"/>, die Id der
    /// Rechnung ein umgewandelter Typ; verglichen wird darum über <see cref="EF.Property{TProperty}"/>.
    /// </summary>
    private Expression<Func<PeriodOnInvoice, bool>> IsReleased(List<Guid> rentAccountLineIds)
    {
        var periods = context.Set<InvoiceLinePeriod>().AsNoTracking();
        var invoices = context.Set<InvoiceDocument>().AsNoTracking();
        var lines = context.Set<InvoiceLine>().AsNoTracking();
        return held => periods.Any(credit =>
            credit.RentAccountLineId != null
            && rentAccountLineIds.Contains(credit.RentAccountLineId.Value)
            && credit.RentAccountLineId == held.Period.RentAccountLineId
            && credit.DateFrom == held.Period.DateFrom
            && credit.DateTo == held.Period.DateTo
            && invoices.Any(note => note.Id == credit.InvoiceId
                && note.Kind == InvoiceKind.CreditNote
                && note.Status == InvoiceStatus.Final
                && !note.IsLegacy
                && note.SourceInvoiceId == EF.Property<Guid?>(held.Invoice, nameof(InvoiceDocument.Id))
                && note.DiscountPercent == held.Invoice.DiscountPercent
                && note.Discount2Percent == held.Invoice.Discount2Percent
                && note.Discount3Percent == held.Invoice.Discount3Percent
                && note.Discount4Percent == held.Invoice.Discount4Percent)
            && lines.Any(copy => copy.Id == credit.LineId
                && lines.Any(origin => origin.Id == held.Period.LineId
                    && origin.Quantity == copy.Quantity
                    && origin.Factor == copy.Factor
                    && origin.UnitPrice == copy.UnitPrice
                    && origin.DiscountPercent == copy.DiscountPercent)));
    }

    /// <summary>Die Werte der Sperre, ohne leere Ids, ohne Doppel, aufsteigend.</summary>
    internal static IReadOnlyList<int> LockKeys(IEnumerable<Guid> ids) =>
        [.. ids.Where(id => id != Guid.Empty).Select(Key).Distinct().Order()];

    /// <summary>Fester Wert aus der Id (die vier Teile zu je 32 Bit verknüpft); gleich in jedem Prozess.</summary>
    internal static int Key(Guid id)
    {
        ReadOnlySpan<byte> bytes = id.ToByteArray();
        return BinaryPrimitives.ReadInt32LittleEndian(bytes)
            ^ BinaryPrimitives.ReadInt32LittleEndian(bytes[4..])
            ^ BinaryPrimitives.ReadInt32LittleEndian(bytes[8..])
            ^ BinaryPrimitives.ReadInt32LittleEndian(bytes[12..]);
    }

    /// <summary>Eine Periode mit ihrer Rechnung (Zwischenschritt der Abfragen).</summary>
    internal sealed class PeriodOnInvoice
    {
        public required InvoiceLinePeriod Period { get; init; }

        public required InvoiceDocument Invoice { get; init; }
    }
}
