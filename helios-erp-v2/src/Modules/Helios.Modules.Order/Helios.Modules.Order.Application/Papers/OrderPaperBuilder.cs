using FluentResults;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Papers;

/// <summary>Das PDF eines Auftragspapiers.</summary>
/// <param name="Content">Die Bytes der PDF-Datei.</param>
/// <param name="FileName">Vorgeschlagener Dateiname.</param>
/// <param name="PageCount">Anzahl Seiten.</param>
/// <param name="Warnings">Hinweise: was nicht angeschlossen war oder fehlte, was der Druck geändert hat.</param>
/// <param name="Unresolved">Platzhalter der Texte, die sich nicht ersetzen liessen.</param>
public sealed record OrderPaperPdf(byte[] Content, string FileName, int PageCount, IReadOnlyList<string> Warnings, IReadOnlyList<string> Unresolved);

/// <summary>
/// Erzeugt ein Auftragspapier als PDF (Kette nach <c>docs/druck/druckgrundlage.md</c>): Daten lesen
/// (<see cref="OrderPaperSourceLoader"/>) → <see cref="OrderPaperFactory"/> → Drucklayout des
/// Bereichs (<see cref="IOrderPrintLayoutSource"/>, <c>ApplyTo</c>) → <see cref="IPdfRenderer"/>.
/// Prüft keine Rechte und ändert nichts: Das tun der Befehl <see cref="BuildOrderPaper"/> bzw. die
/// Abnehmer (Agentur, Masken «Auftragsscheine drucken»).
/// </summary>
public interface IOrderPaperBuilder
{
    /// <summary>Erzeugt das PDF; zu Papieren je Etappe gehört <paramref name="task"/>.</summary>
    Task<Result<(OrderPaperPdf Pdf, OrderPaperSource Source)>> BuildAsync(OrderEntry order, OrderTask? task, OrderPaperKind kind, CancellationToken cancellationToken);
}

/// <summary>Umsetzung von <see cref="IOrderPaperBuilder"/>.</summary>
public sealed class OrderPaperBuilder(
    OrderPaperSourceLoader loader,
    IOrderPrintLayoutSource layouts,
    IPdfRenderer renderer) : IOrderPaperBuilder
{
    /// <summary>Regelname: Das Dokument lässt sich nicht darstellen.</summary>
    public const string NotPrintableRule = "order.paper.not_printable";

    /// <inheritdoc />
    public async Task<Result<(OrderPaperPdf Pdf, OrderPaperSource Source)>> BuildAsync(OrderEntry order, OrderTask? task, OrderPaperKind kind, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        var loaded = await loader.LoadAsync(order, task, kind, cancellationToken).ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return Result.Fail<(OrderPaperPdf, OrderPaperSource)>(loaded.Errors);
        }

        var (source, warnings) = loaded.Value;
        var paper = OrderPaperFactory.Build(source);
        var document = paper.Document;

        var layout = await layouts.GetAsync(order.DepartmentId, cancellationToken).ConfigureAwait(false);
        if (layout.IsFailed)
        {
            return Result.Fail<(OrderPaperPdf, OrderPaperSource)>(layout.Errors);
        }

        if (layout.Value is { } effective)
        {
            document = effective.ApplyTo(document);
        }
        else
        {
            warnings.Add("Das Drucklayout ist nicht angeschlossen; das Papier hat keinen Briefkopf.");
        }

        if (paper.Unresolved.Count > 0)
        {
            warnings.Add("Nicht ersetzte Platzhalter in den Texten: " + string.Join(", ", paper.Unresolved.Select(name => $"[[{name}]]")) + ".");
        }

        RenderedPdf pdf;
        try
        {
            pdf = await renderer.RenderAsync(document, cancellationToken).ConfigureAwait(false);
        }
        catch (PrintDocumentException exception)
        {
            var error = new BusinessRuleError($"Das PDF lässt sich nicht erstellen: {exception.Message}");
            error.WithMetadata(BusinessRuleError.RuleMetadataKey, NotPrintableRule);
            return Result.Fail<(OrderPaperPdf, OrderPaperSource)>(error);
        }

        return Result.Ok((new OrderPaperPdf(pdf.Content, paper.FileName, pdf.PageCount, warnings, paper.Unresolved), source));
    }
}

/// <summary>
/// Liest alles, was ein Papier zeigt: Etappe(n) mit Positionen, Adressen und Zuteilungen,
/// Verkehrsträger, Namen aus den anderen Modulen, Dossier- und Referenznummer und für die
/// Auftragsbestätigung die Beträge (<see cref="OrderRecalculation.Summarize"/>, MwSt. über
/// <see cref="IOrderVatRates"/> und <see cref="VatCalculator"/>; nichts wird neu gerechnet).
/// </summary>
public sealed class OrderPaperSourceLoader(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IOrderTaskAssignmentRepository assignments,
    IOrderCarrierRepository carriers,
    IOrderPaperDirectory directory,
    IDossierDirectory dossiers,
    ICustomerDirectory customers,
    ICurrencyRates currencyRates,
    IOrderVatRates vatRates,
    PricingOptions options,
    IDateTimeProvider clock)
{
    private static readonly IReadOnlyDictionary<Guid, decimal?> _noRates = new Dictionary<Guid, decimal?>();

    /// <summary>Liest die Daten des Papiers und die Hinweise dazu.</summary>
    public async Task<Result<(OrderPaperSource Source, List<string> Warnings)>> LoadAsync(
        OrderEntry order,
        OrderTask? task,
        OrderPaperKind kind,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        var warnings = new List<string>();
        var language = OrderLanguages.Normalize(order.Language);

        // Etappen mit ihren Unterzeilen.
        List<OrderPaperTaskSource> taskSources;
        OrderPaperAmounts? amounts = null;
        if (OrderPaperKinds.IsTaskPaper(kind))
        {
            ArgumentNullException.ThrowIfNull(task);
            var taskPositions = (await positions.ListByTaskAsync(task.Id, cancellationToken).ConfigureAwait(false)).Where(position => !position.IsDeleted).ToList();
            var taskAddresses = (await addresses.ListByTaskAsync(task.Id, cancellationToken).ConfigureAwait(false)).Where(address => !address.IsDeleted).ToList();
            List<OrderTaskAssignment> taskAssignments = kind == OrderPaperKind.OrderSlip
                ? (await assignments.ListByTaskAsync(task.Id, cancellationToken).ConfigureAwait(false)).Where(assignment => !assignment.IsDeleted).ToList()
                : [];
            taskSources = [new OrderPaperTaskSource(task, taskPositions, taskAddresses, taskAssignments)];
        }
        else
        {
            var inputs = await OrderCalculationInputs.LoadAsync(tasks, positions, order.Id, OrderRecalculationChanges.None, cancellationToken).ConfigureAwait(false);
            var taskIds = inputs.Tasks.Select(entry => entry.Id).ToList();
            IReadOnlyList<OrderTaskAddress> allAddresses = taskIds.Count == 0
                ? []
                : await addresses.ListByTasksAsync(taskIds, cancellationToken).ConfigureAwait(false);
            taskSources = inputs.Tasks
                .Select(entry => new OrderPaperTaskSource(
                    entry,
                    inputs.Positions.Where(position => position.TaskId == entry.Id).ToList(),
                    allAddresses.Where(address => address.TaskId == entry.Id && !address.IsDeleted).ToList(),
                    []))
                .ToList();

            var amountsResult = await LoadAmountsAsync(order, inputs, warnings, cancellationToken).ConfigureAwait(false);
            if (amountsResult.IsFailed)
            {
                return Result.Fail<(OrderPaperSource, List<string>)>(amountsResult.Errors);
            }

            amounts = amountsResult.Value;
        }

        var orderCarriers = (await carriers.ListByOrderAsync(order.Id, cancellationToken).ConfigureAwait(false)).Where(carrier => !carrier.IsDeleted).ToList();

        // Debitor und Adresse im Adressfenster (Original: ohne Kundenadresse die Adresse des Kunden, P/usp_ORDE_GetOrder.sql:136).
        CustomerReference? customer = null;
        if (order.CustomerId is { } customerId && customers.IsAvailable)
        {
            customer = await customers.GetAsync(customerId, cancellationToken).ConfigureAwait(false);
        }

        var recipientAddressId = order.CustomerAddressId ?? customer?.AddressId;

        var names = await LoadNamesAsync(order, recipientAddressId, taskSources, orderCarriers, language, cancellationToken).ConfigureAwait(false);
        if (names.IsFailed)
        {
            return Result.Fail<(OrderPaperSource, List<string>)>(names.Errors);
        }

        if (!directory.IsAvailable)
        {
            warnings.Add("Adressen, Benutzer und Ressourcen sind nicht angeschlossen; Namen und Anschriften fehlen auf dem Papier.");
        }

        string? dossierNumber = null;
        if (order.DossierId is { } dossierId && dossiers.IsAvailable)
        {
            var dossier = await dossiers.GetAsync(dossierId, cancellationToken).ConfigureAwait(false);
            dossierNumber = dossier is null ? null : OrderPaperFormat.DossierNumber(dossier.Number);
        }

        int? sourceOrderNumber = null;
        if (order.SourceOrderId is { } sourceOrderId)
        {
            sourceOrderNumber = (await orders.GetByIdAsync(sourceOrderId, cancellationToken).ConfigureAwait(false))?.Number;
        }

        var homeCurrency = await currencyRates.GetBaseCurrencyAsync(cancellationToken).ConfigureAwait(false);
        string? foreignCurrency = null;
        if (kind == OrderPaperKind.Confirmation && order.CurrencyId is { } currencyId)
        {
            var rate = await currencyRates.GetRateAsync(currencyId, order.OrderDate, cancellationToken).ConfigureAwait(false);
            foreignCurrency = rate.IsoCode;
        }

        var source = new OrderPaperSource
        {
            Kind = kind,
            Order = order,
            Tasks = taskSources,
            Carriers = orderCarriers,
            Names = names.Value,
            RecipientAddressId = recipientAddressId,
            CustomerName = customer?.Name,
            DossierNumber = dossierNumber,
            SourceOrderNumber = sourceOrderNumber,
            Amounts = amounts,
            HomeCurrencyCode = string.IsNullOrWhiteSpace(homeCurrency.IsoCode) ? "CHF" : homeCurrency.IsoCode,
            ForeignCurrencyCode = foreignCurrency,
            PrintedOn = clock.Today,
        };
        return Result.Ok((source, warnings));
    }

    private async Task<Result<OrderPaperAmounts>> LoadAmountsAsync(OrderEntry order, OrderCalculationInputs inputs, List<string> warnings, CancellationToken cancellationToken)
    {
        var home = await currencyRates.GetBaseCurrencyAsync(cancellationToken).ConfigureAwait(false);
        var terms = OrderPricingTerms.Of(order);
        var (header, lines, prices) = OrderRecalculation.Summarize(terms, OrderPricingMapping.HomeCurrencyIsChf(home), inputs.Positions, inputs.IsOptionTask, options);
        var rates = await vatRates.GetRatesOnAsync(order.OrderDate, cancellationToken).ConfigureAwait(false);
        if (rates.IsFailed)
        {
            return Result.Fail<OrderPaperAmounts>(rates.Errors);
        }

        var vat = VatCalculator.Calculate(header, prices, lines, rates.ValueOrDefault ?? _noRates, options);
        if (!vatRates.IsAvailable && inputs.Positions.Count > 0 && !order.HasForeignCurrency)
        {
            warnings.Add("Die MwSt.-Sätze sind nicht angeschlossen; die MwSt. ist nicht ausgewiesen.");
        }
        else if (vat.VatCodesWithoutRate.Count > 0 || vat.LinesWithoutVatCode > 0)
        {
            warnings.Add("Nicht alle Positionen haben am Auftragsdatum einen MwSt.-Satz; sie sind ohne MwSt. gerechnet.");
        }

        return Result.Ok(new OrderPaperAmounts(prices, vat));
    }

    private async Task<Result<OrderPaperNames>> LoadNamesAsync(
        OrderEntry order,
        Guid? recipientAddressId,
        IReadOnlyList<OrderPaperTaskSource> taskSources,
        IReadOnlyList<OrderCarrier> orderCarriers,
        string language,
        CancellationToken cancellationToken)
    {
        if (!directory.IsAvailable)
        {
            return Result.Ok(OrderPaperNames.Empty);
        }

        Guid[] addressIds = recipientAddressId is { } recipient ? [recipient] : [];
        var foundAddresses = addressIds.Length == 0
            ? Result.Ok<IReadOnlyList<OrderPaperAddress>>([])
            : await directory.GetAddressesAsync(addressIds, cancellationToken).ConfigureAwait(false);
        if (foundAddresses.IsFailed)
        {
            return Result.Fail<OrderPaperNames>(foundAddresses.Errors);
        }

        var countryIds = foundAddresses.Value.Select(address => address.CountryId)
            .Concat(taskSources.SelectMany(task => task.Addresses).Select(address => address.CountryId))
            .OfType<Guid>()
            .Distinct()
            .ToList();
        var countries = countryIds.Count == 0
            ? Result.Ok<IReadOnlyList<OrderPaperCountry>>([])
            : await directory.GetCountriesAsync(countryIds, language, cancellationToken).ConfigureAwait(false);
        if (countries.IsFailed)
        {
            return Result.Fail<OrderPaperNames>(countries.Errors);
        }

        var userIds = new[] { order.ResponsibleUserId, order.ExternalUserId }.OfType<Guid>().Distinct().ToList();
        var users = userIds.Count == 0
            ? Result.Ok<IReadOnlyList<OrderPaperPerson>>([])
            : await directory.GetUsersAsync(userIds, cancellationToken).ConfigureAwait(false);
        if (users.IsFailed)
        {
            return Result.Fail<OrderPaperNames>(users.Errors);
        }

        var typeTexts = new Dictionary<int, IReadOnlyDictionary<int, string>>();
        foreach (var group in new[] { OrderTypeGroups.TaskInsurance, OrderTypeGroups.CarrierType })
        {
            var needed = group == OrderTypeGroups.CarrierType
                ? orderCarriers.Any(carrier => carrier.CarrierTypeNumber > 0)
                : taskSources.Any(task => task.Task.InsuranceNumber > 0);
            if (!needed)
            {
                continue;
            }

            var texts = await directory.GetTypeTextsAsync(group, language, cancellationToken).ConfigureAwait(false);
            if (texts.IsFailed)
            {
                return Result.Fail<OrderPaperNames>(texts.Errors);
            }

            typeTexts[group] = texts.Value;
        }

        var assigned = taskSources.SelectMany(task => task.Assignments).ToList();
        var resourceKeys = assigned.Select(assignment => new OrderPaperResourceKey(assignment.ResourceKind, assignment.ResourceId)).Distinct().ToList();
        var resources = resourceKeys.Count == 0
            ? Result.Ok<IReadOnlyList<OrderPaperResource>>([])
            : await directory.GetResourcesAsync(resourceKeys, cancellationToken).ConfigureAwait(false);
        if (resources.IsFailed)
        {
            return Result.Fail<OrderPaperNames>(resources.Errors);
        }

        var functionIds = assigned.Select(assignment => assignment.FunctionId).OfType<Guid>().Distinct().ToList();
        var functions = functionIds.Count == 0
            ? Result.Ok<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>())
            : await directory.GetFunctionNamesAsync(functionIds, cancellationToken).ConfigureAwait(false);
        if (functions.IsFailed)
        {
            return Result.Fail<OrderPaperNames>(functions.Errors);
        }

        return Result.Ok(new OrderPaperNames
        {
            Addresses = Unique(foundAddresses.Value, address => address.Id),
            Countries = Unique(countries.Value, country => country.Id),
            Users = Unique(users.Value, person => person.Id),
            TypeTexts = typeTexts,
            Resources = resources.Value
                .GroupBy(resource => new OrderPaperResourceKey(resource.Kind, resource.Id))
                .ToDictionary(group => group.Key, group => group.First().Name),
            Functions = functions.Value,
        });
    }

    private static Dictionary<Guid, T> Unique<T>(IEnumerable<T> items, Func<T, Guid> key)
    {
        var result = new Dictionary<Guid, T>();
        foreach (var item in items)
        {
            result.TryAdd(key(item), item);
        }

        return result;
    }
}
