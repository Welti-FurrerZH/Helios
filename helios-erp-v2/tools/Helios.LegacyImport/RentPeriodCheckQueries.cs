using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

/// <summary>
/// Rechnung und Rechnungszeile einer geprüften Periode (Bericht Mietperioden, Abschnitt 8 Punkte 1, 2, 3, 8 und 10;
/// Rechnungsart nach der Nachprüfung, Punkt 6).
/// </summary>
internal sealed record RentPeriodCheckInvoice
{
    /// <summary>Id der Rechnung.</summary>
    public Guid InvoiceId { get; init; }

    /// <summary><c>intInvoiceID</c>.</summary>
    public int? InvoiceLegacyId { get; init; }

    /// <summary>Status (35 Entwurf, 40, 45).</summary>
    public int Status { get; init; }

    /// <summary>1 Rechnung, 2 Gutschrift.</summary>
    public int Kind { get; init; } = (int)InvoiceKind.Invoice;

    public bool IsSeries { get; init; }

    public DateOnly InvoiceDate { get; init; }

    /// <summary>Kurs des Kopfs (nur ausgewiesen, Punkt 10).</summary>
    public decimal ExchangeRate { get; init; } = 1m;

    /// <summary>Id der Rechnungszeile.</summary>
    public Guid LineId { get; init; }

    /// <summary><c>intInvoiceDID</c>.</summary>
    public int? LineLegacyId { get; init; }

    /// <summary>Menge der Rechnungszeile.</summary>
    public decimal LineQuantity { get; init; }

    /// <summary>Faktor der Rechnungszeile (<c>decHRPeriod</c>, zwei Stellen; anders als die Periode nicht gerundet, F-23).</summary>
    public decimal LineFactor { get; init; }

    /// <summary>Einzelpreis in der Hauswährung.</summary>
    public decimal UnitPrice { get; init; }

    /// <summary>Rabatt der Zeile in %.</summary>
    public decimal DiscountPercent { get; init; }

    /// <summary>
    /// Total der Zeile in der Hauswährung nach allen Rabatten (Netto − D1 − D2 − D3 − D4; Rabattstufen 2 bis 4 des
    /// Kopfs wirken je Zeile), vor MwSt. (Punkt 10).
    /// </summary>
    public decimal TotalAmount { get; init; }

    /// <summary>«Abschlussrechnung» der Zeile.</summary>
    public bool LineIsFinal { get; init; }

    /// <summary>Artikel mit Pauschalpreis.</summary>
    public bool IsFlatPrice { get; init; }

    /// <summary>Nicht gelöschte Perioden der Zeile insgesamt (auch ausserhalb des Zeitraums oder ohne Position).</summary>
    public int LinePeriodCount { get; init; }

    /// <summary>Entwurf: nie verbucht (Status unter 40).</summary>
    public bool IsDraft => Status < InvoiceStatus.LegacyClosed;

    /// <summary>Fremdwährung (Kurs weder 0 noch 1).</summary>
    public bool IsForeign => ExchangeRate is not 0m and not 1m;

    /// <summary>Gutschrift (Art 2); getrennt ausgewiesen (Nachprüfung Punkt 6).</summary>
    public bool IsCreditNote => Kind == (int)InvoiceKind.CreditNote;

    /// <summary>
    /// Die Periode deckt Zeit für «fakturiert bis»: verbuchte Rechnung (Status ab 40) der Art «Rechnung», wie das
    /// Mietkonto in Helios (nur Art «Rechnung») und der Export ohne Entwürfe (Fehler C).
    /// </summary>
    public bool CoversTime => !IsDraft && Kind == (int)InvoiceKind.Invoice;
}

/// <summary>Eine übernommene Periode mit Rechnung und Rechnungszeile.</summary>
internal sealed record RentPeriodCheckRow
{
    public int LegacyId { get; init; }

    public bool IsFinalInvoice { get; init; }

    public Guid? RentAccountLineId { get; init; }

    public int? LegacyRentAccountLineId { get; init; }

    public DateOnly DateFrom { get; init; }

    public DateOnly DateTo { get; init; }

    public decimal Quantity { get; init; }

    public decimal Period { get; init; }

    public required RentPeriodCheckInvoice Invoice { get; init; }

    /// <summary>Die Periode für den Vergleich.</summary>
    public RentCheckedPeriod ToPeriod() => new(LegacyId, DateFrom, DateTo, Quantity, Period);
}

/// <summary>Abfragen des Prüflaufs (nur lesend).</summary>
internal static class RentPeriodCheckQueries
{
    /// <summary>
    /// Übernommene, nicht gelöschte Rechnungsperioden mit Beginn im Zeitraum, mit Rechnung und Rechnungszeile, nach
    /// altem Schlüssel geblättert (Index (tenant_id, legacy_id)); dieselbe Auswahl wie
    /// <see cref="RentImportLookups.CheckPeriodsQuery"/>. Die Anzahl Perioden der Zeile kommt über den Index auf
    /// <c>line_id</c>.
    /// </summary>
    public static async Task<List<RentPeriodCheckRow>> PeriodsAsync(
        InvoiceDbContext context,
        Guid tenantId,
        DateOnly firstDay,
        DateOnly lastDay,
        int afterLegacyId,
        int take,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var periods = context.Set<InvoiceLinePeriod>().IgnoreQueryFilters().AsNoTracking();
        var lines = context.Set<InvoiceLine>().IgnoreQueryFilters().AsNoTracking();
        var invoices = context.Set<InvoiceDocument>().IgnoreQueryFilters().AsNoTracking();
        var rows = await (
                from period in periods
                where period.TenantId == tenantId
                    && !period.IsDeleted
                    && period.LegacyId != null
                    && period.LegacyId > afterLegacyId
                    && period.DateFrom >= firstDay
                    && period.DateFrom <= lastDay
                join line in lines on period.LineId equals line.Id
                join invoice in invoices on period.InvoiceId equals invoice.Id
                orderby period.LegacyId
                select new
                {
                    LegacyId = period.LegacyId!.Value,
                    period.IsFinalInvoice,
                    period.RentAccountLineId,
                    period.LegacyRentAccountLineId,
                    period.DateFrom,
                    period.DateTo,
                    period.Quantity,
                    period.Period,
                    InvoiceId = invoice.Id,
                    InvoiceLegacyId = invoice.LegacyId,
                    invoice.Status,
                    invoice.Kind,
                    invoice.IsSeries,
                    invoice.InvoiceDate,
                    invoice.ExchangeRate,
                    LineId = line.Id,
                    LineLegacyId = line.LegacyId,
                    LineQuantity = line.Quantity,
                    LineFactor = line.Factor,
                    line.UnitPrice,
                    line.DiscountPercent,
                    LineTotal = line.NetAmount - line.Discount1Amount - line.Discount2Amount - line.Discount3Amount - line.Discount4Amount,
                    LineIsFinal = line.IsFinalInvoice,
                    line.IsFlatPrice,
                    LinePeriodCount = periods.Count(other => other.LineId == period.LineId && !other.IsDeleted),
                })
            .Take(take)
            .ToListAsync(cancellationToken);
        return rows
            .Select(row => new RentPeriodCheckRow
            {
                LegacyId = row.LegacyId,
                IsFinalInvoice = row.IsFinalInvoice,
                RentAccountLineId = row.RentAccountLineId,
                LegacyRentAccountLineId = row.LegacyRentAccountLineId,
                DateFrom = row.DateFrom,
                DateTo = row.DateTo,
                Quantity = row.Quantity,
                Period = row.Period,
                Invoice = new RentPeriodCheckInvoice
                {
                    InvoiceId = row.InvoiceId.Value,
                    InvoiceLegacyId = row.InvoiceLegacyId,
                    Status = row.Status,
                    Kind = (int)row.Kind,
                    IsSeries = row.IsSeries,
                    InvoiceDate = row.InvoiceDate,
                    ExchangeRate = row.ExchangeRate,
                    LineId = row.LineId.Value,
                    LineLegacyId = row.LineLegacyId,
                    LineQuantity = row.LineQuantity,
                    LineFactor = row.LineFactor,
                    UnitPrice = row.UnitPrice,
                    DiscountPercent = row.DiscountPercent,
                    TotalAmount = row.LineTotal,
                    LineIsFinal = row.LineIsFinal,
                    IsFlatPrice = row.IsFlatPrice,
                    LinePeriodCount = row.LinePeriodCount,
                },
            })
            .ToList();
    }

    /// <summary>Punkt 4: Mindestmenge je Artikel (Id → <c>decMinQty</c>), auch gelöschter Artikel.</summary>
    public static async Task<Dictionary<Guid, decimal>> MinQuantitiesAsync(
        ItemDbContext context,
        Guid tenantId,
        IReadOnlyCollection<Guid> itemIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0)
        {
            return [];
        }

        var wanted = itemIds.Select(id => new ItemId(id)).ToList();
        var items = await context.Set<ItemDefinition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId && wanted.Contains(item.Id))
            .Select(item => new { item.Id, item.MinQuantity })
            .ToListAsync(cancellationToken);
        return items.ToDictionary(item => item.Id.Value, item => item.MinQuantity);
    }
}
