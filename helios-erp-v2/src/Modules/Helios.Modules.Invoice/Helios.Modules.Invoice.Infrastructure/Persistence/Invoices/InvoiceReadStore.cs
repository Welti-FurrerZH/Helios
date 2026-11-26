using System.Globalization;
using System.Linq.Expressions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>
/// Lesesicht auf Rechnungen (Entwurf 8.3): ohne Verfolgung, nur nicht gelöschte Rechnungen des
/// Mandanten (Filter des Modells). Jede Abfrage ist auf Beleg, Dossier, Kunde, Nummer oder Zeitraum
/// begrenzt und läuft über einen Index der Tabelle <c>invoices</c> bzw. <c>invoice_lines</c>.
/// </summary>
/// <remarks>
/// Die Abfragen stehen als eigene Methoden (<c>…Query</c>) bereit, damit die Tests ihre Übersetzung
/// nach SQL ohne Datenbank prüfen können.
/// </remarks>
internal sealed class InvoiceReadStore(InvoiceDbContext context) : IInvoiceReadStore
{
    /// <summary>Grösste Seite einer Liste.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Stellen der grössten Rechnungsnummer, die die Schnellsuche als Anfang einer Nummer deutet.</summary>
    private const int NumberDigits = 12;

    private IQueryable<InvoiceDocument> Invoices => context.Set<InvoiceDocument>().AsNoTracking();

    private IQueryable<InvoiceLine> Lines => context.Set<InvoiceLine>().AsNoTracking();

    public async Task<PagedResult<InvoiceListRow>> SearchAsync(InvoiceSearchFilter filter, int page, int pageSize, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);

        var (pageNumber, size) = Paging(page, pageSize);
        if (filter.DossierIds is { Count: 0 })
        {
            return PagedResult<InvoiceListRow>.Empty(pageNumber, size);
        }

        var total = await Apply(Invoices, filter).CountAsync(ct).ConfigureAwait(false);
        if (total == 0)
        {
            return PagedResult<InvoiceListRow>.Empty(pageNumber, size);
        }

        var items = await SearchQuery(filter, (pageNumber - 1) * size, size).ToListAsync(ct).ConfigureAwait(false);

        return PagedResult<InvoiceListRow>.Create(items, pageNumber, size, total);
    }

    public Task<IReadOnlyList<InvoiceSummaryRow>> ListByDossierAsync(Guid dossierId, CancellationToken ct) =>
        SummariesAsync(Invoices.Where(invoice => invoice.DossierId == dossierId), ct);

    public Task<IReadOnlyList<InvoiceSummaryRow>> ListByOrderAsync(Guid orderId, CancellationToken ct) =>
        SummariesAsync(ByOrder(orderId), ct);

    public async Task<IReadOnlyList<InvoiceSummaryRow>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            return [];
        }

        var result = new List<InvoiceSummaryRow>(ids.Count);
        foreach (var chunk in ids.Distinct().Chunk(InvoiceRepository.MaxIdsPerCall))
        {
            result.AddRange(await SummariesAsync(ByIds(chunk), ct).ConfigureAwait(false));
        }

        return result;
    }

    public Task<IReadOnlyList<InvoiceSummaryRow>> ListBySeriesRunAsync(Guid seriesRunId, CancellationToken ct) =>
        SummariesAsync(Invoices.Where(invoice => invoice.SeriesRunId == seriesRunId), ct);

    public async Task<DossierInvoiceFactsRow> GetDossierFactsAsync(Guid dossierId, CancellationToken ct)
    {
        var facts = await DossierFactsQuery(dossierId).FirstOrDefaultAsync(ct).ConfigureAwait(false);

        return facts ?? new DossierInvoiceFactsRow(0, 0, null);
    }

    public async Task<IReadOnlyList<Guid>> FindDossierIdsByNumberAsync(long? from, long? to, int limit, CancellationToken ct)
    {
        if (from is null && to is null)
        {
            return [];
        }

        return await DossierIdsByNumberQuery(from, to, limit).ToListAsync(ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AdvanceInvoiceRow>> ListAdvanceInvoicesAsync(
        Guid dossierId,
        Guid customerId,
        Guid? exceptInvoiceId,
        CancellationToken ct)
    {
        var except = InvoiceDocumentId.From(exceptInvoiceId ?? Guid.Empty);
        var invoices = await AdvanceInvoicesQuery(dossierId, customerId, except).ToListAsync(ct).ConfigureAwait(false);
        if (invoices.Count == 0)
        {
            return [];
        }

        var advanceIds = invoices.Select(invoice => invoice.Id).ToList();
        var deducted = await AdvanceDeductedQuery(advanceIds, except).ToListAsync(ct).ConfigureAwait(false);

        // betraege/B5, uebernahme/B3: Gutschriften der Akontorechnungen sowie das Akonto übernommener
        // Rechnungen (decAkonto) mindern den Rest (AdvanceBalances).
        var creditedIds = advanceIds.Select(id => id.Value).ToList();
        var credited = await CreditedQuery(creditedIds).ToListAsync(ct).ConfigureAwait(false);
        var legacyUse = invoices.Any(invoice => invoice.IsLegacy)
            ? await LegacyAdvanceUseQuery(dossierId, customerId, except).ToListAsync(ct).ConfigureAwait(false)
            : [];

        return AdvanceBalances.Compute(invoices, deducted, credited, legacyUse);
    }

    public async Task<bool> IsReferencedAsync(InvoiceReferenceKind kind, Guid id, CancellationToken ct)
    {
        switch (kind)
        {
            case InvoiceReferenceKind.Currency:
                return await Invoices.AnyAsync(invoice => invoice.CurrencyId == id, ct).ConfigureAwait(false);
            case InvoiceReferenceKind.Bank:
                return await Invoices.AnyAsync(invoice => invoice.BankId == id, ct).ConfigureAwait(false);
            case InvoiceReferenceKind.Customer:
                return await Invoices.AnyAsync(invoice => invoice.CustomerId == id, ct).ConfigureAwait(false);
            case InvoiceReferenceKind.VatCode:
                return await Invoices.AnyAsync(invoice => invoice.VatCodeId == id, ct).ConfigureAwait(false)
                    || await LinesWithVatCode(id).AnyAsync(ct).ConfigureAwait(false);
            default:
                return false;
        }
    }

    public async Task<PagedResult<LedgerExportRow>> ListLedgerExportsAsync(LedgerExportState? state, int page, int pageSize, CancellationToken ct)
    {
        var (pageNumber, size) = Paging(page, pageSize);

        var total = await LedgerExports(state).CountAsync(ct).ConfigureAwait(false);
        if (total == 0)
        {
            return PagedResult<LedgerExportRow>.Empty(pageNumber, size);
        }

        var items = await LedgerExportsQuery(state, (pageNumber - 1) * size, size).ToListAsync(ct).ConfigureAwait(false);

        return PagedResult<LedgerExportRow>.Create(items, pageNumber, size, total);
    }

    /// <summary>Eine Seite der Suche: Entwürfe (ohne Nummer) zuoberst, danach die neueste Nummer zuerst.</summary>
    internal IQueryable<InvoiceListRow> SearchQuery(InvoiceSearchFilter filter, int skip, int take) =>
        Apply(Invoices, filter)
            .OrderBy(invoice => invoice.Number.HasValue)
            .ThenByDescending(invoice => invoice.Number)
            .ThenByDescending(invoice => invoice.InvoiceDate)
            .ThenByDescending(invoice => invoice.Id)
            .Skip(skip)
            .Take(take)
            .Select(invoice => new InvoiceListRow(
                invoice.Id.Value,
                invoice.Number,
                invoice.Kind,
                invoice.Status,
                invoice.InvoiceDate,
                invoice.DossierId,
                invoice.DepartmentId,
                invoice.BranchId,
                invoice.CustomerId,
                invoice.ResponsibleUserId,
                invoice.CurrencyId,
                invoice.GrossAmount,
                invoice.GrossAmountForeign,
                invoice.IsSeries,
                invoice.IsLegacy,
                invoice.LedgerExportState));

    /// <summary>Rechnungen mit mindestens einer nicht gelöschten Position des Auftrags.</summary>
    internal IQueryable<InvoiceDocument> ByOrder(Guid orderId)
    {
        var invoiceIds = Lines.Where(line => line.OrderId == orderId).Select(line => line.InvoiceId);
        return Invoices.Where(invoice => invoiceIds.Contains(invoice.Id));
    }

    internal IQueryable<InvoiceDocument> ByIds(IEnumerable<Guid> ids)
    {
        var wanted = ids.Select(InvoiceDocumentId.From).ToList();
        return Invoices.Where(invoice => wanted.Contains(invoice.Id));
    }

    /// <summary>Anzahl, Anzahl Entwürfe und spätestes Rechnungsdatum der Rechnungen eines Dossiers (R-79).</summary>
    internal IQueryable<DossierInvoiceFactsRow> DossierFactsQuery(Guid dossierId) =>
        Invoices
            .Where(invoice => invoice.DossierId == dossierId)
            .GroupBy(invoice => invoice.DossierId)
            .Select(group => new DossierInvoiceFactsRow(
                group.Count(),
                group.Count(invoice => invoice.Status == InvoiceStatus.Draft),
                group.Max(invoice => (DateOnly?)invoice.InvoiceDate)));

    internal IQueryable<Guid> DossierIdsByNumberQuery(long? from, long? to, int limit)
    {
        var query = Invoices.Where(invoice => invoice.Number != null);
        if (from is { } numberFrom)
        {
            query = query.Where(invoice => invoice.Number >= numberFrom);
        }

        if (to is { } numberTo)
        {
            query = query.Where(invoice => invoice.Number <= numberTo);
        }

        return query
            .Select(invoice => invoice.DossierId)
            .Distinct()
            .OrderBy(id => id)
            .Take(Math.Clamp(limit, 1, 10_000));
    }

    /// <summary>R-50: Akontorechnung = definitive Rechnung mit mindestens einer Akontoposition.</summary>
    internal IQueryable<AdvanceInvoiceHead> AdvanceInvoicesQuery(Guid dossierId, Guid customerId, InvoiceDocumentId except)
    {
        var advanceLines = Lines.Where(line => line.IsAdvance);
        return Invoices
            .Where(invoice => invoice.DossierId == dossierId
                && invoice.CustomerId == customerId
                && invoice.Kind == InvoiceKind.Invoice
                && invoice.Status >= InvoiceStatus.LegacyClosed
                && invoice.Number != null
                && invoice.Id != except
                && advanceLines.Any(line => line.InvoiceId == invoice.Id))
            .OrderBy(invoice => invoice.InvoiceDate)
            .ThenBy(invoice => invoice.Number)
            .Select(invoice => new AdvanceInvoiceHead(
                invoice.Id,
                invoice.Number!.Value,
                invoice.InvoiceDate,
                invoice.CurrencyId,
                invoice.GrossAmount,
                invoice.GrossAmountForeign,
                invoice.IsLegacy));
    }

    /// <summary>
    /// R-52: bereits angerechnet = Abzüge anderer, nicht gelöschter Rechnungen, je Akontorechnung und
    /// abziehender Rechnung. Auch der Abzug einer per Gutschrift stornierten Rechnung zählt voll
    /// (betraege/B5 b, Nachprüfung): Die Storno-Gutschrift trägt kein Akonto (R-76) und schreibt den ganzen
    /// Betrag gut, auch den Teil, den die Akontorechnung bezahlt hat; sie gibt das Akonto also zurück.
    /// </summary>
    internal IQueryable<AdvanceDeducted> AdvanceDeductedQuery(List<InvoiceDocumentId> advanceIds, InvoiceDocumentId except) =>
        context.Set<InvoiceAdvanceDeduction>()
            .AsNoTracking()
            .Where(deduction => advanceIds.Contains(deduction.AdvanceInvoiceId) && deduction.InvoiceId != except)
            .Join(Invoices, deduction => deduction.InvoiceId, invoice => invoice.Id, (deduction, invoice) => deduction)
            .GroupBy(deduction => new { deduction.AdvanceInvoiceId, deduction.InvoiceId })
            .Select(group => new AdvanceDeducted(
                group.Key.AdvanceInvoiceId,
                group.Key.InvoiceId,
                group.Sum(row => row.Amount),
                group.Sum(row => row.AmountForeign)));

    /// <summary>
    /// betraege/B5: definitive Gutschriften (Status 40 und 45) je Quellrechnung, Summe ihrer
    /// Gesamtbeträge; über den Index auf <c>SourceInvoiceId</c>.
    /// </summary>
    internal IQueryable<AdvanceCredited> CreditedQuery(List<Guid> sourceInvoiceIds) =>
        Invoices
            .Where(invoice => invoice.Kind == InvoiceKind.CreditNote
                && invoice.Status >= InvoiceStatus.LegacyClosed
                && invoice.SourceInvoiceId != null
                && sourceInvoiceIds.Contains(invoice.SourceInvoiceId.Value))
            .GroupBy(invoice => invoice.SourceInvoiceId!.Value)
            .Select(group => new AdvanceCredited(
                group.Key,
                group.Sum(invoice => invoice.GrossAmount),
                group.Sum(invoice => invoice.GrossAmountForeign)));

    /// <summary>
    /// uebernahme/B3: aus dem Altsystem übernommene Rechnungen desselben Dossiers und Kunden mit einem
    /// Akonto ohne Abzugszeile (<c>decAkonto</c>), älteste zuerst; je Rechnung das Akonto abzüglich ihrer
    /// eigenen Abzüge. Massgebend ist <c>LegacyId</c>, nicht <c>IsLegacy</c>: Ein übernommener Entwurf, den
    /// der Nachbau speichert oder abschliesst, verliert <c>IsLegacy</c>, sein Akonto bleibt aber ohne
    /// Abzugszeile (Nachprüfung). Entwürfe zählen wie die Abzüge von Entwürfen (R-52). Welche
    /// Akontorechnung das Akonto angerechnet hat, führt das Altsystem nicht.
    /// </summary>
    internal IQueryable<LegacyAdvanceUse> LegacyAdvanceUseQuery(Guid dossierId, Guid customerId, InvoiceDocumentId except)
    {
        var deductions = context.Set<InvoiceAdvanceDeduction>().AsNoTracking();
        return Invoices
            .Where(invoice => invoice.DossierId == dossierId
                && invoice.CustomerId == customerId
                && invoice.LegacyId != null
                && invoice.Kind == InvoiceKind.Invoice
                && invoice.Id != except
                && (invoice.AdvanceAmount > 0m || invoice.AdvanceAmountForeign > 0m))
            .OrderBy(invoice => invoice.InvoiceDate)
            .ThenBy(invoice => invoice.Number)
            .Select(invoice => new LegacyAdvanceUse(
                invoice.Id,
                invoice.InvoiceDate,
                invoice.AdvanceAmount - (deductions.Where(deduction => deduction.InvoiceId == invoice.Id).Sum(deduction => (decimal?)deduction.Amount) ?? 0m),
                invoice.AdvanceAmountForeign - (deductions.Where(deduction => deduction.InvoiceId == invoice.Id).Sum(deduction => (decimal?)deduction.AmountForeign) ?? 0m)));
    }

    /// <summary>Positionen nicht gelöschter Rechnungen mit dem MwSt.-Code.</summary>
    internal IQueryable<InvoiceLine> LinesWithVatCode(Guid vatCodeId) =>
        Lines.Where(line => line.VatCodeId == vatCodeId && Invoices.Any(invoice => invoice.Id == line.InvoiceId));

    /// <summary>Eine Seite der Übergabesätze nicht gelöschter Rechnungen, älteste zuerst.</summary>
    internal IQueryable<LedgerExportRow> LedgerExportsQuery(LedgerExportState? state, int skip, int take) =>
        LedgerExports(state)
            .Join(Invoices, export => export.InvoiceId, invoice => invoice.Id, (export, invoice) => new { export, invoice })
            .OrderBy(row => row.export.QueuedAt)
            .ThenBy(row => row.export.Id)
            .Skip(skip)
            .Take(take)
            .Select(row => new LedgerExportRow(
                row.invoice.Id.Value,
                row.invoice.Number,
                row.invoice.Kind,
                row.invoice.InvoiceDate,
                row.invoice.CurrencyId,
                row.invoice.GrossAmount,
                row.invoice.GrossAmountForeign,
                row.export.State,
                row.export.QueuedAt,
                row.export.ExportedAt,
                row.export.Attempts,
                row.export.LastError,
                row.export.ExternalReference));

    /// <summary>Kurzangaben, neueste zuerst.</summary>
    internal static IQueryable<InvoiceSummaryRow> Summaries(IQueryable<InvoiceDocument> query) =>
        query
            .OrderByDescending(invoice => invoice.InvoiceDate)
            .ThenByDescending(invoice => invoice.Number)
            .ThenByDescending(invoice => invoice.Id)
            .Select(invoice => new InvoiceSummaryRow(
                invoice.Id.Value,
                invoice.Number,
                invoice.Kind,
                invoice.Status,
                invoice.InvoiceDate,
                invoice.PeriodEndDate,
                invoice.DossierId,
                invoice.TargetDossierId,
                invoice.CustomerId,
                invoice.InvoiceAddressId,
                invoice.InvoiceContactId,
                invoice.VatCodeId,
                invoice.CurrencyId,
                invoice.GrossAmount,
                invoice.GrossAmountForeign,
                invoice.AdvanceAmount,
                invoice.IsSeries,
                invoice.SeriesRunId,
                invoice.IsLegacy,
                invoice.LedgerExportState,
                invoice.Version));

    /// <summary>
    /// Die Bereiche von Rechnungsnummern, die mit den Ziffern beginnen: «125» trifft 125, 1250 bis 1259,
    /// 12500 bis 12599 usw. Jeder Bereich läuft über den Index auf der Nummer.
    /// </summary>
    internal static IReadOnlyList<(long From, long To)> NumberPrefixRanges(string? text)
    {
        var digits = (text ?? string.Empty).Trim().Replace(" ", string.Empty, StringComparison.Ordinal);
        if (digits.Length is < 1 or > NumberDigits
            || !digits.All(char.IsAsciiDigit)
            || !long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value <= 0)
        {
            return [];
        }

        // Führende Nullen zählen nicht zur Nummer.
        var length = value.ToString(CultureInfo.InvariantCulture).Length;
        var ranges = new List<(long From, long To)>();
        var scale = 1L;
        for (var total = length; total <= NumberDigits; total++)
        {
            ranges.Add((value * scale, (value * scale) + scale - 1));
            scale *= 10;
        }

        return ranges;
    }

    private static IQueryable<InvoiceDocument> Apply(IQueryable<InvoiceDocument> query, InvoiceSearchFilter filter)
    {
        if (filter.DepartmentId is { } departmentId)
        {
            query = query.Where(invoice => invoice.DepartmentId == departmentId);
        }

        if (filter.BranchId is { } branchId)
        {
            query = query.Where(invoice => invoice.BranchId == branchId);
        }

        if (filter.NumberFrom is { } numberFrom)
        {
            query = query.Where(invoice => invoice.Number >= numberFrom);
        }

        if (filter.NumberTo is { } numberTo)
        {
            query = query.Where(invoice => invoice.Number <= numberTo);
        }

        if (filter.InvoiceDateFrom is { } dateFrom)
        {
            query = query.Where(invoice => invoice.InvoiceDate >= dateFrom);
        }

        if (filter.InvoiceDateTo is { } dateTo)
        {
            query = query.Where(invoice => invoice.InvoiceDate <= dateTo);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(invoice => invoice.Status == status);
        }

        if (filter.Kind is { } kind)
        {
            query = query.Where(invoice => invoice.Kind == kind);
        }

        if (filter.ResponsibleUserId is { } responsibleUserId)
        {
            query = query.Where(invoice => invoice.ResponsibleUserId == responsibleUserId);
        }

        if (filter.AmountFrom is { } amountFrom)
        {
            query = query.Where(invoice => invoice.GrossAmount >= amountFrom);
        }

        if (filter.AmountTo is { } amountTo)
        {
            query = query.Where(invoice => invoice.GrossAmount <= amountTo);
        }

        if (filter.CustomerIds is { Count: > 0 } customerIds)
        {
            var wanted = customerIds.Distinct().ToList();
            query = query.Where(invoice => wanted.Contains(invoice.CustomerId));
        }

        if (filter.DossierIds is { Count: > 0 } dossierIds)
        {
            var wanted = dossierIds.Distinct().ToList();
            query = query.Where(invoice => wanted.Contains(invoice.DossierId));
        }

        if (filter.IsSeries is { } isSeries)
        {
            query = query.Where(invoice => invoice.IsSeries == isSeries);
        }

        if (filter.SeriesRunId is { } seriesRunId)
        {
            query = query.Where(invoice => invoice.SeriesRunId == seriesRunId);
        }

        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var ranges = NumberPrefixRanges(filter.Text);

            // Die Schnellsuche kennt nur die Nummer; ein Text ohne Ziffern trifft nichts.
            query = ranges.Count == 0 ? query.Where(invoice => false) : query.Where(NumberInAnyRange(ranges));
        }

        return query;
    }

    /// <summary>Baut «Nummer in einem der Bereiche» als eine Bedingung (Bereiche mit ODER verknüpft).</summary>
    private static Expression<Func<InvoiceDocument, bool>> NumberInAnyRange(IReadOnlyList<(long From, long To)> ranges)
    {
        var invoice = Expression.Parameter(typeof(InvoiceDocument), "invoice");
        var number = Expression.Property(invoice, nameof(InvoiceDocument.Number));

        Expression? body = null;
        foreach (var (from, to) in ranges)
        {
            var inRange = Expression.AndAlso(
                Expression.GreaterThanOrEqual(number, Expression.Constant(from, typeof(long?))),
                Expression.LessThanOrEqual(number, Expression.Constant(to, typeof(long?))));
            body = body is null ? inRange : Expression.OrElse(body, inRange);
        }

        return Expression.Lambda<Func<InvoiceDocument, bool>>(body ?? Expression.Constant(false), invoice);
    }

    private IQueryable<InvoiceLedgerExport> LedgerExports(LedgerExportState? state)
    {
        var exports = context.Set<InvoiceLedgerExport>()
            .AsNoTracking()
            .Where(export => Invoices.Any(invoice => invoice.Id == export.InvoiceId));
        return state is { } wanted ? exports.Where(export => export.State == wanted) : exports;
    }

    private static async Task<IReadOnlyList<InvoiceSummaryRow>> SummariesAsync(IQueryable<InvoiceDocument> query, CancellationToken ct) =>
        await Summaries(query).ToListAsync(ct).ConfigureAwait(false);

    private static (int Page, int PageSize) Paging(int page, int pageSize) =>
        (Math.Max(1, page), Math.Clamp(pageSize, 1, MaxPageSize));
}

/// <summary>Kopf einer Akontorechnung in der Abfrage des Dialogs «Akonto».</summary>
/// <param name="IsLegacy">Aus dem Altsystem übernommen: ihre Anrechnung dort zählt mit (uebernahme/B3).</param>
internal sealed record AdvanceInvoiceHead(
    InvoiceDocumentId Id,
    long Number,
    DateOnly InvoiceDate,
    Guid CurrencyId,
    decimal GrossAmount,
    decimal GrossAmountForeign,
    bool IsLegacy = false);

/// <summary>Summe der Abzüge einer Akontorechnung auf einer Rechnung.</summary>
/// <param name="AdvanceInvoiceId">Die angerechnete Akontorechnung.</param>
/// <param name="InvoiceId">Die Rechnung, die den Abzug trägt.</param>
/// <param name="Amount">Abzug in Hauswährung.</param>
/// <param name="AmountForeign">Abzug in Fremdwährung.</param>
internal sealed record AdvanceDeducted(
    InvoiceDocumentId AdvanceInvoiceId,
    InvoiceDocumentId InvoiceId,
    decimal Amount,
    decimal AmountForeign);
