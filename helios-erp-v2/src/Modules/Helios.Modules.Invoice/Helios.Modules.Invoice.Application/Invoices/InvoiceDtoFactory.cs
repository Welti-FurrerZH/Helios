using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>
/// Bildet <see cref="InvoiceDto"/> aus einer gespeicherten Rechnung oder aus einem Vorschlag und
/// liest dazu die Anzeigenamen gebündelt über die Ports (Vertrag K-2). Liest nur.
/// </summary>
public sealed class InvoiceDtoFactory(
    IInvoiceAccessGuard guard,
    IInvoiceCustomerDirectory customers,
    IInvoiceDossierDirectory dossiers,
    IInvoiceOrganisation organisation,
    IInvoiceFinance finance,
    IInvoiceOrderGateway orders,
    IInvoiceReadStore readStore,
    ICurrentUser currentUser)
{
    /// <summary>Die gespeicherte Rechnung mit Positionen, Summen, Liste «Auftrag», Sperrgründen und Namen (5.1).</summary>
    public async Task<InvoiceDto> FromDocumentAsync(InvoiceDocument invoice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var lines = invoice.Lines;
        var locks = await guard.ReadLocksAsync(invoice, cancellationToken).ConfigureAwait(false);

        // Konten und MwSt.-Codes der Positionen: je ein Aufruf.
        var accountNames = new Dictionary<Guid, string>();
        foreach (var chunk in InvoiceSupport.Chunks(InvoiceSupport.Ids(lines.Select(line => line.LedgerAccountId))))
        {
            foreach (var account in await finance.GetLedgerAccountsAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                accountNames[account.Id] = account.Description;
            }
        }

        var vatCodes = (await finance.ListVatRatesAsync(invoice.InvoiceDate, cancellationToken).ConfigureAwait(false))
            .GroupBy(vat => vat.VatCodeId)
            .ToDictionary(group => group.Key, group => group.First());
        var storedKeys = invoice.VatTotals.ToDictionary(total => (total.VatCodeId, total.RatePercent), total => total.VatKey);

        var advanceIds = invoice.AdvanceDeductions.Select(entry => entry.AdvanceInvoiceId.Value).ToList();
        var related = await ReadInvoiceNumbersAsync([.. advanceIds, .. InvoiceSupport.Ids([invoice.SourceInvoiceId])], cancellationToken)
            .ConfigureAwait(false);

        var header = InvoiceMapping.ToHeaderInput(invoice);
        var names = await ReadNamesAsync(header, invoice.InvoiceDate, invoice.DebtorSnapshot, cancellationToken).ConfigureAwait(false);
        var tasks = await ReadTasksAsync(invoice, cancellationToken).ConfigureAwait(false);
        var baseCurrency = await finance.GetBaseCurrencyAsync(cancellationToken).ConfigureAwait(false);

        var warnings = new List<string>();
        if (invoice.IsDraft && lines.Any(line => line.VatCodeId is null))
        {
            warnings.Add(InvoiceMessages.LineWithoutVatCode);
        }

        if (invoice.IsDraft && lines.Any(line => line.VatCodeId is not null && line.VatRatePercent is null))
        {
            warnings.Add(InvoiceMessages.LineWithoutVatRate);
        }

        return new InvoiceDto
        {
            Id = invoice.Id.Value,
            Version = invoice.Version,
            IsProposal = false,
            Number = invoice.Number,
            Status = invoice.Status,
            Header = header,
            InvoiceDate = invoice.InvoiceDate,
            Language = invoice.Language,
            ExchangeRate = invoice.ExchangeRate,
            IsForeignCurrency = invoice.DebtorSnapshot is { } snapshot
                ? !snapshot.IsBaseCurrency
                : baseCurrency is not null && baseCurrency.Id != invoice.CurrencyId,
            PaymentReferenceType = invoice.PaymentReferenceType,
            PaymentReference = invoice.PaymentReference,
            IsSeries = invoice.IsSeries,
            SeriesRunId = invoice.SeriesRunId,
            FinalizedAt = invoice.FinalizedAt,
            FinalizedByUserId = invoice.FinalizedByUserId,
            LedgerExportState = invoice.LedgerExportState,
            LedgerExportedAt = invoice.LedgerExportedAt,
            IsLegacy = invoice.IsLegacy,
            CanEditValueDate = await CanEditValueDateAsync(cancellationToken).ConfigureAwait(false),
            IsEditable = locks.Count == 0 && currentUser.HasPermission(InvoicePermissions.Edit),
            Lines =
            [
                .. lines.Select(line => InvoiceMapping.ToLineDto(
                    line.ToData(),
                    line.ToAmounts(),
                    line.LedgerAccountId is { } accountId ? accountNames.GetValueOrDefault(accountId) ?? string.Empty : string.Empty)),
            ],
            VatGroups = InvoiceMapping.ToVatGroupDtos(
                invoice.VatTotals.Select(total => total.ToGroup()),
                vatCodes,
                group => storedKeys.GetValueOrDefault((group.VatCodeId, group.RatePercent)) ?? string.Empty),
            Totals = InvoiceMapping.ToTotalsDto(invoice),
            Tasks = tasks,
            Advances =
            [
                .. invoice.AdvanceDeductions.Select(entry => new InvoiceAdvanceDto(
                    entry.AdvanceInvoiceId.Value,
                    related.GetValueOrDefault(entry.AdvanceInvoiceId.Value),
                    entry.Amount,
                    entry.AmountForeign)),
            ],
            Locks = locks,
            Names = names with
            {
                SourceInvoiceNumber = invoice.SourceInvoiceId is { } sourceId ? related.GetValueOrDefault(sourceId) : null,
            },
            Warnings = warnings,
        };
    }

    /// <summary>Ein Vorschlag: nichts ist gespeichert (4.1; F-08, F-09).</summary>
    public async Task<InvoiceDto> FromProposalAsync(
        ComposedInvoice composed,
        IReadOnlyList<InvoiceTaskDto> tasks,
        IReadOnlyList<string> warnings,
        IReadOnlyList<string> hints,
        long? sourceInvoiceNumber,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(composed);

        var header = InvoiceMapping.ToHeaderInput(composed.Header);
        var names = await ReadNamesAsync(header, composed.Header.InvoiceDate, null, cancellationToken).ConfigureAwait(false);
        return new InvoiceDto
        {
            Id = null,
            Version = 0,
            IsProposal = true,
            Number = null,
            Status = InvoiceStatus.Draft,
            Header = header,
            InvoiceDate = composed.Header.InvoiceDate,
            Language = composed.Header.Language,
            ExchangeRate = composed.Header.ExchangeRate,
            IsForeignCurrency = composed.IsForeignCurrency,
            CanEditValueDate = await CanEditValueDateAsync(cancellationToken).ConfigureAwait(false),
            IsEditable = currentUser.HasPermission(InvoicePermissions.Edit),
            Lines = InvoiceMapping.ToLineDtos(composed),
            VatGroups = InvoiceMapping.ToVatGroupDtos(composed.Amounts.VatGroups, composed.VatCodes),
            Totals = InvoiceMapping.ToTotalsDto(composed.Amounts, composed.Header.AdvanceAmount, composed.Header.AdvanceAmountForeign),
            Tasks = tasks,
            Names = names with { SourceInvoiceNumber = sourceInvoiceNumber },
            Warnings = [.. composed.Warnings, .. warnings],
            Hints = hints,
        };
    }

    /// <summary>R-77: Das Valutadatum ist änderbar, wenn die Firma oder der Benutzer das Kennzeichen trägt.</summary>
    public Task<bool> CanEditValueDateAsync(CancellationToken cancellationToken) =>
        InvoiceValueDate.CanEditAsync(organisation, cancellationToken);

    private async Task<Dictionary<Guid, long?>> ReadInvoiceNumbersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, long?>();
        foreach (var chunk in InvoiceSupport.Chunks(ids))
        {
            foreach (var row in await readStore.ListByIdsAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[row.Id] = row.Number;
            }
        }

        return result;
    }

    private async Task<InvoiceNamesDto> ReadNamesAsync(
        InvoiceHeaderInput header,
        DateOnly date,
        InvoiceDebtorSnapshot? snapshot,
        CancellationToken cancellationToken)
    {
        var customer = header.CustomerId is { } customerId
            ? await customers.GetAsync(customerId, cancellationToken).ConfigureAwait(false)
            : null;

        var dossierIds = InvoiceSupport.Ids([header.DossierId, header.TargetDossierId]);
        var foundDossiers = dossierIds.Count > 0
            ? await dossiers.GetManyAsync(dossierIds, cancellationToken).ConfigureAwait(false)
            : [];
        var dossier = foundDossiers.FirstOrDefault(entry => entry.Id == header.DossierId);
        var target = foundDossiers.FirstOrDefault(entry => entry.Id == header.TargetDossierId);

        var departments = header.DepartmentId is null
            ? []
            : await organisation.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false);
        var department = departments.FirstOrDefault(entry => entry.Id == header.DepartmentId);
        var branch = department?.Branches.FirstOrDefault(entry => entry.Id == header.BranchId);

        var users = header.ResponsibleUserId is { } userId
            ? await organisation.GetUserContactsAsync([userId], cancellationToken).ConfigureAwait(false)
            : [];

        var baseCurrency = await finance.GetBaseCurrencyAsync(cancellationToken).ConfigureAwait(false);
        var currencyIso = snapshot?.CurrencyIsoCode ?? string.Empty;
        if (currencyIso.Length == 0 && header.CurrencyId is { } currencyId)
        {
            currencyIso = baseCurrency is not null && baseCurrency.Id == currencyId
                ? baseCurrency.IsoCode
                : (await finance.GetRateAsync(currencyId, date, cancellationToken).ConfigureAwait(false))?.IsoCode ?? string.Empty;
        }

        return new InvoiceNamesDto
        {
            CustomerNumber = customer?.Number ?? snapshot?.CustomerNumber,
            CustomerName = customer?.Name ?? snapshot?.CustomerName ?? string.Empty,
            IsInternalCustomer = customer?.IsInternal ?? false,
            DossierNumber = dossier?.Number ?? snapshot?.DossierNumber,
            DossierName = dossier?.Name2 ?? string.Empty,
            TargetDossierNumber = target?.Number ?? snapshot?.TargetDossierNumber,
            DepartmentName = department?.Name ?? string.Empty,
            BranchName = branch?.Name ?? string.Empty,
            ResponsibleUserName = users.FirstOrDefault()?.DisplayName ?? string.Empty,
            CurrencyIsoCode = currencyIso,
            BaseCurrencyIsoCode = baseCurrency?.IsoCode ?? string.Empty,
        };
    }

    /// <summary>
    /// Liste «Auftrag» (R-10): bei einem Entwurf die fakturierbaren Etappen des Dossiers samt den
    /// eigenen; bei einer abgeschlossenen Rechnung nur die Etappen ihrer Positionen.
    /// </summary>
    private async Task<IReadOnlyList<InvoiceTaskDto>> ReadTasksAsync(InvoiceDocument invoice, CancellationToken cancellationToken)
    {
        var lines = invoice.Lines.Where(line => line.OrderTaskId is not null).ToList();
        var fromLines = lines
            .GroupBy(line => line.OrderTaskId!.Value)
            .Select(group => new BillableTask(
                group.Key,
                group.First().OrderId ?? Guid.Empty,
                group.First().OrderNumber,
                group.First().DocumentNumber,
                group.Select(line => line.ServiceDate).FirstOrDefault(date => date is not null) ?? invoice.InvoiceDate,
                [.. group.Select(line => line.Kind).Distinct()],
                true))
            .ToList();

        if (!invoice.IsDraft)
        {
            return InvoiceMapping.ToTaskDtos(fromLines);
        }

        var billable = await orders.ListBillableTasksAsync(invoice.DossierId, null, invoice.Id.Value, cancellationToken).ConfigureAwait(false);
        var listed = billable.IsSuccess ? billable.Value : [];
        var listedIds = listed.Select(task => task.TaskId).ToHashSet();
        var selected = fromLines.Select(task => task.TaskId).ToHashSet();
        var dates = fromLines.ToDictionary(task => task.TaskId, task => task.DateFrom);
        return InvoiceMapping.ToTaskDtos([.. listed, .. fromLines.Where(task => !listedIds.Contains(task.TaskId))], dates, selected);
    }
}
