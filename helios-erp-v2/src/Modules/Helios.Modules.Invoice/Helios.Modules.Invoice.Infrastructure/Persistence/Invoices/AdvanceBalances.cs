using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Infrastructure.Persistence.Invoices;

/// <summary>Definitive Gutschriften einer Rechnung: Summe ihrer Gesamtbeträge.</summary>
/// <param name="SourceInvoiceId">Die gutgeschriebene Rechnung (<c>SourceInvoiceId</c> der Gutschriften).</param>
/// <param name="GrossAmount">Summe in Hauswährung.</param>
/// <param name="GrossAmountForeign">Summe in Fremdwährung.</param>
internal sealed record AdvanceCredited(Guid SourceInvoiceId, decimal GrossAmount, decimal GrossAmountForeign);

/// <summary>Akonto einer übernommenen definitiven Rechnung, wie im Altsystem gespeichert (<c>decAkonto</c>).</summary>
/// <param name="InvoiceId">Die Rechnung, die das Akonto abzieht.</param>
/// <param name="InvoiceDate">Ihr Rechnungsdatum.</param>
/// <param name="Amount">Akonto in Hauswährung.</param>
/// <param name="AmountForeign">Akonto in Fremdwährung.</param>
internal sealed record LegacyAdvanceUse(InvoiceDocumentId InvoiceId, DateOnly InvoiceDate, decimal Amount, decimal AmountForeign);

/// <summary>
/// Rest der Akontorechnungen im Dialog «Akonto» (R-52), ohne Datenbank. «Bereits angerechnet» umfasst:
/// <list type="number">
/// <item>Abzüge anderer, nicht gelöschter Rechnungen, voll, auch wenn die abziehende Rechnung per
/// Gutschrift storniert ist (betraege/B5 b, Nachprüfung): Die Storno-Gutschrift ist eine Abschrift ohne
/// Akonto (R-76) und schreibt den ganzen Betrag gut, auch den Teil, den die Akontorechnung bezahlt hat.
/// Das Akonto ist damit dem Kunden zurückgegeben; ein zweiter Abzug liesse ihn eine Leistung um das
/// Akonto zu tief bezahlen.</item>
/// <item>Definitive Gutschriften der Akontorechnung selbst (betraege/B5 a), auch eine Teilgutschrift.</item>
/// <item>Bei übernommenen Akontorechnungen das Akonto späterer übernommener Rechnungen desselben Dossiers
/// und Kunden (uebernahme/B3, betraege/B5 c). Das Altsystem führt nur die Summe im Kopf
/// (<c>decAkonto</c>), nicht die angerechnete Akontorechnung; verteilt wird darum der Reihe nach, älteste
/// Akontorechnung zuerst, je höchstens bis zu ihrem Rest. Lieber ein zu kleiner Rest (der Betrag lässt
/// sich von Hand eingeben) als eine doppelte Anrechnung mit zu tiefem Zahlbetrag.</item>
/// </list>
/// </summary>
internal static class AdvanceBalances
{
    /// <summary>Die Zeilen des Dialogs in der Reihenfolge von <paramref name="heads"/>.</summary>
    /// <param name="heads">Die Akontorechnungen, älteste zuerst.</param>
    /// <param name="deductions">Abzüge je Akontorechnung und abziehender Rechnung.</param>
    /// <param name="credits">Definitive Gutschriften der Akontorechnungen.</param>
    /// <param name="legacyUses">Akonto übernommener Rechnungen desselben Dossiers und Kunden.</param>
    public static IReadOnlyList<AdvanceInvoiceRow> Compute(
        IReadOnlyList<AdvanceInvoiceHead> heads,
        IReadOnlyList<AdvanceDeducted> deductions,
        IReadOnlyList<AdvanceCredited> credits,
        IReadOnlyList<LegacyAdvanceUse> legacyUses)
    {
        ArgumentNullException.ThrowIfNull(heads);
        ArgumentNullException.ThrowIfNull(deductions);
        ArgumentNullException.ThrowIfNull(credits);
        ArgumentNullException.ThrowIfNull(legacyUses);

        var credited = credits
            .GroupBy(credit => credit.SourceInvoiceId)
            .ToDictionary(group => group.Key, group => (Home: group.Sum(credit => credit.GrossAmount), Foreign: group.Sum(credit => credit.GrossAmountForeign)));
        var deductionsByAdvance = deductions.ToLookup(deduction => deduction.AdvanceInvoiceId);
        var pool = legacyUses
            .OrderBy(use => use.InvoiceDate)
            .Select(use => new LegacyPoolEntry(use.InvoiceId, use.InvoiceDate, Math.Max(0m, use.Amount), Math.Max(0m, use.AmountForeign)))
            .ToList();

        var taken = new Dictionary<InvoiceDocumentId, (decimal Home, decimal Foreign)>();
        foreach (var head in heads.OrderBy(head => head.InvoiceDate).ThenBy(head => head.Number))
        {
            var home = 0m;
            var foreign = 0m;
            foreach (var deduction in deductionsByAdvance[head.Id])
            {
                home += deduction.Amount;
                foreign += deduction.AmountForeign;
            }

            if (credited.TryGetValue(head.Id.Value, out var own))
            {
                home += own.Home;
                foreign += own.Foreign;
            }

            if (head.IsLegacy)
            {
                var (legacyHome, legacyForeign) = TakeFromLegacy(head, pool, Math.Max(0m, head.GrossAmount - home), Math.Max(0m, head.GrossAmountForeign - foreign));
                home += legacyHome;
                foreign += legacyForeign;
            }

            taken[head.Id] = (Round2(home), Round2(foreign));
        }

        return [.. heads.Select(head => new AdvanceInvoiceRow(
            head.Id.Value,
            head.Number,
            head.InvoiceDate,
            head.CurrencyId,
            head.GrossAmount,
            head.GrossAmountForeign,
            taken[head.Id].Home,
            taken[head.Id].Foreign,
            // Nachzug N1 (uebernahme/B3, Vermerk): Die Anrechnung übernommener Akontorechnungen ist geschätzt.
            head.IsLegacy))];
    }

    /// <summary>Verteilt das Akonto späterer übernommener Rechnungen auf die übernommene Akontorechnung, bis zu ihrem Rest.</summary>
    private static (decimal Home, decimal Foreign) TakeFromLegacy(AdvanceInvoiceHead head, List<LegacyPoolEntry> pool, decimal capacity, decimal capacityForeign)
    {
        var home = 0m;
        var foreign = 0m;
        foreach (var entry in pool)
        {
            if (entry.InvoiceId == head.Id || entry.InvoiceDate < head.InvoiceDate)
            {
                continue;
            }

            var takeHome = Math.Min(capacity, entry.Remaining);
            entry.Remaining -= takeHome;
            capacity -= takeHome;
            home += takeHome;

            var takeForeign = Math.Min(capacityForeign, entry.RemainingForeign);
            entry.RemainingForeign -= takeForeign;
            capacityForeign -= takeForeign;
            foreign += takeForeign;
        }

        return (home, foreign);
    }

    private static decimal Round2(decimal value) => Math.Round(value, InvoiceValues.MoneyScale, MidpointRounding.AwayFromZero);

    /// <summary>Was vom Akonto einer übernommenen Rechnung noch zu verteilen ist.</summary>
    private sealed class LegacyPoolEntry(InvoiceDocumentId invoiceId, DateOnly invoiceDate, decimal remaining, decimal remainingForeign)
    {
        public InvoiceDocumentId InvoiceId { get; } = invoiceId;

        public DateOnly InvoiceDate { get; } = invoiceDate;

        public decimal Remaining { get; set; } = remaining;

        public decimal RemainingForeign { get; set; } = remainingForeign;
    }
}
