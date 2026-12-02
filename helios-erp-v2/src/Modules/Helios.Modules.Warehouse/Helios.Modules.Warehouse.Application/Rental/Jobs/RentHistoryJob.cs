using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Rental.Jobs;

/// <summary>
/// Handler von <see cref="RecordRentHistory"/> (Entwurf «Mietkonto» 4.10, R-50 bis R-54): ein Lauf je Mandant und
/// Tag mit dem Tagesbestand der offenen Mietartikel («Bestand») und den noch nicht gemeldeten Verkäufen und
/// automatischen Rücknahmen («Verkauf»). Alles oder nichts: Scheitert das Speichern, wird ein gescheiterter Lauf
/// protokolliert (R-53, Original: stilles Zurückrollen) und der Befehl scheitert.
/// </summary>
/// <remarks>
/// <para>
/// Besteht für den Tag schon ein abgeschlossener Lauf, geschieht nichts (R-50). Ein gescheiterter Lauf sperrt den
/// Tag nicht (Original: keine Sperre, F-12): Der nächste Versuch löscht ihn logisch (der eindeutige Index gilt nur
/// für nicht gelöschte Läufe) und läuft neu. Weil der Befehl nach einem gescheiterten Lauf scheitert, versucht es
/// der Hintergrunddienst im Zeitfenster nach seiner Wartezeit erneut; ein ausgefallener Tag wird danach nicht mehr
/// nachgeholt. Ohne Auftrag oder Artikelstamm beginnt kein Lauf: Der Befehl scheitert ebenso.
/// </para>
/// <para>
/// «Bestand» (R-51): nicht geschlossene Positionen, Art 3 ohne Lagermiete, Saldo &gt; 0, mit Auftragsposition, die
/// laut Auftrag besteht und nicht gelöscht ist, und mit Dossier. «Verkauf» (R-52): Journalzeilen «Verkauf» oder
/// «automatische Rücknahme», noch nicht erfasst, Position geschlossen und ausgeglichen; Menge der Journalzeile.
/// Ein Verkauf wird auch ohne Dossier erfasst und markiert (sonst stünde er jede Nacht wieder an). Preis des
/// Verkaufs ist wie im Original der Preis der Auftragsposition der Mietkonto-Position (<c>History:118</c>,
/// <c>:130</c>, ohne Prüfung der Löschung), auch beim «Offenen Saldo Verkauf», dessen Verkaufsposition einen
/// anderen Preis tragen kann; 0, wenn die Auftragsposition fehlt.
/// </para>
/// </remarks>
public sealed class RecordRentHistoryHandler(
    IRentIntegrationReadStore store,
    IRentAccountLineRepository lines,
    IRentHistoryRepository runs,
    IRentExportKeyCounter exportKeys,
    IRentOrderDirectory orders,
    IWarehouseNames names,
    IWarehouseItemCatalog items,
    IRentJobCheckpoint checkpoint,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<RecordRentHistoryHandler> logger)
    : ICommandHandler<RecordRentHistory, RentJobResultDto>
{
    /// <summary>Höchstzahl der Einträge je Art und Lauf (heute rund 75'000 Positionen insgesamt).</summary>
    public const int MaxEntries = 100_000;

    /// <summary>Vorsatz des Texts eines Eintrags «Verkauf».</summary>
    public const string SaleTextPrefix = "Verkauf ";

    public async Task<Result<RentJobResultDto>> Handle(RecordRentHistory command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var allowed = RentalJobPermissions.Check(currentUser);
        if (allowed.IsFailed)
        {
            return Result.Fail<RentJobResultDto>(allowed.Errors);
        }

        if (command.RunDate == default)
        {
            return Result.Fail<RentJobResultDto>(new ValidationError(nameof(RecordRentHistory.RunDate), "Der Lauftag ist ein Pflichtfeld."));
        }

        if (!orders.IsAvailable)
        {
            return Result.Fail<RentJobResultDto>(IntegrationErrors.Unavailable(RentIntegrationSupport.OrderDirectoryPort));
        }

        if (!items.IsAvailable)
        {
            return Result.Fail<RentJobResultDto>(IntegrationErrors.Unavailable(RentIntegrationSupport.ItemCatalogPort));
        }

        var existing = await runs.FindByDateAsync(command.RunDate, cancellationToken).ConfigureAwait(false);
        if (existing is { Failed: false })
        {
            logger.LogInformation("Mietverlauf {RunDate}: Der Lauf des Tages besteht schon.", command.RunDate);
            return Result.Ok(new RentJobResultDto(0, 0, 0));
        }

        if (existing is not null)
        {
            // Ein eigener Zwischenstand: Der neue Lauf desselben Tages darf erst nach dem Löschen eingefügt werden.
            runs.Remove(existing);
            var removed = await checkpoint.CommitAsync(cancellationToken).ConfigureAwait(false);
            if (removed.IsFailed)
            {
                logger.LogError("Mietverlauf {RunDate}: Der gescheiterte Lauf liess sich nicht löschen.", command.RunDate);
                return Result.Fail<RentJobResultDto>(removed.Errors);
            }

            logger.LogInformation("Mietverlauf {RunDate}: Der gescheiterte Lauf wird wiederholt.", command.RunDate);
        }

        var balances = await store.ListHistoryBalanceLinesAsync(MaxEntries, cancellationToken).ConfigureAwait(false);
        var sales = await store.ListHistorySalesAsync(MaxEntries, cancellationToken).ConfigureAwait(false);
        var facts = await FactsAsync(balances, sales, cancellationToken).ConfigureAwait(false);

        var drafts = new List<HistoryDraft>();
        foreach (var row in balances)
        {
            if (BalanceDraft(row, facts) is { } draft)
            {
                drafts.Add(draft);
            }
        }

        foreach (var sale in sales)
        {
            drafts.Add(SaleDraft(sale, facts));
        }

        var processed = balances.Count + sales.Count;
        var run = RentHistoryRun.Start(command.RunDate, clock.UtcNow);
        try
        {
            var firstKey = drafts.Count == 0 ? 0L : await exportKeys.ReserveAsync(drafts.Count, cancellationToken).ConfigureAwait(false);
            for (var index = 0; index < drafts.Count; index++)
            {
                run.Add(drafts[index].Build(firstKey + index));
            }

            await MarkSalesAsync(sales, run.Id, cancellationToken).ConfigureAwait(false);
            run.Complete(clock.UtcNow);
            await runs.AddAsync(run, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DomainException or InvalidOperationException or System.Data.Common.DbException)
        {
            // R-53: auch ein technischer Fehler (Reservierung der Schlüssel, Datenbank) gilt als gescheiterter Lauf.
            logger.LogError("Mietverlauf {RunDate}: Der Lauf ist gescheitert ({ErrorType}).", command.RunDate, exception.GetType().Name);
            IError error = exception is DomainException domain
                ? BusinessRuleError.FromException(domain)
                : RentalErrors.Rule("rent.history.technical", "Der Mietverlauf ist an einem technischen Fehler gescheitert; er wird wiederholt.");
            return await RecordFailedRunAsync(command.RunDate, processed, [error], cancellationToken).ConfigureAwait(false);
        }

        var saved = await checkpoint.CommitAsync(cancellationToken).ConfigureAwait(false);
        if (saved.IsFailed)
        {
            logger.LogError("Mietverlauf {RunDate}: Der Lauf liess sich nicht speichern.", command.RunDate);
            return await RecordFailedRunAsync(command.RunDate, processed, saved.Errors, cancellationToken).ConfigureAwait(false);
        }

        logger.LogInformation(
            "Mietverlauf {RunDate}: {Processed} geprüft, {Written} Einträge geschrieben ({Sales} Verkäufe).",
            command.RunDate,
            processed,
            drafts.Count,
            sales.Count);
        return Result.Ok(new RentJobResultDto(processed, drafts.Count, processed - drafts.Count));
    }

    /// <summary>
    /// R-53: protokolliert einen gescheiterten Lauf und scheitert mit dem Fehler des Laufs, damit der
    /// Hintergrunddienst es erneut versucht (der nächste Versuch löscht diesen Lauf); scheitert schon das
    /// Protokollieren, scheitert der Befehl mit diesem Fehler.
    /// </summary>
    private async Task<Result<RentJobResultDto>> RecordFailedRunAsync(
        DateOnly runDate,
        int processed,
        IEnumerable<IError> errors,
        CancellationToken cancellationToken)
    {
        checkpoint.Discard();
        var failedRun = RentHistoryRun.Start(runDate, clock.UtcNow);
        failedRun.Fail(clock.UtcNow);
        await runs.AddAsync(failedRun, cancellationToken).ConfigureAwait(false);
        var saved = await checkpoint.CommitAsync(cancellationToken).ConfigureAwait(false);
        if (saved.IsFailed)
        {
            logger.LogError("Mietverlauf {RunDate}: Auch der gescheiterte Lauf liess sich nicht protokollieren.", runDate);
            return Result.Fail<RentJobResultDto>(saved.Errors);
        }

        logger.LogWarning("Mietverlauf {RunDate}: gescheiterter Lauf protokolliert ({Processed} geprüft); er wird wiederholt.", runDate, processed);
        return Result.Fail<RentJobResultDto>(errors);
    }

    private async Task MarkSalesAsync(IReadOnlyList<RentHistorySaleRow> sales, RentHistoryRunId runId, CancellationToken cancellationToken)
    {
        var byLine = sales.GroupBy(sale => sale.Line.LineId).ToDictionary(group => group.Key, group => group.ToList());
        foreach (var chunk in RentIntegrationSupport.Chunks(byLine.Keys))
        {
            var loaded = await lines.ListWithEntriesAsync(chunk.Select(RentAccountLineId.From).ToList(), cancellationToken).ConfigureAwait(false);
            foreach (var line in loaded)
            {
                foreach (var sale in byLine[line.Id.Value])
                {
                    line.MarkRecordedInHistory(RentJournalEntryId.From(sale.EntryId), runId);
                }
            }
        }
    }

    private static HistoryDraft? BalanceDraft(RentHistoryLineRow row, HistoryFacts facts)
    {
        var balance = row.Quantity - row.ReturnedQuantity;
        if (balance <= 0m
            || row.PositionId is not { } positionId
            || !facts.Positions.TryGetValue(positionId, out var position)
            || position.IsDeleted
            || !facts.Tasks.TryGetValue(row.TaskId, out var task)
            || RentalValues.OptionalId(task.DossierId) is not { } dossierId)
        {
            return null;
        }

        return new HistoryDraft(
            RentHistoryEntryKind.Balance,
            row,
            null,
            facts.ItemName(row.ItemId),
            row.Quantity,
            row.ReturnedQuantity,
            balance,
            position.UnitPrice,
            task.TaskDateFrom,
            task,
            dossierId,
            facts.DossierNumber(dossierId, row.DossierNumber));
    }

    private static HistoryDraft SaleDraft(RentHistorySaleRow sale, HistoryFacts facts)
    {
        var row = sale.Line;
        // Wie im Original (History:118, :130): die Auftragsposition der Mietkonto-Position, nicht die Verkaufsposition.
        var unitPrice = row.PositionId is { } id && facts.Positions.TryGetValue(id, out var position) ? position.UnitPrice : 0m;
        facts.Tasks.TryGetValue(row.TaskId, out var task);
        var dossierId = RentalValues.OptionalId(task?.DossierId);
        return new HistoryDraft(
            RentHistoryEntryKind.Sale,
            row,
            RentJournalEntryId.From(sale.EntryId),
            SaleTextPrefix + facts.ItemName(row.ItemId),
            sale.Quantity,
            row.ReturnedQuantity,
            row.Quantity - row.ReturnedQuantity,
            unitPrice,
            task?.TaskDateFrom ?? sale.ValueDate,
            task,
            dossierId,
            dossierId is { } known ? facts.DossierNumber(known, row.DossierNumber) : null);
    }

    private async Task<HistoryFacts> FactsAsync(
        IReadOnlyList<RentHistoryLineRow> balances,
        IReadOnlyList<RentHistorySaleRow> sales,
        CancellationToken cancellationToken)
    {
        var facts = new HistoryFacts();
        var allLines = balances.Concat(sales.Select(sale => sale.Line)).ToList();

        foreach (var chunk in RentIntegrationSupport.Chunks(allLines.Select(row => row.TaskId)))
        {
            foreach (var task in await orders.GetTaskReferencesAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                facts.Tasks[task.TaskId] = task;
            }
        }

        var positionIds = allLines.Select(row => row.PositionId ?? Guid.Empty);
        foreach (var chunk in RentIntegrationSupport.Chunks(positionIds))
        {
            foreach (var position in await orders.GetPositionsAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                facts.Positions[position.PositionId] = position;
            }
        }

        foreach (var chunk in RentIntegrationSupport.Chunks(allLines.Select(row => row.ItemId)))
        {
            foreach (var item in await items.GetManyAsync(chunk, RentIntegrationSupport.Language, cancellationToken).ConfigureAwait(false))
            {
                facts.ItemNames[item.Id] = item.Name;
            }
        }

        if (names.IsAvailable)
        {
            facts.DossierNumbers = [];
            foreach (var chunk in RentIntegrationSupport.Chunks(facts.Tasks.Values.Select(task => task.DossierId ?? Guid.Empty)))
            {
                foreach (var dossier in await names.GetDossiersAsync(chunk, cancellationToken).ConfigureAwait(false))
                {
                    facts.DossierNumbers[dossier.Id] = dossier.Number;
                }
            }
        }

        return facts;
    }

    private sealed class HistoryFacts
    {
        public Dictionary<Guid, RentTaskReference> Tasks { get; } = [];

        public Dictionary<Guid, RentPositionReference> Positions { get; } = [];

        public Dictionary<Guid, string> ItemNames { get; } = [];

        /// <summary>Dossiernummern laut Dossier; <c>null</c>, wenn die Namen nicht angeschlossen sind.</summary>
        public Dictionary<Guid, long?>? DossierNumbers { get; set; }

        public string ItemName(Guid itemId) => ItemNames.TryGetValue(itemId, out var name) ? name : string.Empty;

        /// <summary>Nummer laut Dossier; ohne Namen die Anzeigekopie der Position.</summary>
        public long? DossierNumber(Guid dossierId, long? copy) =>
            DossierNumbers is null ? copy : DossierNumbers.TryGetValue(dossierId, out var number) ? number : copy;
    }

    private sealed record HistoryDraft(
        RentHistoryEntryKind Kind,
        RentHistoryLineRow Line,
        RentJournalEntryId? JournalEntryId,
        string Text,
        decimal Quantity,
        decimal ReturnedQuantity,
        decimal Balance,
        decimal UnitPrice,
        DateOnly TaskDateFrom,
        RentTaskReference? Task,
        Guid? DossierId,
        long? DossierNumber)
    {
        public RentHistoryEntryData Build(long exportKey) =>
            new(
                exportKey,
                Kind,
                RentAccountLineId.From(Line.LineId),
                JournalEntryId,
                Line.OrderId,
                Task?.OrderNumber ?? Line.OrderNumber,
                DossierId,
                DossierNumber,
                Line.CustomerId,
                Line.ItemId,
                Text,
                Quantity,
                ReturnedQuantity,
                Balance,
                UnitPrice,
                TaskDateFrom,
                Task?.ResponsibleUserId,
                RentalValues.OptionalId(Task?.DepartmentId) ?? Line.DepartmentId,
                Task is null ? Line.BranchId : Task.BranchId);
    }
}
