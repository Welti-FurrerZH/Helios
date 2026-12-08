using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Rental.Integration;

/// <summary>
/// Regeln, mit denen <see cref="RentLedger"/> eine Lagerbewegung ablehnt (<see cref="RentLedgerOutcome.Rule"/>); eine
/// Ablehnung bricht die ganze Lagerbuchung ab (Gesamtplan G-W02). Das Original bucht ohne diese Prüfungen
/// (<c>Removal:110-114</c>, <c>:148-247</c>: Kunde, Auftrag und Etappe aus der Auftragsposition, sonst 0; ein
/// gelöschter Artikel gilt als kein Mietartikel); Abweichung im Register. Nicht abgelehnt werden der Rest einer
/// Rücknahme (R-03) und eine Lieferung auf eine geschlossene Position (R-05, neue Position).
/// </summary>
public static class RentLedgerRules
{
    /// <summary>Eine Bewegung ohne Id der Lagerbewegung: Die Wiederholung (ME R-04) liesse sich nicht erkennen.</summary>
    public const string MovementMissing = "warehouse.rent.ledger.movement_missing";

    /// <summary>Eine Lieferung ohne Etappe (ME R-02: die Position hängt an der Etappe).</summary>
    public const string TaskMissing = "warehouse.rent.ledger.task_missing";

    /// <summary>Die Etappe ist dem Auftrag unbekannt oder gehört zu einem anderen Auftrag.</summary>
    public const string TaskUnknown = "warehouse.rent.ledger.task_unknown";

    /// <summary>Der Auftrag hat keinen Kunden: Es gibt kein Konto, auf das geliefert werden kann.</summary>
    public const string CustomerMissing = "warehouse.rent.ledger.customer_missing";

    /// <summary>Der Artikel ist dem Artikelstamm unbekannt (gelöscht): R-01 lässt sich nicht entscheiden.</summary>
    public const string ItemUnknown = "warehouse.rent.ledger.item_unknown";
}

/// <summary>
/// Umsetzung des modulinternen Vertrags <see cref="IRentLedger"/> (Gesamtplan 3.3, Entwurf «Mietkonto» 4.1):
/// Lieferung und Rücknahme aus dem Lager in derselben Speicherung wie die Lagerbuchung. Ändert nur verfolgte
/// <see cref="RentAccount"/> und <see cref="RentAccountLine"/> und speichert nie selbst.
/// </summary>
/// <remarks>
/// <para>
/// Lieferung (R-01, R-02): ins Mietkonto gehört sie, wenn der Artikel eine Artikelgruppe der Art 3 oder 9 ohne
/// Lagermiete hat und eine Auftragsposition angegeben ist; sonst ist sie nicht Sache des Mietkontos
/// (<c>Applied = false</c> ohne Regel). Ziel ist die jüngste nicht geschlossene Position zu Konto, Artikel und
/// Etappe; fehlt sie, entsteht eine neue. Berichtigung R-05: Ist die Position zu Konto, Artikel und Etappe
/// geschlossen, entsteht eine neue Position. Das Original erhöht die geschlossene Position (die Menge
/// erscheint dann in keiner Mietperiode), der Entwurf lehnte ab (dann könnte das Lager einen in der Nacht
/// automatisch geschlossenen Artikel am nächsten Tag nicht mehr liefern).
/// </para>
/// <para>
/// Rücknahme (R-03): verteilt die Menge auf die nicht geschlossenen Positionen des Auftrags und Artikels mit
/// Saldo &gt; 0 in Konten der Art «Miete», älteste zuerst. Ein Rest, der auf keine Position passt, wird wie
/// im Original übergangen (<c>Store:332-527</c>) statt abgelehnt: Sonst liesse sich ein in der Nacht
/// automatisch zurückgenommener Artikel nie mehr ins Lager zurückbuchen (R-47, LE R-L20).
/// </para>
/// <para>
/// Wiederholung (R-04): Steht eine Lagerbewegung schon auf einer Position (irgendeiner, auch geschlossener),
/// ändert sie nichts und meldet diese Positionen (<c>Applied = false</c>, ohne Regel). Geprüft wird über die Id
/// der Lagerbewegung, nicht je Zielposition: Nach dem nächtlichen Schliessen fände die Wiederholung sonst eine
/// neue Zielposition und buchte doppelt.
/// </para>
/// <para>
/// <see cref="Result"/> scheitert nur, wenn der Auftrag (Lieferungen und Rücknahmen) oder der Artikelstamm
/// (Lieferungen) nicht erreichbar ist. Eine Bewegung ohne Id wird abgelehnt (<see cref="RentLedgerRules.MovementMissing"/>).
/// </para>
/// <para>
/// Der Dienst ist je Anfrage (Scope). Mehrere Aufrufe vor einer Speicherung treffen dieselben Positionen: Er merkt
/// sich Positionen und gebuchte Bewegungen über die Aufrufe hinweg; Konten liest jeder Aufruf über das Repository,
/// das auch noch nicht gespeicherte findet. Vor jedem Aufruf prüft er, ob die gemerkten Positionen noch verfolgt
/// werden; hat der Aufrufer dazwischen gespeichert und die verfolgten Objekte gelöst oder eine gescheiterte
/// Speicherung verworfen, vergisst er alles und liest neu. Eine Bewegung, deren Speicherung verworfen wurde, gilt
/// so nicht als gebucht, und keine Buchung trifft eine gelöste Position.
/// </para>
/// <para>
/// Hinweis «fakturiert bis» (Nachzug zu Lager-Welle W3): Liegt die Valuta einer gebuchten Bewegung vor
/// «fakturiert bis» (R-31) einer Position, die sie bucht, nennt das Ergebnis dieses Datum
/// (<see cref="RentLedgerOutcome.BilledThrough"/>). Gebucht wird trotzdem (Vorausfakturierung, C-093). Die
/// Rechnungen (auch Entwürfe) kommen über <see cref="IRentInvoicedPeriods"/>, wenn der Port eingetragen ist; lässt er
/// sich nicht lesen, gelten nur die Angaben der Position, die Buchung scheitert daran nie.
/// </para>
/// </remarks>
public sealed class RentLedger(
    IRentIntegrationReadStore store,
    IRentAccountRepository accounts,
    IRentAccountLineRepository lines,
    IRentOrderDirectory orders,
    IWarehouseItemCatalog items,
    IWarehouseNames names,
    IDateTimeProvider clock,
    IRentInvoicedPeriods? invoicedPeriods = null)
    : IRentLedger
{
    private readonly Dictionary<(RentAccountId Account, Guid Item, Guid Task), RentAccountLine> _deliveryTargets = [];
    private readonly Dictionary<RentAccountLineId, RentAccountLine> _knownLines = [];
    private readonly Dictionary<Guid, List<Guid>> _recordedMovements = [];

    /// <inheritdoc />
    public Task<IReadOnlyList<OpenRentQuantity>> ListOpenAsync(Guid orderId, CancellationToken cancellationToken) =>
        orderId == Guid.Empty
            ? Task.FromResult<IReadOnlyList<OpenRentQuantity>>([])
            : store.ListOpenRentQuantitiesAsync(orderId, cancellationToken);

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<RentLedgerOutcome>>> RecordAsync(
        IReadOnlyList<RentLedgerMovement> movements,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(movements);
        if (movements.Count == 0)
        {
            return Result.Ok<IReadOnlyList<RentLedgerOutcome>>([]);
        }

        if (!orders.IsAvailable)
        {
            return Result.Fail<IReadOnlyList<RentLedgerOutcome>>(IntegrationErrors.Unavailable(RentIntegrationSupport.OrderDirectoryPort));
        }

        var deliveries = movements.Where(movement => movement is { IsReturn: false }).ToList();
        if (deliveries.Count > 0 && !items.IsAvailable)
        {
            return Result.Fail<IReadOnlyList<RentLedgerOutcome>>(IntegrationErrors.Unavailable(RentIntegrationSupport.ItemCatalogPort));
        }

        await ForgetDetachedAsync(cancellationToken).ConfigureAwait(false);
        await LoadRecordedMovementsAsync(movements, cancellationToken).ConfigureAwait(false);
        var context = await DeliveryContextAsync(deliveries, cancellationToken).ConfigureAwait(false);

        var outcomes = new List<RentLedgerOutcome>(movements.Count);
        foreach (var movement in movements)
        {
            ArgumentNullException.ThrowIfNull(movement);
            outcomes.Add(await RecordOneAsync(movement, context, cancellationToken).ConfigureAwait(false));
        }

        return Result.Ok(await WithBilledThroughAsync(movements, outcomes, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// Belegt <see cref="RentLedgerOutcome.BilledThrough"/>: je gebuchter Bewegung das späteste «fakturiert bis»
    /// (R-31) ihrer Positionen, sofern die Valuta davor liegt.
    /// </summary>
    private async Task<IReadOnlyList<RentLedgerOutcome>> WithBilledThroughAsync(
        IReadOnlyList<RentLedgerMovement> movements,
        List<RentLedgerOutcome> outcomes,
        CancellationToken cancellationToken)
    {
        var lineIds = outcomes
            .Where(outcome => outcome.Applied)
            .SelectMany(outcome => outcome.RentAccountLineIds)
            .Distinct()
            .ToList();
        if (lineIds.Count == 0)
        {
            return outcomes;
        }

        var fromInvoices = await InvoicedThroughAsync(lineIds, cancellationToken).ConfigureAwait(false);
        var valueDates = movements
            .GroupBy(movement => movement.MovementId)
            .ToDictionary(group => group.Key, group => ValueDate(group.First()));
        var result = new List<RentLedgerOutcome>(outcomes.Count);
        foreach (var outcome in outcomes)
        {
            DateOnly? latest = null;
            if (outcome.Applied && valueDates.TryGetValue(outcome.MovementId, out var valueDate))
            {
                foreach (var lineId in outcome.RentAccountLineIds)
                {
                    if (!_knownLines.TryGetValue(RentAccountLineId.From(lineId), out var line))
                    {
                        continue;
                    }

                    DateOnly? invoiced = fromInvoices.TryGetValue(lineId, out var through) ? through : null;
                    if (line.BilledThrough(invoiced) is { } billed && valueDate < billed && (latest is null || billed > latest))
                    {
                        latest = billed;
                    }
                }
            }

            result.Add(latest is null ? outcome : outcome with { BilledThrough = latest });
        }

        return result;
    }

    /// <summary>
    /// Spätestes «bis» der Rechnungen je Position (auch Entwürfe); leer ohne Port. Ein Fehler beim Lesen lässt nur
    /// den Anteil der Rechnungen am Hinweis weg (der Adapter meldet ihn als <see cref="InvalidOperationException"/>).
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, DateOnly>> InvoicedThroughAsync(IReadOnlyList<Guid> lineIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, DateOnly>();
        if (invoicedPeriods is not { IsAvailable: true })
        {
            return result;
        }

        try
        {
            foreach (var chunk in lineIds.Chunk(RentIntegrationSupport.MaxIds))
            {
                foreach (var billing in await invoicedPeriods.GetAsync(chunk, cancellationToken).ConfigureAwait(false))
                {
                    if (!result.TryGetValue(billing.RentAccountLineId, out var known) || billing.BilledThrough > known)
                    {
                        result[billing.RentAccountLineId] = billing.BilledThrough;
                    }
                }
            }
        }
        catch (InvalidOperationException)
        {
            // Der Hinweis fällt dann auf die Angaben der Position zurück.
        }

        return result;
    }

    private async Task<RentLedgerOutcome> RecordOneAsync(RentLedgerMovement movement, DeliveryContext context, CancellationToken cancellationToken)
    {
        if (movement.MovementId == Guid.Empty)
        {
            // Ohne Id fielen zwei Bewegungen auf dieselbe Journalzeile (RentDeterministicIds.MovementEntry).
            return Rejected(movement, RentLedgerRules.MovementMissing);
        }

        if (_recordedMovements.TryGetValue(movement.MovementId, out var recorded))
        {
            return new RentLedgerOutcome(movement.MovementId, false, recorded.ToList(), null);
        }

        if (!IsValidQuantity(movement.Quantity))
        {
            return Rejected(movement, RentalRules.QuantityInvalid);
        }

        try
        {
            var outcome = movement.IsReturn
                ? await ReturnAsync(movement, cancellationToken).ConfigureAwait(false)
                : await DeliverAsync(movement, context, cancellationToken).ConfigureAwait(false);
            if (outcome.Applied)
            {
                _recordedMovements[movement.MovementId] = outcome.RentAccountLineIds.ToList();
            }

            return outcome;
        }
        catch (BusinessRuleViolationException exception)
        {
            return Rejected(movement, exception.Rule);
        }
    }

    private async Task<RentLedgerOutcome> DeliverAsync(RentLedgerMovement movement, DeliveryContext context, CancellationToken cancellationToken)
    {
        if (!context.Items.TryGetValue(movement.ItemId, out var item))
        {
            return Rejected(movement, RentLedgerRules.ItemUnknown);
        }

        if (!RentLineRules.BelongsToRentAccount(item.GroupTypeNumber, item.IsWarehouseRent, RentalValues.OptionalId(movement.PositionId)))
        {
            return NotForRentAccount(movement);
        }

        if (RentalValues.OptionalId(movement.TaskId) is not { } taskId)
        {
            return Rejected(movement, RentLedgerRules.TaskMissing);
        }

        if (!context.Tasks.TryGetValue(taskId, out var task) || task.IsTaskDeleted)
        {
            return Rejected(movement, RentLedgerRules.TaskUnknown);
        }

        if (task.OrderId != movement.OrderId)
        {
            return Rejected(movement, RentalRules.ReferenceMismatch);
        }

        if (RentalValues.OptionalId(task.CustomerId) is not { } customerId)
        {
            return Rejected(movement, RentLedgerRules.CustomerMissing);
        }

        var now = clock.UtcNow;
        var account = await AccountAsync(customerId, task.DepartmentId, context, cancellationToken).ConfigureAwait(false);
        var key = (account.Id, movement.ItemId, taskId);
        if (!_deliveryTargets.TryGetValue(key, out var line) || line.IsClosed)
        {
            line = await OpenDeliveryLineAsync(account.Id, movement.ItemId, taskId, context, cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                var reference = new RentLineReference(
                    task.OrderId,
                    task.TaskId,
                    movement.PositionId,
                    task.OrderNumber,
                    task.OrderDate,
                    task.TaskNumber,
                    RentalValues.OptionalId(task.DossierId),
                    task.DossierId is { } dossierId && context.DossierNumbers.TryGetValue(dossierId, out var number) ? number : null,
                    task.DepartmentId,
                    task.BranchId,
                    task.SchedulingDepartmentId,
                    task.IsOrderDeleted);
                line = RentAccountLine.Create(
                    account.Id,
                    reference,
                    new RentItemSnapshot(item.Id, item.GroupTypeNumber, item.IsWarehouseRent, item.HasSerialNumbers),
                    now);
                await lines.AddAsync(line, cancellationToken).ConfigureAwait(false);
            }

            _deliveryTargets[key] = line;
            _knownLines[line.Id] = line;
        }

        line.Deliver(
            RentDeterministicIds.MovementEntry(movement.MovementId, line.Id),
            movement.Quantity,
            ValueDate(movement),
            RentLineRules.BookingText(RentMoveType.Delivery, movement.Text),
            RentEntrySource.Warehouse,
            movement.PositionId,
            movement.MovementId,
            now);
        return new RentLedgerOutcome(movement.MovementId, true, [line.Id.Value], null);
    }

    private async Task<RentLedgerOutcome> ReturnAsync(RentLedgerMovement movement, CancellationToken cancellationToken)
    {
        var candidates = await ReturnableLinesAsync(movement.OrderId, movement.ItemId, cancellationToken).ConfigureAwait(false);
        if (candidates.Count == 0)
        {
            return NotForRentAccount(movement);
        }

        var shares = RentReturnAllocator.Allocate(
            candidates.Select(line => (line.Id, line.EnteredAt, line.Balance)).ToList(),
            movement.Quantity);
        var byId = candidates.ToDictionary(line => line.Id);
        var now = clock.UtcNow;
        var valueDate = ValueDate(movement);
        var text = RentLineRules.BookingText(RentMoveType.Return, movement.Text);
        var booked = new List<Guid>();
        foreach (var share in shares.Where(share => share.Quantity > 0m))
        {
            var line = byId[share.LineId];
            line.Return(
                RentDeterministicIds.MovementEntry(movement.MovementId, line.Id),
                share.Quantity,
                valueDate,
                text,
                RentEntrySource.Warehouse,
                movement.MovementId,
                now);
            booked.Add(line.Id.Value);
        }

        // Ein Rest ohne offene Position wird übergangen (R-03, Original Store:332-527).
        return booked.Count == 0 ? NotForRentAccount(movement) : new RentLedgerOutcome(movement.MovementId, true, booked, null);
    }

    /// <summary>
    /// Die Positionen, auf die eine Rücknahme verteilt wird: laut Lesesicht nicht geschlossen, Saldo &gt; 0, Konto
    /// der Art «Miete», dazu die in diesem Scope neu angelegten; geprüft wird der Stand im Speicher.
    /// </summary>
    private async Task<IReadOnlyList<RentAccountLine>> ReturnableLinesAsync(Guid orderId, Guid itemId, CancellationToken cancellationToken)
    {
        if (orderId == Guid.Empty || itemId == Guid.Empty)
        {
            return [];
        }

        var open = await store.ListOpenRentQuantitiesAsync(orderId, cancellationToken).ConfigureAwait(false);
        var ids = open.Where(row => row.ItemId == itemId)
            .Select(row => RentAccountLineId.From(row.RentAccountLineId))
            .Where(id => !_knownLines.ContainsKey(id))
            .Distinct()
            .ToList();
        foreach (var chunk in ids.Chunk(RentIntegrationSupport.MaxIds))
        {
            foreach (var line in await lines.ListWithEntriesAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                _knownLines[line.Id] = line;
            }
        }

        return _knownLines.Values
            .Where(line => line.OrderId == orderId && line.ItemId == itemId && !line.IsClosed && line.Balance > 0m)
            .OrderBy(line => line.EnteredAt)
            .ThenBy(line => line.Id.Value)
            .ToList();
    }

    private async Task<RentAccountLine?> OpenDeliveryLineAsync(
        RentAccountId accountId,
        Guid itemId,
        Guid taskId,
        DeliveryContext context,
        CancellationToken cancellationToken)
    {
        if (accountId.IsEmpty || context.CreatedAccounts.Contains(accountId))
        {
            return null;
        }

        var id = await store.FindOpenDeliveryLineIdAsync(accountId.Value, itemId, taskId, cancellationToken).ConfigureAwait(false);
        if (id is not { } lineId)
        {
            return null;
        }

        var key = RentAccountLineId.From(lineId);
        if (_knownLines.TryGetValue(key, out var known))
        {
            return known.IsClosed ? null : known;
        }

        var line = await lines.GetWithEntriesAsync(key, cancellationToken).ConfigureAwait(false);
        return line is null || line.IsClosed ? null : line;
    }

    /// <summary>
    /// Konto der Art «Miete» des Kunden (R-02): je Aufruf einmal über das Repository, das auch ein in einem
    /// früheren Aufruf angelegtes, noch nicht gespeichertes Konto findet.
    /// </summary>
    private async Task<RentAccount> AccountAsync(Guid customerId, Guid departmentId, DeliveryContext context, CancellationToken cancellationToken)
    {
        if (context.Accounts.TryGetValue(customerId, out var cached))
        {
            return cached;
        }

        var account = await accounts.FindAsync(customerId, RentAccountKind.Rent, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            account = RentAccount.Create(customerId, RentAccountKind.Rent, departmentId);
            await accounts.AddAsync(account, cancellationToken).ConfigureAwait(false);
            context.CreatedAccounts.Add(account.Id);
        }

        context.Accounts[customerId] = account;
        return account;
    }

    /// <summary>
    /// Vergisst die Merker früherer Aufrufe, sobald eine gemerkte Position nicht mehr verfolgt wird. Das Repository
    /// liefert für eine verfolgte Position dieselbe Instanz (auch für eine neue, noch nicht gespeicherte); eine
    /// andere oder keine heisst: Der Aufrufer hat gespeichert und die verfolgten Objekte gelöst (Zwischenstand) oder
    /// eine gescheiterte Speicherung verworfen. Gelöst werden immer alle verfolgten Objekte zugleich, deshalb genügt
    /// die erste gelöste, und danach wird nicht weiter gelesen.
    /// </summary>
    private async Task ForgetDetachedAsync(CancellationToken cancellationToken)
    {
        foreach (var known in _knownLines.Values.ToList())
        {
            var current = await lines.GetByIdAsync(known.Id, cancellationToken).ConfigureAwait(false);
            if (!ReferenceEquals(current, known))
            {
                _knownLines.Clear();
                _deliveryTargets.Clear();
                _recordedMovements.Clear();
                return;
            }
        }
    }

    private async Task LoadRecordedMovementsAsync(IReadOnlyList<RentLedgerMovement> movements, CancellationToken cancellationToken)
    {
        var unknown = movements
            .Where(movement => movement is not null && movement.MovementId != Guid.Empty && !_recordedMovements.ContainsKey(movement.MovementId))
            .Select(movement => movement.MovementId);
        foreach (var chunk in RentIntegrationSupport.Chunks(unknown))
        {
            var rows = await store.ListLinesWithMovementsAsync(chunk, cancellationToken).ConfigureAwait(false);
            foreach (var group in rows.GroupBy(row => row.MovementId))
            {
                _recordedMovements[group.Key] = group.Select(row => row.LineId).Distinct().ToList();
            }
        }
    }

    private async Task<DeliveryContext> DeliveryContextAsync(IReadOnlyList<RentLedgerMovement> deliveries, CancellationToken cancellationToken)
    {
        var context = new DeliveryContext();
        if (deliveries.Count == 0)
        {
            return context;
        }

        foreach (var chunk in RentIntegrationSupport.Chunks(deliveries.Select(movement => movement.ItemId)))
        {
            foreach (var item in await items.GetManyAsync(chunk, RentIntegrationSupport.Language, cancellationToken).ConfigureAwait(false))
            {
                context.Items[item.Id] = item;
            }
        }

        var taskIds = deliveries.Select(movement => movement.TaskId ?? Guid.Empty);
        foreach (var chunk in RentIntegrationSupport.Chunks(taskIds))
        {
            foreach (var task in await orders.GetTaskReferencesAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                context.Tasks[task.TaskId] = task;
            }
        }

        if (names.IsAvailable)
        {
            var dossierIds = context.Tasks.Values.Select(task => task.DossierId ?? Guid.Empty);
            foreach (var chunk in RentIntegrationSupport.Chunks(dossierIds))
            {
                foreach (var dossier in await names.GetDossiersAsync(chunk, cancellationToken).ConfigureAwait(false))
                {
                    context.DossierNumbers[dossier.Id] = dossier.Number;
                }
            }
        }

        return context;
    }

    private DateOnly ValueDate(RentLedgerMovement movement) => movement.ValueDate != default ? movement.ValueDate : clock.Today;

    private static bool IsValidQuantity(decimal quantity) =>
        quantity > 0m && decimal.Round(quantity, RentalValues.QuantityScale) == quantity && quantity <= RentalValues.QuantityMax;

    private static RentLedgerOutcome Rejected(RentLedgerMovement movement, string rule) =>
        new(movement.MovementId, false, [], rule);

    private static RentLedgerOutcome NotForRentAccount(RentLedgerMovement movement) =>
        new(movement.MovementId, false, [], null);

    /// <summary>Was nur innerhalb eines Aufrufs gilt.</summary>
    private sealed class DeliveryContext
    {
        public Dictionary<Guid, RentAccount> Accounts { get; } = [];

        public HashSet<RentAccountId> CreatedAccounts { get; } = [];

        public Dictionary<Guid, WarehouseItem> Items { get; } = [];

        public Dictionary<Guid, RentTaskReference> Tasks { get; } = [];

        public Dictionary<Guid, long?> DossierNumbers { get; } = [];
    }
}
