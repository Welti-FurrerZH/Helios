using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Integration.WmsPrint;

// Angebot des Auftrags an den Druck des WMS (Teil 2, Paket OD, Port P-WD1 «IWmsTaskPaperSource»). Ohne Route, nur über
// ISender (Adapter WmsTaskPaperSourceAdapter im Host); darum nur eine Anmeldung (Vertrag M-9). Liest ausschliesslich
// und liefert die Felder, die usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS für die Vorlage MaterialscheinWMS.lst liest.

/// <summary>Angaben eines Auftrags und einer seiner Etappen für den Lieferschein WMS.</summary>
public sealed record GetWmsTaskPaperFacts(Guid OrderId, Guid TaskId) : IQuery<WmsTaskPaperFactsDto>;

/// <summary>Felder wie P-WD1 <c>WmsTaskPaperFacts</c>.</summary>
/// <param name="OrderingPartyName">Name und Vorname der Auftragsadresse (sonst der Adresse des Kunden), sonst Name des Kunden.</param>
/// <param name="ResponsiblePhone">E-Mail des Sachbearbeiters, ohne E-Mail sein Telefon (Original seit 17.03.2023).</param>
public sealed record WmsTaskPaperFactsDto(
    Guid OrderId,
    int OrderNumber,
    string OrderTitle,
    long? DossierNumber,
    Guid DepartmentId,
    Guid? CustomerId,
    string CustomerLanguage,
    string OrderingPartyName,
    string ResponsibleName,
    string ResponsiblePhone,
    string ContactName,
    string ContactPhone,
    Guid TaskId,
    int TaskNumber,
    string TaskName,
    DateOnly? DateFrom,
    DateOnly? DateTo,
    TimeOnly? DepotTimeFrom,
    TimeOnly? CustomerTimeFrom,
    string DateTimeText,
    bool IsShownInScheduling,
    string RemarkRichText,
    string Instruction,
    IReadOnlyList<WmsPaperAddressDto> Addresses);

/// <summary>Adresse der Etappe: Art, PLZ, Ort, Strasse (die Felder der Vorlage).</summary>
public sealed record WmsPaperAddressDto(int Kind, string PostalCode, string City, string Street);

/// <summary>Auftrag und Etappe sind Pflicht.</summary>
public sealed class GetWmsTaskPaperFactsValidator : AbstractValidator<GetWmsTaskPaperFacts>
{
    /// <summary>Regeln.</summary>
    public GetWmsTaskPaperFactsValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
        RuleFor(query => query.TaskId).NotEmpty();
    }
}

/// <summary>
/// Liest Auftrag, Etappe und ihre Adressen (nicht gelöscht, in ihrer Reihenfolge), die Dossiernummer, den Sachbearbeiter
/// und die Auftragsadresse über die Verzeichnisse der Papiere. Fehlt ein Verzeichnis, bleiben dessen Felder leer.
/// </summary>
public sealed class GetWmsTaskPaperFactsHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderTaskAddressRepository addresses,
    IOrderPaperDirectory directory,
    IDossierDirectory dossiers,
    ICustomerDirectory customers,
    ICurrentUser currentUser)
    : IQueryHandler<GetWmsTaskPaperFacts, WmsTaskPaperFactsDto>
{
    /// <inheritdoc />
    public async Task<Result<WmsTaskPaperFactsDto>> Handle(GetWmsTaskPaperFacts request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var order = await orders.GetByIdAsync(OrderEntryId.From(request.OrderId), cancellationToken).ConfigureAwait(false);
        if (order is null || order.IsDeleted)
        {
            return Result.Fail<WmsTaskPaperFactsDto>(OrderSupport.OrderNotFound(request.OrderId));
        }

        var task = await tasks.GetByIdAsync(OrderTaskId.From(request.TaskId), cancellationToken).ConfigureAwait(false);
        if (task is null || task.IsDeleted || task.OrderId != order.Id)
        {
            return Result.Fail<WmsTaskPaperFactsDto>(OrderTaskSupport.TaskNotFound(request.TaskId));
        }

        var taskAddresses = (await addresses.ListByTaskAsync(task.Id, cancellationToken).ConfigureAwait(false))
            .Where(address => !address.IsDeleted)
            .OrderBy(address => address.SortOrder)
            .Select(address => new WmsPaperAddressDto(address.Kind, Clean(address.Zip), Clean(address.City), Clean(address.Street)))
            .ToList();

        long? dossierNumber = null;
        if (order.DossierId is { } dossierId && dossiers.IsAvailable)
        {
            dossierNumber = (await dossiers.GetAsync(dossierId, cancellationToken).ConfigureAwait(false))?.Number;
        }

        var customer = order.CustomerId is { } customerId && customers.IsAvailable
            ? await customers.GetAsync(customerId, cancellationToken).ConfigureAwait(false)
            : null;
        var orderingParty = await OrderingPartyAsync(order.CustomerAddressId ?? customer?.AddressId, cancellationToken).ConfigureAwait(false);
        if (orderingParty.Length == 0)
        {
            orderingParty = Clean(customer?.Name);
        }

        var (responsibleName, responsiblePhone) = await ResponsibleAsync(order.ResponsibleUserId, cancellationToken).ConfigureAwait(false);

        return Result.Ok(new WmsTaskPaperFactsDto(
            order.Id.Value,
            order.Number,
            Clean(order.Title),
            dossierNumber,
            order.DepartmentId,
            order.CustomerId,
            Language(order.Language),
            orderingParty,
            responsibleName,
            responsiblePhone,
            Clean(order.Contact1),
            Clean(order.Phone1),
            task.Id.Value,
            task.Number,
            Clean(task.Name),
            task.DateFrom,
            task.DateTo,
            task.DepotTimeFrom,
            task.CustomerTimeFrom,
            Clean(task.DateTimeText),
            task.ShowInScheduling,
            task.Freight ?? string.Empty,
            Clean(task.Instructions),
            taskAddresses));
    }

    /// <summary>«Auftraggeber»: Name und Vorname der Adresse (Original <c>strName + ' ' + strFirstName</c>).</summary>
    private async Task<string> OrderingPartyAsync(Guid? addressId, CancellationToken cancellationToken)
    {
        if (addressId is not { } id || !directory.IsAvailable)
        {
            return string.Empty;
        }

        var found = await directory.GetAddressesAsync([id], cancellationToken).ConfigureAwait(false);
        var address = found.IsSuccess ? found.Value.FirstOrDefault(entry => entry.Id == id) : null;
        return address is null ? string.Empty : JoinWords(address.Name, address.FirstName);
    }

    /// <summary>Sachbearbeiter: Name; E-Mail, ohne E-Mail Telefon.</summary>
    private async Task<(string Name, string Phone)> ResponsibleAsync(Guid? userId, CancellationToken cancellationToken)
    {
        if (userId is not { } id || !directory.IsAvailable)
        {
            return (string.Empty, string.Empty);
        }

        var found = await directory.GetUsersAsync([id], cancellationToken).ConfigureAwait(false);
        var person = found.IsSuccess ? found.Value.FirstOrDefault(entry => entry.Id == id) : null;
        if (person is null)
        {
            return (string.Empty, string.Empty);
        }

        var email = Clean(person.Email);
        return (Clean(person.DisplayName), email.Length > 0 ? email : Clean(person.Phone));
    }

    private static string Language(string? language)
    {
        var value = (language ?? string.Empty).Trim().ToLowerInvariant();
        return OrderLanguages.All.Contains(value) ? value : OrderLanguages.Default;
    }

    private static string Clean(string? value) => value?.Trim() ?? string.Empty;

    private static string JoinWords(params string?[] parts) =>
        string.Join(' ', parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));
}
