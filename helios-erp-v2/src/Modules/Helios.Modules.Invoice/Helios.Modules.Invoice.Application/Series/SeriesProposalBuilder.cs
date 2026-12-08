using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Invoice.Application.Series;

/// <summary>Die Angaben des Dialogs «Neue Serie erstellen» (R-80).</summary>
/// <param name="ConfirmAdvanceBilling">
/// Reg. C-093: Das Periodenende darf mehr als <see cref="AdvanceBilling.MaxMonthsAhead"/> Monate in der
/// Zukunft liegen; die Bestätigung gilt nur für diesen Aufruf.
/// </param>
public sealed record SeriesRequest(Guid DossierId, DateOnly PeriodEndDate, Guid VatCodeId, Guid? ResponsibleUserId, bool ConfirmAdvanceBilling = false);

/// <summary>Eine Rechnung des Vorschlags: wie die Maske sie zeigt und wie sie gespeichert würde.</summary>
/// <param name="Header">Kopf für das Speichern (Paket R2).</param>
/// <param name="SelectedLines">Die angekreuzten Positionen für das Speichern; ohne Id.</param>
/// <param name="Blocking">Gründe, die das Speichern verhindern (ohne Kunde, gesperrter Kunde, keine Position …); Hinweise des Rechnens zählen nicht dazu (R-43).</param>
public sealed record SeriesBuiltInvoice(
    SeriesInvoiceDto Dto,
    InvoiceHeaderInput Header,
    IReadOnlyList<InvoiceLineInput> SelectedLines,
    IReadOnlyList<string> Blocking);

/// <summary>Ergebnis des Vorschlags für ein Dossier.</summary>
/// <param name="ConfirmedAdvanceThrough">
/// Reg. C-093: Mit Bestätigung über der Grenze der Vorausfakturierung verrechnet bis zu diesem Datum
/// (Periodenende oder «bis» einer angekreuzten Mietperiode); <c>null</c>, wenn keine Bestätigung nötig war.
/// </param>
public sealed record SeriesBuild(
    InvoiceDossier Dossier,
    string BaseCurrencyIsoCode,
    bool CanEditValueDate,
    Guid ResponsibleUserId,
    IReadOnlyList<SeriesBuiltInvoice> Invoices,
    IReadOnlyList<string> Warnings,
    DateOnly? ConfirmedAdvanceThrough = null);

/// <summary>
/// Baut den Vorschlag der Serienfakturierung (R-81, R-82, R-83): je Auftrag des Dossiers mit offenen
/// Mietpositionen eine Rechnung. Die Mietpositionen liefert der Port zum Mietkonto; ohne Mietkonto
/// ist der Vorschlag leer. Der Vorschlag liest nur (das Original schrieb dabei Rückmeldungen und das
/// Mietjournal, F-08) und rechnet über den Rechenkern der Rechnung (das Original rechnete in der
/// Serienmaske anders, F-05). Die Eingaben der Maske werden über den Vorschlag gelegt; Beträge und
/// Stammdaten kommen nie aus der Anfrage. Preis, Rabatt und Dokumentnr. der Mietpositionen und die
/// Gebühren des Auftrags kommen aus seinen Positionen in jedem Status (<see cref="ISeriesOrderPositionSource"/>).
/// </summary>
public sealed class SeriesProposalBuilder(
    IInvoiceRentSource rent,
    IInvoiceOrderGateway orders,
    ISeriesOrderPositionSource orderPositions,
    IInvoiceDossierDirectory dossiers,
    IInvoiceCustomerDirectory customers,
    IInvoiceAddressBook addresses,
    IInvoiceItemCatalog items,
    IInvoiceFinance finance,
    IInvoiceOrganisation organisation,
    IInvoiceReadStore invoices,
    IInvoiceRepository documents,
    ISeriesInvoiceActions actions,
    InvoiceSettings settings,
    IDateTimeProvider clock)
{
    /// <summary>Höchstzahl der Ids je Aufruf eines Ports (Vertrag K-2).</summary>
    private const int BatchSize = 200;

    /// <summary>
    /// So viele Einzelrechnungen eines Auftrags werden je Durchgang nach einer Mietposition durchsucht
    /// (R-81). Findet sich keine, folgen die nächsten, bis alle durchsucht sind (Original ohne Grenze,
    /// <c>usp_INVOv3_InitNewInvoiceSeries.sql:504-525</c>).
    /// </summary>
    private const int SingleInvoiceBlock = 10;

    /// <param name="inputs">Eingaben der Maske je Auftrag; leer = reiner Vorschlag.</param>
    /// <param name="onlyOrderIds">Nur diese Aufträge; leer = alle Aufträge des Dossiers.</param>
    /// <param name="skipOrderIds">Aufträge, die im Lauf schon eine Rechnung haben (R-86).</param>
    public async Task<Result<SeriesBuild>> BuildAsync(
        SeriesRequest request,
        IReadOnlyCollection<SeriesInvoiceInput>? inputs,
        IReadOnlyCollection<Guid>? onlyOrderIds,
        IReadOnlyCollection<Guid>? skipOrderIds,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Reg. C-093: Jeder Aufruf, der Mietperioden bis zum Periodenende berechnet (Vorschlag, Rechnen, PDF,
        // Speichern), prüft die Grenze der Vorausfakturierung hier, bevor etwas gelesen oder angelegt wird.
        var advance = AdvanceBilling.Check(request.PeriodEndDate, clock.Today, request.ConfirmAdvanceBilling);
        if (advance.IsFailed)
        {
            return Result.Fail<SeriesBuild>(advance.Errors);
        }

        var dossier = await dossiers.GetAsync(request.DossierId, ct);
        if (dossier is null || dossier.IsDeleted)
        {
            return Result.Fail<SeriesBuild>(SeriesErrors.DossierNotFound(request.DossierId));
        }

        var user = await organisation.GetCurrentUserAsync(ct);
        var company = await organisation.GetCompanyProfileAsync(ct);
        var canEditValueDate = user.CanEditInvoiceValueDate || company is { IsInvoiceValueDateEditable: true };
        var responsible = request.ResponsibleUserId ?? user.UserId;
        var baseCurrency = await finance.GetBaseCurrencyAsync(ct);
        var warnings = new List<string>();

        var skip = skipOrderIds is null ? [] : new HashSet<Guid>(skipOrderIds);
        var open = await rent.ListOpenPeriodsAsync(dossier.Id, onlyOrderIds is { Count: > 0 } ? [.. onlyOrderIds] : null, request.PeriodEndDate, ct);
        var periodsByOrder = open
            .Where(period => period.DateFrom <= request.PeriodEndDate)
            .Where(period => onlyOrderIds is not { Count: > 0 } || onlyOrderIds.Contains(period.OrderId))
            .GroupBy(period => period.OrderId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<RentPeriodLine>)[.. group]);

        foreach (var orderId in periodsByOrder.Keys.Where(skip.Contains).ToList())
        {
            // Der Auftrag hat in diesem Lauf schon eine Rechnung: je Lauf und Auftrag höchstens eine (R-84).
            periodsByOrder.Remove(orderId);
        }

        // R-86: Perioden, die schon auf einer nicht gelöschten Rechnung stehen, werden nicht erneut
        // vorgeschlagen – auch nicht aus einem anderen Lauf oder aus der Maske «Rechnung». Das Mietkonto
        // erfährt von einer Rechnung erst beim Abschliessen (R-87); ein Entwurf ist ihm noch unbekannt.
        var history = await LoadHistoryAsync(periodsByOrder, ct);
        foreach (var (orderId, periods) in periodsByOrder.ToList())
        {
            var billed = history.GetValueOrDefault(orderId)?.Billed ?? [];
            var remaining = periods.Where(period => !SeriesRules.IsBilled(period.RentAccountLineId, period.DateFrom, period.DateTo, billed)).ToList();
            if (remaining.Count == 0)
            {
                periodsByOrder.Remove(orderId);
            }
            else if (remaining.Count < periods.Count)
            {
                periodsByOrder[orderId] = remaining;
            }
        }

        if (periodsByOrder.Count == 0)
        {
            return Result.Ok(new SeriesBuild(dossier, baseCurrency?.IsoCode ?? string.Empty, canEditValueDate, responsible, [], warnings));
        }

        var context = await LoadContextAsync(dossier, request, inputs, periodsByOrder, history, warnings, ct);
        var built = new List<SeriesBuiltInvoice>();
        foreach (var header in context.Orders.Values.OrderBy(order => order.Number))
        {
            ct.ThrowIfCancellationRequested();
            var input = inputs?.FirstOrDefault(entry => entry.OrderId == header.OrderId);
            built.Add(await BuildInvoiceAsync(context, request, responsible, canEditValueDate, header, periodsByOrder[header.OrderId], input, ct));
        }

        // Reg. C-093 (Nachprüfung VF, offen 1): Das «Datum (Bis)» einer Mietzeile ist in der Maske änderbar und wird zum
        // «bis» ihrer Periode, das schon als Entwurf «fakturiert bis» bestimmt (R-31, VM-4). Die Grenze gilt darum auch
        // für das späteste «bis» der angekreuzten Mietperioden, mit derselben Bestätigung – vor jedem Speichern.
        foreach (var invoice in built)
        {
            var rentAdvance = AdvanceBilling.CheckRentPeriods(invoice.Dto.OrderNumber, invoice.SelectedLines, clock.Today, request.ConfirmAdvanceBilling);
            if (rentAdvance.IsFailed)
            {
                return Result.Fail<SeriesBuild>(rentAdvance.Errors);
            }
        }

        var confirmedThrough = AdvanceBilling.ConfirmedBeyondLimit(
            request.PeriodEndDate,
            built.SelectMany(invoice => invoice.SelectedLines),
            clock.Today,
            request.ConfirmAdvanceBilling);
        return Result.Ok(new SeriesBuild(dossier, baseCurrency?.IsoCode ?? string.Empty, canEditValueDate, responsible, built, warnings, confirmedThrough));
    }

    // ---- Stammdaten für alle Rechnungen des Vorschlags, gebündelt gelesen -----------------------

    private sealed record Context(
        InvoiceDossier Dossier,
        int DepartmentNumber,
        Guid? BaseCurrencyId,
        DateOnly Today,
        IReadOnlyDictionary<Guid, InvoicingOrderHeader> Orders,
        IReadOnlyDictionary<Guid, InvoicingOrderHeader> SourceOrders,
        IReadOnlyDictionary<Guid, InvoiceSummaryRow> Previous,
        IReadOnlyDictionary<Guid, PaymentSlipKind> PreviousSlips,
        IReadOnlyDictionary<Guid, InvoiceCustomer> Customers,
        IReadOnlyDictionary<Guid, InvoiceAddress> Addresses,
        IReadOnlyDictionary<Guid, InvoiceDossier> TargetDossiers,
        OrderPositions Positions,
        IReadOnlyDictionary<int, string> DeliveryTypes);

    /// <summary>Was die Positionen der Aufträge für den Vorschlag liefern.</summary>
    /// <param name="ByTaskItem">Je Etappe und Artikel die Auftragsposition für Preis und Rabatt (R-23, R-24).</param>
    /// <param name="TaskNumbers">Etappennummer je Etappe: die Dokumentnr. (R-90).</param>
    /// <param name="FeesByOrder">Die Gebühren je Auftrag (Original <c>:913-1027</c>).</param>
    /// <param name="FailedOrders">Aufträge, deren Positionen sich nicht lesen liessen: Ihre Rechnung ist nicht speicherbar.</param>
    private sealed record OrderPositions(
        IReadOnlyDictionary<(Guid TaskId, Guid ItemId), SeriesOrderPosition> ByTaskItem,
        IReadOnlyDictionary<Guid, int> TaskNumbers,
        IReadOnlyDictionary<Guid, IReadOnlyList<SeriesOrderPosition>> FeesByOrder,
        IReadOnlySet<Guid> FailedOrders);

    private async Task<Context> LoadContextAsync(
        InvoiceDossier dossier,
        SeriesRequest request,
        IReadOnlyCollection<SeriesInvoiceInput>? inputs,
        Dictionary<Guid, IReadOnlyList<RentPeriodLine>> periodsByOrder,
        IReadOnlyDictionary<Guid, OrderHistory> history,
        List<string> warnings,
        CancellationToken ct)
    {
        var orderHeaders = new Dictionary<Guid, InvoicingOrderHeader>();
        foreach (var chunk in periodsByOrder.Keys.Chunk(BatchSize))
        {
            foreach (var header in await orders.GetOrderHeadersAsync(chunk, ct))
            {
                if (!header.IsDeleted)
                {
                    orderHeaders[header.OrderId] = header;
                }
            }
        }

        var missing = periodsByOrder.Keys.Count(orderId => !orderHeaders.ContainsKey(orderId));
        if (missing > 0)
        {
            warnings.Add($"{missing} Auftrag/Aufträge mit offenen Mietpositionen sind nicht mehr vorhanden und wurden übergangen.");
        }

        var sourceOrders = new Dictionary<Guid, InvoicingOrderHeader>();
        var sourceIds = orderHeaders.Values.Where(header => header.SourceOrderId is not null).Select(header => header.SourceOrderId!.Value).Distinct().ToArray();
        foreach (var chunk in sourceIds.Chunk(BatchSize))
        {
            foreach (var header in await orders.GetOrderHeadersAsync(chunk, ct))
            {
                sourceOrders[header.OrderId] = header;
            }
        }

        var previous = new Dictionary<Guid, InvoiceSummaryRow>();
        var previousSlips = new Dictionary<Guid, PaymentSlipKind>();
        foreach (var orderId in orderHeaders.Keys)
        {
            if (history.GetValueOrDefault(orderId) is { Previous: { } row } entry)
            {
                previous[orderId] = row;
                if (entry.PreviousSlip is { } slip)
                {
                    previousSlips[orderId] = slip;
                }
            }
        }

        var customerIds = new HashSet<Guid>();
        foreach (var header in orderHeaders.Values)
        {
            var input = inputs?.FirstOrDefault(entry => entry.OrderId == header.OrderId);
            AddId(customerIds, input?.CustomerId);
            AddId(customerIds, previous.GetValueOrDefault(header.OrderId)?.CustomerId);
            AddId(customerIds, header.CustomerId);
        }

        var customerById = new Dictionary<Guid, InvoiceCustomer>();
        foreach (var chunk in customerIds.Chunk(BatchSize))
        {
            foreach (var customer in await customers.GetManyAsync(chunk, ct))
            {
                customerById[customer.Id] = customer;
            }
        }

        var addressIds = new HashSet<Guid>();
        var targetIds = new HashSet<Guid>();
        foreach (var header in orderHeaders.Values)
        {
            var input = inputs?.FirstOrDefault(entry => entry.OrderId == header.OrderId);
            AddId(addressIds, input?.InvoiceAddressId);
            AddId(addressIds, previous.GetValueOrDefault(header.OrderId)?.InvoiceAddressId);
            AddId(targetIds, input?.TargetDossierId);
            AddId(targetIds, previous.GetValueOrDefault(header.OrderId)?.TargetDossierId);
            AddId(targetIds, header.SourceOrderId is { } sourceId ? sourceOrders.GetValueOrDefault(sourceId)?.DossierId : null);
        }

        foreach (var customer in customerById.Values)
        {
            AddId(addressIds, customer.InvoiceAddressId);
            AddId(addressIds, customer.AddressId);
        }

        var addressById = new Dictionary<Guid, InvoiceAddress>();
        foreach (var chunk in addressIds.Chunk(BatchSize))
        {
            foreach (var address in await addresses.GetManyAsync(chunk, ct))
            {
                addressById[address.Id] = address;
            }
        }

        var targetById = new Dictionary<Guid, InvoiceDossier>();
        foreach (var chunk in targetIds.Chunk(BatchSize))
        {
            foreach (var target in await dossiers.GetManyAsync(chunk, ct))
            {
                targetById[target.Id] = target;
            }
        }

        var positions = await LoadOrderPositionsAsync(orderHeaders.Keys, periodsByOrder, warnings, ct);

        var departments = await organisation.GetDepartmentsAsync(ct);
        var departmentNumber = departments.FirstOrDefault(department => department.Id == dossier.DepartmentId)?.Number ?? 0;
        var deliveryTypes = await organisation.GetTypeTextsAsync(SeriesRules.DeliveryTypeGroupKey, InvoiceLanguages.Default, ct);
        var baseCurrency = await finance.GetBaseCurrencyAsync(ct);

        return new Context(
            dossier,
            departmentNumber,
            baseCurrency?.Id,
            clock.Today,
            orderHeaders,
            sourceOrders,
            previous,
            previousSlips,
            customerById,
            addressById,
            targetById,
            positions,
            deliveryTypes);
    }

    /// <summary>
    /// Preis, Rabatt und Dokumentnr. der Mietpositionen (R-23, R-24, R-90) und die Gebühren (Original
    /// <c>:913-1027</c>) aus den Positionen der Aufträge in jedem Status: Die Miet-Auftragsposition ist
    /// nach der ersten Einzelrechnung mit Miete besetzt oder fakturiert (35, 45) oder nach «Aufträge
    /// schliessen» auf 99, ihr Preis gilt trotzdem weiter (Original <c>:758-761</c>, Befund serie/B1).
    /// Scheitert das Lesen, ist die Rechnung des Auftrags nicht speicherbar, statt mit der Preisliste
    /// weiterzurechnen.
    /// </summary>
    private async Task<OrderPositions> LoadOrderPositionsAsync(
        IReadOnlyCollection<Guid> orderIds,
        Dictionary<Guid, IReadOnlyList<RentPeriodLine>> periodsByOrder,
        List<string> warnings,
        CancellationToken ct)
    {
        var byTaskItem = new Dictionary<(Guid TaskId, Guid ItemId), SeriesOrderPosition>();
        var taskNumbers = new Dictionary<Guid, int>();
        var fees = new Dictionary<Guid, List<SeriesOrderPosition>>();
        var failed = new HashSet<Guid>();

        void Add(SeriesOrderPosition position)
        {
            // Je Etappe und Artikel zählt die erste Position mit einem Preis, sonst die erste.
            var key = (position.TaskId, position.ItemId);
            if (!byTaskItem.TryGetValue(key, out var known) || (known.UnitPrice == 0m && position.UnitPrice != 0m))
            {
                byTaskItem[key] = position;
            }
        }

        if (orderPositions.IsAvailable)
        {
            foreach (var chunk in orderIds.Chunk(BatchSize))
            {
                var result = await orderPositions.GetAsync(chunk, ct);
                if (result.IsFailed)
                {
                    failed.UnionWith(chunk);
                    continue;
                }

                var wanted = chunk.ToHashSet();
                foreach (var task in result.Value.Tasks.Where(task => wanted.Contains(task.OrderId)))
                {
                    taskNumbers.TryAdd(task.TaskId, task.TaskNumber);
                }

                // Feste Reihenfolge je Etappe (Sequence; stabil, also sonst wie geliefert): Sie entscheidet, welche
                // Position je Etappe und Artikel zählt, und ordnet die Gebühren.
                foreach (var position in result.Value.Positions.Where(position => wanted.Contains(position.OrderId)).OrderBy(position => position.Sequence))
                {
                    Add(position);
                    if (position.Kind == PriceLineKind.Fee)
                    {
                        if (!fees.TryGetValue(position.OrderId, out var list))
                        {
                            list = [];
                            fees[position.OrderId] = list;
                        }

                        list.Add(position);
                    }
                }
            }
        }
        else
        {
            // Rückfall, solange der Auftrag das Angebot nicht hat: nur die fakturierbaren Positionen (R-11), ohne Gebühren.
            warnings.Add(SeriesErrors.OrderPositionsUnavailableWarning);
            var ordersByTask = periodsByOrder.Values
                .SelectMany(lines => lines)
                .Where(line => line.TaskId is not null && orderIds.Contains(line.OrderId))
                .GroupBy(line => line.TaskId!.Value)
                .ToDictionary(group => group.Key, group => group.Select(line => line.OrderId).Distinct().ToList());
            foreach (var chunk in ordersByTask.Keys.Chunk(BatchSize))
            {
                var result = await orders.GetBillablePositionsAsync(chunk, null, ct);
                if (result.IsFailed)
                {
                    failed.UnionWith(chunk.SelectMany(taskId => ordersByTask[taskId]));
                    continue;
                }

                foreach (var position in result.Value)
                {
                    taskNumbers.TryAdd(position.TaskId, position.TaskNumber);
                    Add(new SeriesOrderPosition(
                        position.PositionId,
                        position.OrderId,
                        position.TaskId,
                        position.ItemId,
                        position.Kind,
                        position.Quantity,
                        position.UnitPrice,
                        position.UnitPriceForeign,
                        position.DiscountPercent));
                }
            }
        }

        return new OrderPositions(
            byTaskItem,
            taskNumbers,
            fees.ToDictionary(entry => entry.Key, entry => (IReadOnlyList<SeriesOrderPosition>)entry.Value),
            failed);
    }

    /// <summary>Was die früheren Rechnungen eines Auftrags für den Vorschlag bedeuten.</summary>
    /// <param name="Previous">Die letzte Serienrechnung, sonst die letzte Einzelrechnung mit einer Mietposition (R-81).</param>
    /// <param name="PreviousSlip">Zahlteil dieser Rechnung; leer, wenn sie sich nicht lesen liess.</param>
    /// <param name="Billed">Mietperioden, die auf einer nicht gelöschten Rechnung des Auftrags stehen (R-86).</param>
    private sealed record OrderHistory(InvoiceSummaryRow? Previous, PaymentSlipKind? PreviousSlip, IReadOnlyList<BilledRentPeriod> Billed);

    /// <summary>
    /// Liest je Auftrag seine Rechnungen (Original <c>usp_INVOv3_InitNewInvoiceSeries</c>, Abschnitt je
    /// Auftrag) und gebündelt deren Positionen: für die Vorgaben der letzten Rechnung (R-81) und für die
    /// schon fakturierten Mietperioden (R-86). Gelesen werden die Entwürfe, die Rechnungen mit einem
    /// Periodenende ab der ersten offenen Periode, die letzte Serienrechnung (ihr Zahlteil) und, ohne
    /// Serienrechnung, die Einzelrechnungen von der neuesten an, bis eine eine Mietposition des Auftrags
    /// trägt. Für R-86 zählen dieselben Rechnungen wie bei der Sperre (<see cref="HoldsRentPeriods"/>);
    /// übernommene definitive Rechnungen zählen nur für R-81, ihre Perioden deckt «fakturiert bis» am Mietkonto.
    /// </summary>
    private async Task<Dictionary<Guid, OrderHistory>> LoadHistoryAsync(
        Dictionary<Guid, IReadOnlyList<RentPeriodLine>> periodsByOrder,
        CancellationToken ct)
    {
        var rowsByOrder = new Dictionary<Guid, List<InvoiceSummaryRow>>();
        var previousByOrder = new Dictionary<Guid, InvoiceSummaryRow>();
        var singlesByOrder = new Dictionary<Guid, List<InvoiceSummaryRow>>();
        var toLoad = new HashSet<Guid>();
        foreach (var (orderId, periods) in periodsByOrder)
        {
            var rows = (await invoices.ListByOrderAsync(orderId, ct))
                .OrderByDescending(row => row.InvoiceDate)
                .ThenByDescending(row => row.Number ?? long.MaxValue)
                .ToList();
            rowsByOrder[orderId] = rows;

            var earliest = periods.Min(period => period.DateFrom);
            foreach (var row in rows.Where(row => IsRentPeriodCandidate(row, earliest)))
            {
                toLoad.Add(row.Id);
            }

            var ordinary = rows.Where(row => row.Kind == InvoiceKind.Invoice).ToList();
            if (ordinary.Find(row => row.IsSeries) is { } series)
            {
                // Der Zahlteil der Vorrechnung gilt weiter (Original :598-600, Befund serie/B5).
                previousByOrder[orderId] = series;
                toLoad.Add(series.Id);
            }
            else if (ordinary.Count > 0)
            {
                singlesByOrder[orderId] = ordinary;
                toLoad.UnionWith(ordinary.Take(SingleInvoiceBlock).Select(row => row.Id));
            }
        }

        var documentsById = new Dictionary<Guid, InvoiceDocument>();
        await LoadDocumentsAsync(toLoad, documentsById, ct);

        // R-81 ohne Serienrechnung: die neueste Einzelrechnung mit einer Mietposition des Auftrags, ohne
        // Grenze (Original :504-525; Befund serie/B7). Gelesen wird blockweise, gebündelt über alle Aufträge.
        var pending = singlesByOrder.Keys.ToHashSet();
        for (var offset = 0; pending.Count > 0; offset += SingleInvoiceBlock)
        {
            foreach (var orderId in pending.ToList())
            {
                var candidates = singlesByOrder[orderId];
                var found = candidates
                    .Skip(offset)
                    .Take(SingleInvoiceBlock)
                    .FirstOrDefault(row => documentsById.TryGetValue(row.Id, out var document) && HasRentLine(document, orderId));
                if (found is not null)
                {
                    previousByOrder[orderId] = found;
                    pending.Remove(orderId);
                }
                else if (offset + SingleInvoiceBlock >= candidates.Count)
                {
                    pending.Remove(orderId);
                }
            }

            var next = pending
                .SelectMany(orderId => singlesByOrder[orderId].Skip(offset + SingleInvoiceBlock).Take(SingleInvoiceBlock))
                .Select(row => row.Id)
                .Where(id => !documentsById.ContainsKey(id))
                .ToHashSet();
            await LoadDocumentsAsync(next, documentsById, ct);
        }

        var history = new Dictionary<Guid, OrderHistory>();
        foreach (var (orderId, rows) in rowsByOrder)
        {
            var previous = previousByOrder.GetValueOrDefault(orderId);
            PaymentSlipKind? slip = previous is not null && documentsById.TryGetValue(previous.Id, out var previousDocument)
                ? previousDocument.PaymentSlipKind
                : null;
            IReadOnlyList<BilledRentPeriod> billed = HeldPeriods(
            [
                .. rows
                    .Where(HoldsRentPeriods)
                    .Select(row => documentsById.GetValueOrDefault(row.Id))
                    .OfType<InvoiceDocument>(),
            ]);
            history[orderId] = new OrderHistory(previous, slip, billed);
        }

        return history;
    }

    /// <summary>
    /// R-86 unmittelbar vor dem Speichern einer Rechnung des Laufs (Befund serie/B8): Steht eine dieser
    /// Mietperioden inzwischen auf einer nicht gelöschten Rechnung des Auftrags – aus einem gleichzeitigen
    /// Lauf mit anderem Periodenende oder aus der Maske «Rechnung»? Der Vorschlag des Laufs wurde einmal
    /// zu Beginn gelesen; ohne diese Prüfung entstünde dieselbe Periode ein zweites Mal als Entwurf.
    /// </summary>
    public async Task<bool> IsAnyPeriodBilledAsync(Guid orderId, IReadOnlyCollection<InvoiceLinePeriodInput> periods, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(periods);
        var wanted = periods.Where(period => period.RentAccountLineId is not null).ToList();
        if (wanted.Count == 0)
        {
            return false;
        }

        var earliest = wanted.Min(period => period.DateFrom);
        var ids = (await invoices.ListByOrderAsync(orderId, ct))
            .Where(row => IsRentPeriodCandidate(row, earliest))
            .Select(row => row.Id)
            .ToHashSet();
        if (ids.Count == 0)
        {
            return false;
        }

        var documentsById = new Dictionary<Guid, InvoiceDocument>();
        await LoadDocumentsAsync(ids, documentsById, ct);
        var billed = HeldPeriods([.. documentsById.Values]);
        return wanted.Exists(period => SeriesRules.IsBilled(period.RentAccountLineId!.Value, period.DateFrom, period.DateTo, billed));
    }

    private async Task LoadDocumentsAsync(IReadOnlyCollection<Guid> ids, Dictionary<Guid, InvoiceDocument> documentsById, CancellationToken ct)
    {
        foreach (var chunk in ids.Chunk(BatchSize))
        {
            foreach (var document in await documents.ListWithLinesAsync([.. chunk.Select(InvoiceDocumentId.From)], ct))
            {
                documentsById[document.Id.Value] = document;
            }
        }
    }

    private static bool HasRentLine(InvoiceDocument document, Guid orderId) =>
        document.Lines.Any(line => line.OrderId == orderId && line.Kind is PriceLineKind.Rent or PriceLineKind.WarehouseRent);

    /// <summary>
    /// R-86 wie die Sperre beim Speichern (<c>InvoiceSaveGuard.HoldsRentPeriods</c>, Fehler C): Mietperioden
    /// halten die Rechnungen aus Helios und die übernommenen Entwürfe. Gutschriften werden mitgelesen, weil eine
    /// definitive Storno-Gutschrift die Perioden ihrer Rechnung freigibt (Reg. C-092); selbst halten sie keine.
    /// </summary>
    private static bool HoldsRentPeriods(InvoiceSummaryRow row) =>
        row.Kind == InvoiceKind.CreditNote || !row.IsLegacy || row.Status == InvoiceStatus.Draft;

    /// <summary>Die Rechnungen, die für R-86 gelesen werden: Entwürfe und Rechnungen bis zur ersten offenen Periode zurück, dazu alle Gutschriften.</summary>
    private static bool IsRentPeriodCandidate(InvoiceSummaryRow row, DateOnly earliest) =>
        HoldsRentPeriods(row)
        && (row.Kind == InvoiceKind.CreditNote || row.Status == InvoiceStatus.Draft || row.PeriodEndDate >= earliest);

    /// <summary>Die gehaltenen Mietperioden ohne die, die eine definitive Storno-Gutschrift freigegeben hat (Reg. C-092).</summary>
    private static List<BilledRentPeriod> HeldPeriods(IReadOnlyCollection<InvoiceDocument> documents) =>
    [
        .. InvoiceCredits.HeldRentPeriods(documents)
            .Select(key => new BilledRentPeriod(key.RentAccountLineId, key.DateFrom, key.DateTo)),
    ];

    // ---- Eine Rechnung ----------------------------------------------------------------------------

    private async Task<SeriesBuiltInvoice> BuildInvoiceAsync(
        Context context,
        SeriesRequest request,
        Guid responsible,
        bool canEditValueDate,
        InvoicingOrderHeader order,
        IReadOnlyList<RentPeriodLine> periods,
        SeriesInvoiceInput? input,
        CancellationToken ct)
    {
        var problems = new List<string>();
        var previous = context.Previous.GetValueOrDefault(order.OrderId);

        // Kunde: Eingabe, sonst letzte Rechnung, sonst Kunde des Auftrags (R-81, R-83).
        var customerId = input?.CustomerId ?? previous?.CustomerId ?? order.CustomerId;
        var customer = customerId is { } id ? context.Customers.GetValueOrDefault(id) : null;
        if (customer is null || customer.IsDeleted)
        {
            problems.Add("Kunde fehlt: Bitte einen Kunden wählen.");
            customer = null;
        }
        else if (customer.IsBlocked)
        {
            problems.Add($"Der Kunde {customer.Number} ist gesperrt.");
        }

        var customerUnchanged = customer is not null && previous is not null && previous.CustomerId == customer.Id;

        // Rechnungsadresse: Eingabe, sonst die der letzten Rechnung desselben Kunden, sonst R-03.
        var addressId = input is not null && input.CustomerId == customer?.Id
            ? input.InvoiceAddressId
            : null;
        addressId ??= customerUnchanged ? previous!.InvoiceAddressId : null;
        addressId ??= DefaultAddressId(context, customer);
        var address = addressId is { } wantedAddress ? context.Addresses.GetValueOrDefault(wantedAddress) : null;
        if (address is null || address.IsDeleted)
        {
            addressId = DefaultAddressId(context, customer);
            address = addressId is { } fallback ? context.Addresses.GetValueOrDefault(fallback) : null;
        }

        // Kontakt: gehört er nicht zur Rechnungsadresse, ist er leer («Rechnungsadresse leert den Kontakt»).
        var contactId = input is not null ? input.InvoiceContactId : customerUnchanged && previous!.InvoiceAddressId == addressId ? previous.InvoiceContactId : null;
        var contact = address?.Contacts.FirstOrDefault(entry => entry.Id == contactId);
        contactId = contact?.Id;

        // MwSt.-Code und Belastungs-Dossier (R-81, R-44, R-72).
        var isInternal = customer is { IsInternal: true };
        Guid? vatCodeId = isInternal && settings.InternalVatCodeId is { } internalCode
            ? internalCode
            : customerUnchanged ? previous!.VatCodeId : request.VatCodeId;
        if (vatCodeId == Guid.Empty)
        {
            vatCodeId = null;
        }

        // Das Belastungs-Dossier gilt nur für interne Kunden (R-72): Für externe verwirft es das Speichern
        // ohnehin. Darum wird es nur bei ihnen vorgeschlagen und geprüft; das Original kopierte es auch für
        // externe von der Vorrechnung und hielt die Rechnung an einem bedeutungslosen Feld an (Befund serie/B10).
        Guid? targetDossierId = null;
        InvoiceDossier? target = null;
        if (isInternal)
        {
            var proposedTarget = order.SourceOrderId is { } sourceId ? context.SourceOrders.GetValueOrDefault(sourceId)?.DossierId : null;
            proposedTarget ??= customerUnchanged ? previous!.TargetDossierId : null;
            targetDossierId = input is not null ? input.TargetDossierId : proposedTarget;
            target = targetDossierId is { } targetId ? context.TargetDossiers.GetValueOrDefault(targetId) : null;
            if (targetDossierId is not null && (target is null || target.IsDeleted || target.IsLocked))
            {
                problems.Add("Kein gültiges oder aktives Belastungs-Dossier!");
            }
            else if (targetDossierId is null)
            {
                problems.Add("Interner Kunde: Das Belastungs-Dossier fehlt.");
            }
        }

        // Positionen des Auftrags nicht lesbar: Preise und Gebühren wären falsch (Befund serie/B1).
        if (context.Positions.FailedOrders.Contains(order.OrderId))
        {
            problems.Add(SeriesErrors.OrderPositionsFailedMessage);
        }

        // Übriger Kopf nach 4.2: Zahlungskondition, Währung, Bank, Rabatt (R-04 bis R-07).
        var paymentTerm = settings.PaymentTermFor(context.DepartmentNumber)
            ?? (order.PaymentTermNumber != 0 ? order.PaymentTermNumber : customer?.PaymentTermNumber ?? 0);
        var currencyId = order.CurrencyId ?? customer?.CurrencyId ?? context.BaseCurrencyId;
        var isForeign = currencyId is not null && context.BaseCurrencyId is not null && currencyId != context.BaseCurrencyId;
        var valueDate = canEditValueDate ? input?.ValueDate : null;
        var rate = 1m;
        if (isForeign)
        {
            rate = order.CurrencyId == currencyId && order.ExchangeRate > 0m
                ? order.ExchangeRate
                : (await finance.GetRateAsync(currencyId!.Value, valueDate ?? context.Today, ct))?.Rate ?? 1m;
        }

        var bankId = await finance.GetDefaultBankAsync(currencyId, ct);
        if (bankId is null)
        {
            problems.Add("Für die Währung der Rechnung ist keine Bank als Vorgabe bezeichnet.");
        }

        var customerDiscount = customer?.DiscountPercent ?? 0m;
        var useOrderDiscounts = customerDiscount == 0m;
        var language = InvoiceLanguages.All.Contains(address?.Language ?? string.Empty) ? address!.Language : InvoiceLanguages.Default;

        var header = new InvoiceHeaderInput
        {
            Kind = InvoiceKind.Invoice,
            DossierId = context.Dossier.Id,
            TargetDossierId = targetDossierId,
            DepartmentId = context.Dossier.DepartmentId,
            BranchId = context.Dossier.BranchId,
            ResponsibleUserId = responsible == Guid.Empty ? null : responsible,
            CustomerId = customer?.Id,
            InvoiceAddressId = addressId,
            InvoiceContactId = contactId,
            ValueDate = valueDate,
            PeriodEndDate = request.PeriodEndDate,
            PaymentTermNumber = paymentTerm,
            CurrencyId = currencyId,
            VatCodeId = vatCodeId,
            BankId = bankId,
            // Zahlteil: Eingabe der Maske, sonst der der Vorrechnung, ohne Vorrechnung QR (Befund serie/B5).
            PaymentSlipKind = input is not null
                ? SeriesRules.SlipFromInput(input.PaymentSlipKind)
                : SeriesRules.SlipFromPrevious(context.PreviousSlips.TryGetValue(order.OrderId, out var previousSlip) ? previousSlip : null),
            DiscountPercent = useOrderDiscounts ? order.DiscountPercent : customerDiscount,
            Discount2Percent = useOrderDiscounts ? order.Discount2Percent : 0m,
            Discount3Percent = useOrderDiscounts ? order.Discount3Percent : 0m,
            Discount4Percent = useOrderDiscounts ? order.Discount4Percent : 0m,
            HeaderText = RichText.FromPlainText(context.Dossier.Name2),
            AdvanceAmount = Math.Max(0m, MoneyRounding.Round2(input?.AdvanceAmount ?? 0m)),
        };

        // R-23: Stichtag der Preisfindung ist das Valutadatum, sonst heute. R-46: Der Fremdwährungspreis
        // des Auftrags gilt nur, wenn die Rechnung die Währung (und damit den Kurs) des Auftrags trägt.
        var pricing = new LinePricing(valueDate ?? context.Today, isForeign, rate, order.CurrencyId is not null && order.CurrencyId == currencyId);
        var lines = await BuildLinesAsync(context, order, customer, periods, input, vatCodeId, language, pricing, problems, ct);
        var selected = lines.Where(line => line.IsSelected).ToList();
        if (selected.Count == 0)
        {
            problems.Add("Keine Position angekreuzt.");
        }

        // Ein Rechenweg: derselbe wie in der Maske «Rechnung» (R-82; F-05).
        var calculation = await actions.CalculateAsync(
            new InvoiceCalculationInput { Header = header, Lines = [.. selected.Select(line => line.Input)] },
            ct);
        var byId = calculation.IsSuccess
            ? calculation.Value.Lines.Where(line => line.Id is not null).GroupBy(line => line.Id!.Value).ToDictionary(group => group.Key, group => group.First())
            : [];
        var hints = new List<string>();
        if (calculation.IsFailed)
        {
            problems.AddRange(calculation.Errors.Select(error => error.Message));
        }
        else
        {
            // Hinweise des Rechnens (Position ohne Code, Code ohne Satz) verhindern das Speichern nicht (R-43).
            hints.AddRange(calculation.Value.Warnings);
        }

        var totals = calculation.IsSuccess ? calculation.Value.Totals : InvoiceTotalsDto.Zero;
        var dto = new SeriesInvoiceDto(
            order.OrderId,
            order.Number,
            order.CustomerReference,
            InvoiceId: null,
            InvoiceVersion: null,
            InvoiceNumber: null,
            SeriesInvoiceStatus.Proposal,
            SeriesRules.ItemState.Proposed,
            Message: string.Empty,
            IsSelected: input?.IsSelected ?? false,
            IsEditable: true,
            order.DeliveryTypeNumber,
            context.DeliveryTypes.GetValueOrDefault(order.DeliveryTypeNumber, string.Empty),
            targetDossierId,
            target?.Number,
            context.Today,
            valueDate,
            customer?.Id,
            customer?.Number ?? 0,
            customer?.Name ?? string.Empty,
            isInternal,
            addressId,
            AddressName(address),
            contactId,
            contact?.Name ?? string.Empty,
            (int)header.PaymentSlipKind,
            currencyId,
            calculation.IsSuccess ? calculation.Value.CurrencyIsoCode : string.Empty,
            calculation.IsSuccess ? calculation.Value.ExchangeRate : rate,
            calculation.IsSuccess ? calculation.Value.IsForeignCurrency : isForeign,
            ToAmounts(totals),
            [.. (address?.Contacts ?? []).Select(entry => new SeriesContactDto(entry.Id, entry.Name))],
            [.. lines.Select(line => ToLineDto(line, line.Input.Id is { } lineId ? byId.GetValueOrDefault(lineId) : null))],
            [.. problems.Concat(hints).Distinct()]);

        // Gespeichert wird ohne die Hilfs-Ids, die nur dem Zuordnen der gerechneten Zeilen dienen.
        return new SeriesBuiltInvoice(dto, header, [.. selected.Select(line => line.Input with { Id = null })], [.. problems.Distinct()]);
    }

    private static Guid? DefaultAddressId(Context context, InvoiceCustomer? customer)
    {
        if (customer is null)
        {
            return null;
        }

        // R-03: Rechnungsadresse des Kunden, wenn gesetzt und aktiv, sonst die Kundenadresse.
        var invoiceAddress = customer.InvoiceAddressId is { } id ? context.Addresses.GetValueOrDefault(id) : null;
        return invoiceAddress is { IsActive: true, IsDeleted: false } ? invoiceAddress.Id : customer.AddressId;
    }

    internal static string AddressName(InvoiceAddress? address) =>
        address is null
            ? string.Empty
            : string.Join(", ", new[] { address.Name, string.Join(' ', new[] { address.Zip, address.City }.Where(part => !string.IsNullOrWhiteSpace(part))) }
                .Where(part => !string.IsNullOrWhiteSpace(part)));

    // ---- Positionen -------------------------------------------------------------------------------

    private sealed record Line(string Key, bool IsSelected, InvoiceLineInput Input, string ItemNumber);

    /// <summary>Was die Preise der Positionen bestimmt.</summary>
    /// <param name="PriceDate">Stichtag der Preisfindung (R-23).</param>
    /// <param name="UsesOrderCurrency">Die Rechnung trägt die Währung des Auftrags (R-46).</param>
    private sealed record LinePricing(DateOnly PriceDate, bool IsForeign, decimal Rate, bool UsesOrderCurrency);

    private async Task<List<Line>> BuildLinesAsync(
        Context context,
        InvoicingOrderHeader order,
        InvoiceCustomer? customer,
        IReadOnlyList<RentPeriodLine> periods,
        SeriesInvoiceInput? input,
        Guid? vatCodeId,
        string language,
        LinePricing pricing,
        List<string> problems,
        CancellationToken ct)
    {
        var isForeign = pricing.IsForeign;
        var rate = pricing.Rate;
        var edits = (input?.Lines ?? []).GroupBy(line => line.Key, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var manual = (input?.Lines ?? []).Where(line => !SeriesRules.IsProposedLineKey(line.Key) && line.ItemId is not null).ToList();
        var fees = context.Positions.FeesByOrder.GetValueOrDefault(order.OrderId) ?? [];

        var itemIds = periods.Select(period => period.ItemId)
            .Concat(fees.Select(fee => fee.ItemId))
            .Concat(manual.Select(line => line.ItemId!.Value))
            .Distinct()
            .ToArray();
        var itemById = new Dictionary<Guid, InvoiceItem>();
        foreach (var chunk in itemIds.Chunk(BatchSize))
        {
            foreach (var item in await items.GetManyAsync(chunk, language, ct))
            {
                itemById[item.Id] = item;
            }
        }

        // Je Periode eine Zeile. Reg. C-091: Die Perioden einer Position mit «Festpreis je Periode» bilden eine Zeile wie in
        // der Einzelrechnung (InvoiceLineProposal), weil ihr Betrag nicht von der Menge abhängt: Ein Mengenwechsel trennt
        // sie nicht, und der Betrag wird einmal gerundet, R2(Perioden × Festpreis), nicht je Teilstück (Halbmonat 0.5).
        var units = periods
            .Where(period => period.FixedPricePerPeriod is null)
            .Select(period => (IReadOnlyList<RentPeriodLine>)[period])
            .Concat(periods
                .Where(period => period.FixedPricePerPeriod is not null)
                .GroupBy(period => period.RentAccountLineId)
                .Select(group => (IReadOnlyList<RentPeriodLine>)[.. group.OrderBy(period => period.DateFrom)]));

        // Reihenfolge der Maske: nach Artikelnummer, dann nach Beginn der Periode (beim Speichern ordnet die Rechnung nach R-90).
        var lines = new List<Line>();
        InvoiceLineInput? firstRent = null;
        foreach (var unit in units.OrderBy(entry => itemById.GetValueOrDefault(entry[0].ItemId)?.Number, StringComparer.Ordinal).ThenBy(entry => entry[0].DateFrom))
        {
            var period = unit[0];
            if (!itemById.TryGetValue(period.ItemId, out var item))
            {
                problems.Add("Ein Artikel einer Mietposition ist nicht mehr vorhanden; die Position fehlt im Vorschlag.");
                continue;
            }

            var periodSum = unit.Sum(entry => entry.Period);
            var dateTo = unit.Max(entry => entry.DateTo);
            var key = SeriesRules.RentLineKey(period.RentAccountLineId, period.DateFrom, dateTo);
            var edit = edits.GetValueOrDefault(key);

            // Die Auftragsposition derselben Etappe mit demselben Artikel, gleich in welchem Status (Befund serie/B1).
            var position = period.TaskId is { } taskId ? context.Positions.ByTaskItem.GetValueOrDefault((taskId, period.ItemId)) : null;

            // R-82: mindestens die Mindestmenge des Artikels (Befund serie/B4). Die Periode trägt hier die tatsächliche
            // Menge; mit der Eingabe der Maske übernimmt sie beim Speichern die Menge der Position (Apply), wie das
            // Original (usp_INVO_SaveInvoice.sql:1005-1011).
            var quantity = SeriesRules.RentQuantity(period.Quantity, item.MinQuantity);
            decimal price;
            decimal priceForeign;
            if (period.FixedPricePerPeriod is { } fixedPrice)
            {
                // Reg. C-091 «Festpreis je Periode»: Menge 1, Stunden/Periode = Summe der Perioden, Preis = Festpreis in CHF,
                // ohne Mindestmenge und ohne Preisliste; den Fremdwährungspreis gibt der Kurs der Rechnung (RentFixedPrice).
                quantity = RentFixedPrice.Quantity;
                price = RentFixedPrice.UnitPrice(fixedPrice, periodSum, RentFixedPrice.FactorCounts(item.Kind, item.IsFlatPrice));
                priceForeign = isForeign ? CurrencyConversion.ToForeign(price, rate) : price;
            }
            else
            {
                // Preis: Auftragsposition, wenn ≠ 0, sonst Preisliste des Auftrags, sonst des Kunden (R-23).
                price = position is { UnitPrice: not 0m }
                    ? position.UnitPrice
                    : await items.FindPriceAsync(
                        new InvoicePriceRequest(item.Id, pricing.PriceDate, quantity, order.PriceListId ?? customer?.PriceListId, context.Dossier.DepartmentId),
                        ct) ?? 0m;
                priceForeign = !isForeign
                    ? price
                    : position is { UnitPrice: not 0m, UnitPriceForeign: not 0m } && pricing.UsesOrderCurrency
                        ? position.UnitPriceForeign
                        : CurrencyConversion.ToForeign(price, rate);
            }

            // R-24: Gesamtrabatt des Auftrags, wenn > 0, sonst Rabatt der Auftragsposition.
            var discount = order.DiscountPercent > 0m ? order.DiscountPercent : position?.DiscountPercent ?? 0m;

            var line = new InvoiceLineInput
            {
                Id = Guid.CreateVersion7(),
                Origin = InvoiceLineOrigin.RentAccount,
                OrderId = order.OrderId,
                OrderNumber = order.Number,
                OrderReference = order.CustomerReference,
                OrderTaskId = period.TaskId,
                // Dokumentnr. aus der Etappe, unabhängig vom Status ihrer Positionen (Original :747).
                DocumentNumber = period.TaskId is { } task ? context.Positions.TaskNumbers.GetValueOrDefault(task) : 0,
                // Bewusst ohne Auftragsposition: Die Miete wird Periode um Periode fakturiert; der Bezug ist die Mietkonto-Position.
                OrderPositionId = null,
                ItemId = item.Id,
                ItemNumber = item.Number,
                ItemName = item.Name,
                UnitNumber = item.UnitNumber,
                IsOverwritable = item.IsOverwritable,
                IsDiscountAllowed = item.IsDiscountAllowed,
                IsFlatPrice = item.IsFlatPrice,
                Kind = item.Kind,
                LedgerAccountId = item.LedgerAccountId,
                Quantity = quantity,
                Factor = periodSum,
                UnitPrice = price,
                UnitPriceForeign = priceForeign,
                DiscountPercent = discount,
                VatCodeId = vatCodeId,
                // Stichtag der Mietposition ist ihr «Datum (Von)» (R-41).
                ServiceDate = period.DateFrom,
                DateFrom = period.DateFrom,
                DateTo = dateTo,
                IsFinalInvoice = unit.Any(entry => entry.IsFinalInvoice),
                HasReturns = unit.Any(entry => entry.HasReturns),
                Periods = [.. unit.Select(entry => new InvoiceLinePeriodInput(null, order.OrderId, item.Id, entry.RentAccountLineId, entry.Period, entry.Quantity, entry.DateFrom, entry.DateTo, entry.IsFinalInvoice))],
            };
            firstRent ??= line;
            lines.Add(new Line(key, edit?.IsSelected ?? true, edit is null ? line : Apply(line, edit, isForeign, rate, rentPeriods: unit), item.Number));
        }

        // Gebühren des Auftrags (Artikelgruppe der Art 4, etwa die Versicherung) auf jeder Serienrechnung
        // (Original :913-1027, Befund serie/B2): Menge, Preis und Rabatt der Auftragsposition, Stunden/Periode,
        // Etappe und Zeitraum der ersten Mietposition, Art «Dienstleistung», damit die Gebühr mit der Periode
        // zählt (wie R-25). Ohne Auftragsposition und ohne Periode: Die Gebühr hängt meist schon an der ersten
        // Einzelrechnung (R-73) und wird Periode um Periode verrechnet.
        foreach (var fee in fees)
        {
            if (firstRent is null)
            {
                // Ohne Mietposition keine Gebühr (Original: Verbund mit der ersten Mietzeile).
                break;
            }

            if (!itemById.TryGetValue(fee.ItemId, out var item))
            {
                problems.Add("Der Artikel einer Gebühr des Auftrags ist nicht mehr vorhanden; die Gebühr fehlt im Vorschlag.");
                continue;
            }

            var key = SeriesRules.FeeLineKey(fee.PositionId);
            var edit = edits.GetValueOrDefault(key);
            var priceForeign = !isForeign
                ? fee.UnitPrice
                : fee.UnitPriceForeign != 0m && pricing.UsesOrderCurrency
                    ? fee.UnitPriceForeign
                    : CurrencyConversion.ToForeign(fee.UnitPrice, rate);
            var line = new InvoiceLineInput
            {
                Id = Guid.CreateVersion7(),
                Origin = InvoiceLineOrigin.OrderPosition,
                OrderId = order.OrderId,
                OrderNumber = order.Number,
                OrderReference = order.CustomerReference,
                OrderTaskId = firstRent.OrderTaskId,
                DocumentNumber = firstRent.DocumentNumber,
                OrderPositionId = null,
                ItemId = item.Id,
                ItemNumber = item.Number,
                ItemName = item.Name,
                UnitNumber = item.UnitNumber,
                IsOverwritable = item.IsOverwritable,
                IsDiscountAllowed = item.IsDiscountAllowed,
                IsFlatPrice = item.IsFlatPrice,
                Kind = PriceLineKind.Service,
                LedgerAccountId = item.LedgerAccountId,
                Quantity = fee.Quantity,
                Factor = firstRent.Factor,
                UnitPrice = fee.UnitPrice,
                UnitPriceForeign = priceForeign,
                DiscountPercent = fee.DiscountPercent,
                VatCodeId = vatCodeId,
                ServiceDate = firstRent.ServiceDate,
                DateFrom = firstRent.DateFrom,
                DateTo = firstRent.DateTo,
            };
            lines.Add(new Line(key, edit?.IsSelected ?? true, edit is null ? line : Apply(line, edit, isForeign, rate, rentPeriods: null), item.Number));
        }

        // Positionen von Hand (Dialog «Neue Rechnungsposition erstellen», R-27).
        foreach (var edit in manual)
        {
            if (!itemById.TryGetValue(edit.ItemId!.Value, out var item))
            {
                problems.Add("Der Artikel einer Position von Hand ist nicht vorhanden.");
                continue;
            }

            var line = new InvoiceLineInput
            {
                Id = Guid.CreateVersion7(),
                Origin = InvoiceLineOrigin.Manual,
                OrderId = order.OrderId,
                OrderNumber = order.Number,
                OrderReference = order.CustomerReference,
                ItemId = item.Id,
                ItemNumber = item.Number,
                ItemName = item.Name,
                UnitNumber = item.UnitNumber,
                IsOverwritable = item.IsOverwritable,
                IsDiscountAllowed = item.IsDiscountAllowed,
                IsFlatPrice = item.IsFlatPrice,
                Kind = item.Kind,
                LedgerAccountId = item.LedgerAccountId,
                VatCodeId = vatCodeId,
            };
            lines.Add(new Line(edit.Key, edit.IsSelected, Apply(line, edit, isForeign, rate, rentPeriods: null), item.Number));
        }

        return lines;
    }

    /// <summary>Legt die Eingaben der Maske über eine Zeile: nur die Felder, die R-83 änderbar nennt.</summary>
    /// <param name="rentPeriods">Die Perioden einer Mietzeile (eine, mit Festpreis auch mehrere), sonst <c>null</c>.</param>
    private static InvoiceLineInput Apply(InvoiceLineInput line, SeriesLineInput edit, bool isForeign, decimal rate, IReadOnlyList<RentPeriodLine>? rentPeriods)
    {
        var entered = Math.Max(0m, MoneyRounding.Round2(edit.UnitPrice));
        var foreignLeads = edit.IsPriceForeign && isForeign;
        var price = foreignLeads ? CurrencyConversion.ToHome(entered, rate) : entered;
        var priceForeign = foreignLeads ? entered : isForeign ? CurrencyConversion.ToForeign(entered, rate) : entered;
        var quantity = MoneyRounding.Round2(edit.Quantity);
        var factor = MoneyRounding.Round2(edit.Factor);
        var isRent = rentPeriods is { Count: > 0 };
        var dateFrom = isRent ? edit.DateFrom ?? line.DateFrom : line.DateFrom;
        var dateTo = isRent ? edit.DateTo ?? line.DateTo : line.DateTo;
        if (dateFrom is not null && dateTo is not null && dateTo < dateFrom)
        {
            dateTo = dateFrom;
        }

        return line with
        {
            ItemName = line.IsOverwritable && !string.IsNullOrWhiteSpace(edit.ItemName) ? edit.ItemName.Trim() : line.ItemName,
            Quantity = quantity,
            Factor = factor,
            UnitPrice = price,
            UnitPriceForeign = priceForeign,
            IsForeignPriceLeading = foreignLeads,
            DiscountPercent = Math.Clamp(MoneyRounding.Round2(edit.DiscountPercent), 0m, 100m),
            VatCodeId = edit.VatCodeId ?? line.VatCodeId,
            ServiceDate = isRent ? dateFrom : line.ServiceDate,
            DateFrom = dateFrom,
            DateTo = dateTo,
            IsFinalInvoice = isRent && edit.IsFinalInvoice,
            TextBlock = RichText.Sanitize(edit.TextBlock),
            Periods = isRent ? RentPeriodsOf(line, rentPeriods!, factor, quantity, dateFrom, dateTo, edit.IsFinalInvoice) : line.Periods,
        };
    }

    /// <summary>
    /// Die Perioden einer Mietzeile nach der Eingabe der Maske. Ohne Festpreis eine Periode mit Stunden/Periode, Menge und
    /// Zeitraum der Zeile (Original <c>usp_INVO_SaveInvoice.sql:1005-1011</c>). Mit «Festpreis je Periode» (Reg. C-091) ist
    /// die Menge der Zeile 1 (RentFixedPrice), die Perioden behalten die tatsächliche Menge: Sind Stunden/Periode und
    /// Zeitraum unverändert, bleiben die Perioden der Position, wie das Mietkonto sie geliefert hat; sonst eine Periode
    /// mit der Eingabe und dem höchsten Bestand (R-35).
    /// </summary>
    private static List<InvoiceLinePeriodInput> RentPeriodsOf(
        InvoiceLineInput line,
        IReadOnlyList<RentPeriodLine> rentPeriods,
        decimal factor,
        decimal quantity,
        DateOnly? dateFrom,
        DateOnly? dateTo,
        bool isFinalInvoice)
    {
        var first = rentPeriods[0];
        var from = first.DateFrom;
        var to = rentPeriods.Max(period => period.DateTo);
        if (first.FixedPricePerPeriod is null)
        {
            return [new InvoiceLinePeriodInput(null, line.OrderId, line.ItemId, first.RentAccountLineId, factor, quantity, dateFrom ?? from, dateTo ?? to, isFinalInvoice)];
        }

        var unchanged = rentPeriods.Count > 1
            && factor == rentPeriods.Sum(period => period.Period)
            && (dateFrom ?? from) == from
            && (dateTo ?? to) == to;
        if (unchanged)
        {
            // «Abschlussrechnung» gehört zur letzten Periode, der mit dem Mietende (R-34).
            return
            [
                .. rentPeriods.Select((period, index) => new InvoiceLinePeriodInput(
                    null,
                    line.OrderId,
                    line.ItemId,
                    period.RentAccountLineId,
                    period.Period,
                    period.Quantity,
                    period.DateFrom,
                    period.DateTo,
                    index == rentPeriods.Count - 1 && isFinalInvoice)),
            ];
        }

        return [new InvoiceLinePeriodInput(null, line.OrderId, line.ItemId, first.RentAccountLineId, factor, rentPeriods.Max(period => period.Quantity), dateFrom ?? from, dateTo ?? to, isFinalInvoice)];
    }

    // ---- Abbildung auf die Datensätze der Maske ---------------------------------------------------

    private static SeriesLineDto ToLineDto(Line line, InvoiceLineDto? calculated)
    {
        var input = line.Input;
        return new SeriesLineDto(
            line.Key,
            (int)input.Origin,
            line.IsSelected,
            input.OrderNumber,
            input.OrderReference ?? string.Empty,
            input.DocumentNumber,
            calculated?.LedgerAccountNumber ?? input.LedgerAccountNumber ?? string.Empty,
            calculated?.LedgerAccountName ?? string.Empty,
            (int)(input.Kind ?? PriceLineKind.Other),
            input.ItemId,
            line.ItemNumber,
            input.ItemName ?? string.Empty,
            input.IsOverwritable,
            input.IsDiscountAllowed,
            input.IsFlatPrice,
            input.Factor,
            input.Quantity,
            calculated?.UnitPrice ?? input.UnitPrice,
            calculated?.UnitPriceForeign ?? input.UnitPriceForeign,
            input.DiscountPercent,
            input.VatCodeId,
            calculated?.VatRatePercent,
            calculated?.NetAmount ?? 0m,
            calculated?.DiscountAmount ?? 0m,
            calculated?.VatAmount ?? 0m,
            calculated?.GrossAmount ?? 0m,
            calculated?.NetAmountForeign ?? 0m,
            calculated?.DiscountAmountForeign ?? 0m,
            calculated?.VatAmountForeign ?? 0m,
            calculated?.GrossAmountForeign ?? 0m,
            input.DateFrom,
            input.DateTo,
            input.IsFinalInvoice,
            input.HasReturns,
            input.TextBlock ?? string.Empty);
    }

    internal static SeriesAmountsDto ToAmounts(InvoiceTotalsDto totals) => new(
        totals.NetAmount,
        totals.DiscountAmount,
        totals.VatAmount,
        totals.GrossAmount,
        totals.RoundingDifference,
        totals.AdvanceAmount,
        totals.PayableAmount,
        totals.NetAmountForeign,
        totals.DiscountAmountForeign,
        totals.VatAmountForeign,
        totals.GrossAmountForeign,
        totals.AdvanceAmountForeign,
        totals.PayableAmountForeign);

    private static void AddId(HashSet<Guid> ids, Guid? id)
    {
        if (id is { } value && value != Guid.Empty)
        {
            ids.Add(value);
        }
    }
}
