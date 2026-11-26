using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>Abbildung zwischen Aggregat, Rechenergebnis und den Datensätzen der Oberfläche.</summary>
internal static class InvoiceMapping
{
    public static InvoiceHeaderInput ToHeaderInput(InvoiceDocument invoice) => new()
    {
        Kind = invoice.Kind,
        DossierId = InvoiceSupport.NonEmpty(invoice.DossierId),
        TargetDossierId = invoice.TargetDossierId,
        DepartmentId = InvoiceSupport.NonEmpty(invoice.DepartmentId),
        BranchId = invoice.BranchId,
        ResponsibleUserId = InvoiceSupport.NonEmpty(invoice.ResponsibleUserId),
        CustomerId = InvoiceSupport.NonEmpty(invoice.CustomerId),
        InvoiceAddressId = invoice.InvoiceAddressId,
        InvoiceContactId = invoice.InvoiceContactId,
        AddressText = invoice.AddressText,
        ValueDate = invoice.ValueDate,
        PeriodEndDate = invoice.PeriodEndDate,
        PaymentTermNumber = invoice.PaymentTermNumber,
        CurrencyId = InvoiceSupport.NonEmpty(invoice.CurrencyId),
        VatCodeId = InvoiceSupport.NonEmpty(invoice.VatCodeId),
        BankId = InvoiceSupport.NonEmpty(invoice.BankId),
        PaymentSlipKind = invoice.PaymentSlipKind,
        DiscountPercent = invoice.DiscountPercent,
        Discount2Percent = invoice.Discount2Percent,
        Discount3Percent = invoice.Discount3Percent,
        Discount4Percent = invoice.Discount4Percent,
        HeaderText = invoice.HeaderText,
        FooterText = invoice.FooterText,
        AdvanceAmount = invoice.AdvanceAmount,
        AdvanceAmountForeign = invoice.AdvanceAmountForeign,
        SourceInvoiceId = invoice.SourceInvoiceId,
    };

    public static InvoiceHeaderInput ToHeaderInput(InvoiceHeaderData header) => new()
    {
        Kind = header.Kind,
        DossierId = InvoiceSupport.NonEmpty(header.DossierId),
        TargetDossierId = header.TargetDossierId,
        DepartmentId = InvoiceSupport.NonEmpty(header.DepartmentId),
        BranchId = header.BranchId,
        ResponsibleUserId = InvoiceSupport.NonEmpty(header.ResponsibleUserId),
        CustomerId = InvoiceSupport.NonEmpty(header.CustomerId),
        InvoiceAddressId = header.InvoiceAddressId,
        InvoiceContactId = header.InvoiceContactId,
        AddressText = header.AddressText,
        ValueDate = header.ValueDate,
        PeriodEndDate = header.PeriodEndDate,
        PaymentTermNumber = header.PaymentTermNumber,
        CurrencyId = InvoiceSupport.NonEmpty(header.CurrencyId),
        VatCodeId = InvoiceSupport.NonEmpty(header.VatCodeId),
        BankId = InvoiceSupport.NonEmpty(header.BankId),
        PaymentSlipKind = header.PaymentSlipKind,
        DiscountPercent = header.DiscountPercent,
        Discount2Percent = header.Discount2Percent,
        Discount3Percent = header.Discount3Percent,
        Discount4Percent = header.Discount4Percent,
        HeaderText = header.HeaderText,
        FooterText = header.FooterText,
        AdvanceAmount = header.AdvanceAmount,
        AdvanceAmountForeign = header.AdvanceAmountForeign,
        SourceInvoiceId = header.SourceInvoiceId,
    };

    /// <summary>Eine Position mit ihren Beträgen; ohne <paramref name="amounts"/> sind alle Beträge 0.</summary>
    public static InvoiceLineDto ToLineDto(InvoiceLineData line, InvoiceLineAmounts? amounts, string accountName, bool isForeignPriceLeading = false) =>
        new()
        {
            Id = line.Id.IsEmpty ? null : line.Id.Value,
            Sequence = line.Sequence,
            Origin = line.Origin,
            OrderId = line.OrderId,
            OrderNumber = line.OrderNumber,
            OrderReference = line.OrderReference,
            OrderTaskId = line.OrderTaskId,
            DocumentNumber = line.DocumentNumber,
            OrderPositionId = line.OrderPositionId,
            ItemId = line.ItemId,
            ItemNumber = line.ItemNumber,
            ItemName = line.ItemName,
            UnitNumber = line.UnitNumber,
            IsOverwritable = line.IsOverwritable,
            IsDiscountAllowed = line.IsDiscountAllowed,
            IsFlatPrice = line.IsFlatPrice,
            Kind = line.Kind,
            TextBlock = line.TextBlock,
            LedgerAccountId = line.LedgerAccountId,
            LedgerAccountNumber = line.LedgerAccountNumber,
            LedgerAccountName = accountName,
            Quantity = line.Quantity,
            Factor = line.Factor,
            UnitPrice = line.UnitPrice,
            UnitPriceForeign = line.UnitPriceForeign,
            IsForeignPriceLeading = isForeignPriceLeading,
            // Nach der Rechnung trägt die Position den wirksamen Rabatt (Vertrag RK-4).
            DiscountPercent = amounts?.EffectiveDiscountPercent ?? line.DiscountPercent,
            EffectiveDiscountPercent = amounts?.EffectiveDiscountPercent ?? line.DiscountPercent,
            VatCodeId = line.VatCodeId,
            VatRatePercent = line.VatRatePercent,
            VatKey = line.VatKey,
            ServiceDate = line.ServiceDate,
            DateFrom = line.DateFrom,
            DateTo = line.DateTo,
            IsFinalInvoice = line.IsFinalInvoice,
            HasReturns = line.HasReturns,
            IsAdvance = line.IsAdvance,
            Periods = [.. line.Periods.Select(ToPeriodInput)],
            NetAmount = amounts?.Home.Net ?? 0m,
            Discount1Amount = amounts?.Home.Discount1 ?? 0m,
            Discount2Amount = amounts?.Home.Discount2 ?? 0m,
            Discount3Amount = amounts?.Home.Discount3 ?? 0m,
            Discount4Amount = amounts?.Home.Discount4 ?? 0m,
            DiscountAmount = amounts?.Home.Discount ?? 0m,
            VatAmount = amounts?.VatAmount ?? 0m,
            GrossAmount = amounts?.GrossAmount ?? 0m,
            NetAmountForeign = amounts?.Foreign.Net ?? 0m,
            Discount1AmountForeign = amounts?.Foreign.Discount1 ?? 0m,
            Discount2AmountForeign = amounts?.Foreign.Discount2 ?? 0m,
            Discount3AmountForeign = amounts?.Foreign.Discount3 ?? 0m,
            Discount4AmountForeign = amounts?.Foreign.Discount4 ?? 0m,
            DiscountAmountForeign = amounts?.Foreign.Discount ?? 0m,
            VatAmountForeign = amounts?.VatAmountForeign ?? 0m,
            GrossAmountForeign = amounts?.GrossAmountForeign ?? 0m,
        };

    public static InvoiceLinePeriodInput ToPeriodInput(InvoiceLinePeriodData period) =>
        new(
            period.Id?.Value,
            period.OrderId,
            period.ItemId,
            period.RentAccountLineId,
            period.Period,
            period.Quantity,
            period.DateFrom,
            period.DateTo,
            period.IsFinalInvoice);

    public static IReadOnlyList<InvoiceLineDto> ToLineDtos(ComposedInvoice composed)
    {
        var amountsByKey = composed.Amounts.Lines.ToDictionary(line => line.Key);
        return
        [
            .. composed.Lines.Select(line => ToLineDto(
                line,
                amountsByKey.GetValueOrDefault(line.Id.Value),
                composed.AccountNames.GetValueOrDefault(line.Id.Value) ?? string.Empty,
                composed.ForeignLeadingLineIds.Contains(line.Id.Value))),
        ];
    }

    public static IReadOnlyList<InvoiceVatGroupDto> ToVatGroupDtos(
        IEnumerable<InvoiceVatGroup> groups,
        IReadOnlyDictionary<Guid, InvoiceVatRate> vatCodes,
        Func<InvoiceVatGroup, string>? storedKey = null) =>
        [
            .. groups.Select(group =>
            {
                var code = group.VatCodeId is { } id ? vatCodes.GetValueOrDefault(id) : null;
                return new InvoiceVatGroupDto(
                    group.VatCodeId,
                    code?.Name ?? string.Empty,
                    code?.VatKey ?? storedKey?.Invoke(group) ?? string.Empty,
                    group.RatePercent,
                    group.BaseAmount,
                    group.VatAmount,
                    group.BaseAmountForeign,
                    group.VatAmountForeign);
            }),
        ];

    public static InvoiceTotalsDto ToTotalsDto(InvoiceAmountsResult amounts, decimal advanceAmount, decimal advanceAmountForeign) =>
        new(
            amounts.NetAmount,
            amounts.DiscountAmount,
            amounts.VatAmount,
            amounts.GrossAmount,
            amounts.RoundingDifference,
            advanceAmount,
            amounts.PayableAmount,
            amounts.NetAmountForeign,
            amounts.DiscountAmountForeign,
            amounts.VatAmountForeign,
            amounts.GrossAmountForeign,
            advanceAmountForeign,
            amounts.PayableAmountForeign);

    public static InvoiceTotalsDto ToTotalsDto(InvoiceDocument invoice) =>
        new(
            invoice.NetAmount,
            invoice.DiscountAmount,
            invoice.VatAmount,
            invoice.GrossAmount,
            invoice.RoundingDifference,
            invoice.AdvanceAmount,
            invoice.PayableAmount,
            invoice.NetAmountForeign,
            invoice.DiscountAmountForeign,
            invoice.VatAmountForeign,
            invoice.GrossAmountForeign,
            invoice.AdvanceAmountForeign,
            invoice.PayableAmountForeign);

    public static InvoiceSummaryDto ToSummaryDto(InvoiceSummaryRow row) =>
        new(
            row.Id,
            row.Number,
            row.Kind,
            row.Status,
            row.InvoiceDate,
            row.PeriodEndDate,
            row.DossierId,
            row.TargetDossierId,
            row.CustomerId,
            row.CurrencyId,
            row.GrossAmount,
            row.GrossAmountForeign,
            row.AdvanceAmount,
            row.IsSeries,
            row.SeriesRunId,
            row.IsLegacy,
            row.LedgerExportState,
            row.Version);

    public static AdvanceInvoiceDto ToAdvanceDto(AdvanceInvoiceRow row) =>
        new(
            row.InvoiceId,
            row.Number,
            row.InvoiceDate,
            row.CurrencyId,
            row.GrossAmount,
            row.GrossAmountForeign,
            row.DeductedAmount,
            row.DeductedAmountForeign,
            row.RemainingAmount,
            row.RemainingAmountForeign,
            row.IsLegacy);

    /// <summary>Die Etappen der Liste «Auftrag» (R-10, R-13) mit dem auf dieser Rechnung geänderten Datum (R-14).</summary>
    public static IReadOnlyList<InvoiceTaskDto> ToTaskDtos(
        IEnumerable<BillableTask> tasks,
        IReadOnlyDictionary<Guid, DateOnly>? datesOnInvoice = null,
        IReadOnlySet<Guid>? selectedTaskIds = null) =>
        [
            .. tasks
                .OrderBy(task => task.OrderNumber)
                .ThenBy(task => task.TaskNumber)
                .Select(task => new InvoiceTaskDto(
                    task.TaskId,
                    task.OrderId,
                    task.OrderNumber,
                    task.TaskNumber,
                    InvoiceBillingRules.DocumentLabel(task.Kinds, task.TaskNumber),
                    datesOnInvoice is not null && datesOnInvoice.TryGetValue(task.TaskId, out var date) ? date : task.DateFrom,
                    selectedTaskIds?.Contains(task.TaskId) ?? task.IsOnThisInvoice)),
        ];
}
