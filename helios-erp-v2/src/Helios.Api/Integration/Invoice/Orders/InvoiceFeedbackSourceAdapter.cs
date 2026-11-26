using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Order.Application.Integration.Invoicing;
using MediatR;

namespace Helios.Api.Integration.Invoice.Orders;

/// <summary>
/// Adapter des Ports <see cref="IInvoiceFeedbackSource"/> (P-R9, Rechnung → Rückmeldung im Modul
/// Auftrag; Entwurf Rechnung R-20, Auftrag «Welle 7»): liest die rückgemeldeten Stunden je Etappe und
/// Funktion (<see cref="ListReportedHours"/>) und den Artikel jeder Funktion
/// (<see cref="ListServiceItemsByFunctions"/>) und verbindet beide über die Id der Funktion. Er setzt
/// und löst das Kennzeichen «verrechnet» der Ist-Zeilen je Etappe und Funktion
/// (<see cref="MarkReportedHoursInvoiced"/>, <see cref="ResetReportedHoursInvoiced"/>). Eine Fachregel
/// enthält er nicht: Menge und Stunden je Einheit rechnet der Auftrag, den Artikel einer Funktion
/// wählt das Modul Artikel, was verrechnet wird, entscheidet die Rechnung.
/// </summary>
/// <remarks>
/// <para>
/// Je Lesen zwei Abfragen für alle Etappen; über 200 Ids werden aufgeteilt (Vertrag K-6). Ist-Zeilen
/// ohne Funktion und Funktionen ohne Artikel ergeben keine Zeile: Für sie gilt in der Rechnung der
/// Rückfall auf die Auftragspositionen (R-20, Stufe 5). Zuschläge nach Lohnart gibt es nicht mehr
/// (Reg. C-061); der Adapter liefert nur Dienstleistungen.
/// </para>
/// <para>
/// Die Abfrage der Zeilen kennt kein <c>Result</c>: Ein Fehler ist unerwartet und bricht mit einer
/// Ausnahme ab. Die Schreibaufrufe reichen Fehler durch; ein Versionskonflikt wird zum Fehler
/// (<see cref="InvoiceOrderCommands"/>).
/// </para>
/// </remarks>
internal sealed class InvoiceFeedbackSourceAdapter(ISender sender) : IInvoiceFeedbackSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<FeedbackLine>> GetServiceLinesAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken)
    {
        var (hours, itemByFunction) = await ReadAsync(taskIds, forInvoiceId, cancellationToken);
        return hours
            .Where(row => row.FunctionId is { } functionId && itemByFunction.ContainsKey(functionId))
            .Select(row => new FeedbackLine(row.TaskId, itemByFunction[row.FunctionId!.Value], row.HoursPerUnit, row.Quantity, FeedbackLineKind.Service))
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FeedbackFunctionItem>> ListFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId, CancellationToken cancellationToken)
    {
        var (hours, itemByFunction) = await ReadAsync(taskIds, forInvoiceId, cancellationToken);
        return hours
            .Where(row => row.FunctionId is { } functionId && itemByFunction.ContainsKey(functionId))
            .Select(row => new FeedbackFunctionItem(row.TaskId, row.FunctionId!.Value, itemByFunction[row.FunctionId!.Value]))
            .Distinct()
            .ToList();
    }

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<FeedbackFunction>>> ListInvoicedFunctionsAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        InvoicedFunctionsAsync(new ListInvoicedReportedFunctions(invoiceId), cancellationToken);

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<FeedbackFunction>>> ListInvoicedFunctionsAsync(Guid invoiceId, DateTimeOffset modifiedBefore, CancellationToken cancellationToken) =>
        InvoicedFunctionsAsync(new ListInvoicedReportedFunctions(invoiceId) { ModifiedBefore = modifiedBefore }, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FeedbackFunctionItem>> ListTakenFunctionItemsAsync(IReadOnlyCollection<Guid> taskIds, Guid? exceptInvoiceId, CancellationToken cancellationToken)
    {
        var invoiceId = exceptInvoiceId is { } given && given != Guid.Empty ? given : (Guid?)null;
        var taken = new List<ReportedFunctionRef>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(taskIds))
        {
            var functions = await sender.Send(new ListTakenReportedFunctions(chunk, invoiceId), cancellationToken);
            if (functions.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListTakenReportedFunctions), functions);
            }

            taken.AddRange(functions.Value);
        }

        var itemByFunction = await ItemsAsync([.. taken.Where(entry => entry.FunctionId is not null).Select(entry => entry.FunctionId!.Value)], cancellationToken);
        return taken
            .Where(entry => entry.FunctionId is { } functionId && itemByFunction.ContainsKey(functionId))
            .Select(entry => new FeedbackFunctionItem(entry.TaskId, entry.FunctionId!.Value, itemByFunction[entry.FunctionId!.Value]))
            .Distinct()
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>?> ListDraftInvoiceReferencesAsync(DateTimeOffset modifiedBefore, CancellationToken cancellationToken)
    {
        var references = await sender.Send(new ListDraftReportedHoursInvoiceReferences { ModifiedBefore = modifiedBefore }, cancellationToken);
        if (references.IsFailed)
        {
            throw InvoiceIntegrationFailure.Of(nameof(ListDraftReportedHoursInvoiceReferences), references);
        }

        return references.Value;
    }

    /// <inheritdoc />
    public async Task<Result> MarkInvoicedAsync(Guid invoiceId, IReadOnlyCollection<FeedbackFunction> functions, int status, CancellationToken cancellationToken)
    {
        foreach (var chunk in Chunks(functions))
        {
            var command = new MarkReportedHoursInvoiced([.. chunk.Select(entry => entry.TaskId).Distinct()], invoiceId, status) { Functions = chunk };
            var result = await InvoiceOrderCommands.SendAsync(sender, command, nameof(MarkReportedHoursInvoiced), cancellationToken);
            if (result.IsFailed)
            {
                return result;
            }
        }

        return Result.Ok();
    }

    /// <inheritdoc />
    public async Task<Result> ReleaseAsync(Guid invoiceId, IReadOnlyCollection<FeedbackFunction>? functions, CancellationToken cancellationToken)
    {
        if (functions is null)
        {
            return await InvoiceOrderCommands.SendAsync(sender, new ResetReportedHoursInvoiced(invoiceId), nameof(ResetReportedHoursInvoiced), cancellationToken);
        }

        foreach (var chunk in Chunks(functions))
        {
            var command = new ResetReportedHoursInvoiced(invoiceId) { Functions = chunk };
            var result = await InvoiceOrderCommands.SendAsync(sender, command, nameof(ResetReportedHoursInvoiced), cancellationToken);
            if (result.IsFailed)
            {
                return result;
            }
        }

        return Result.Ok();
    }

    /// <summary>
    /// Die Ist-Zeilen (frei oder an <paramref name="forInvoiceId"/>) je Etappe, Funktion und Art und der
    /// Artikel jeder Funktion: zwei Abfragen für alle Etappen, über 200 Ids aufgeteilt.
    /// </summary>
    private async Task<(List<ReportedHoursDto> Hours, Dictionary<Guid, Guid> ItemByFunction)> ReadAsync(
        IReadOnlyCollection<Guid> taskIds,
        Guid? forInvoiceId,
        CancellationToken cancellationToken)
    {
        var invoiceId = forInvoiceId is { } given && given != Guid.Empty ? given : (Guid?)null;
        var hours = new List<ReportedHoursDto>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(taskIds))
        {
            var reported = await sender.Send(new ListReportedHours(chunk, invoiceId), cancellationToken);
            if (reported.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListReportedHours), reported);
            }

            hours.AddRange(reported.Value);
        }

        var functionIds = hours.Where(row => row.FunctionId is not null).Select(row => row.FunctionId!.Value).ToList();
        return (hours, await ItemsAsync(functionIds, cancellationToken));
    }

    /// <summary>Der Artikel jeder Funktion; über 200 Ids aufgeteilt. Funktionen ohne Artikel fehlen.</summary>
    private async Task<Dictionary<Guid, Guid>> ItemsAsync(IReadOnlyCollection<Guid> functionIds, CancellationToken cancellationToken)
    {
        var itemByFunction = new Dictionary<Guid, Guid>();
        foreach (var chunk in InvoiceIntegrationIds.Chunks(functionIds))
        {
            var items = await sender.Send(new ListServiceItemsByFunctions(chunk), cancellationToken);
            if (items.IsFailed)
            {
                throw InvoiceIntegrationFailure.Of(nameof(ListServiceItemsByFunctions), items);
            }

            foreach (var item in items.Value)
            {
                itemByFunction.TryAdd(item.FunctionId, item.ItemId);
            }
        }

        return itemByFunction;
    }

    private async Task<Result<IReadOnlyList<FeedbackFunction>>> InvoicedFunctionsAsync(ListInvoicedReportedFunctions query, CancellationToken cancellationToken)
    {
        var functions = await sender.Send(query, cancellationToken);
        return functions.IsFailed
            ? Result.Fail<IReadOnlyList<FeedbackFunction>>(functions.Errors)
            : Result.Ok<IReadOnlyList<FeedbackFunction>>([.. functions.Value.Select(entry => new FeedbackFunction(entry.TaskId, entry.FunctionId))]);
    }

    /// <summary>Jede Funktion mit Etappe einmal, in Paketen zu höchstens 200 (Vertrag K-6).</summary>
    private static IEnumerable<ReportedFunctionRef[]> Chunks(IReadOnlyCollection<FeedbackFunction> functions)
    {
        ArgumentNullException.ThrowIfNull(functions);
        return functions
            .Where(entry => entry is not null && entry.TaskId != Guid.Empty)
            .Select(entry => new ReportedFunctionRef(entry.TaskId, entry.FunctionId))
            .Distinct()
            .Chunk(InvoiceIntegrationIds.MaxIds);
    }
}
