using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Rental.Transfers;

/// <summary>
/// R-60: Kunden mit offenen Mietpositionen. Die Lesesicht liefert Kunde und Zahl (ein Teilindex, gekappt), die
/// Namen und Kundenadressen kommen über <see cref="IWarehouseNames"/> (je ein gebündelter Aufruf); Suche,
/// Sortierung nach Name und Blättern geschehen hier, weil der Name nicht im Lager steht. Der Name zeigt wie im
/// Original die Kundenadresse (Name, Vorname, Strasse, PLZ, Ort). Original: nur aktive Kunden mit irgendeiner
/// Auftragsposition eines Mietartikels, auch längst zurückgegebener; der Nachbau zeigt auch inaktive Kunden mit
/// offenen Mietpositionen, damit diese umziehbar bleiben.
/// </summary>
public sealed class ListRentTransferCustomersHandler(IRentTransferReadStore store, IWarehouseNames names, ICurrentUser currentUser)
    : IQueryHandler<ListRentTransferCustomers, PagedResult<RentTransferCustomerDto>>
{
    /// <summary>Name eines Kunden, den der Kundenstamm nicht (mehr) kennt; seine Positionen bleiben sichtbar.</summary>
    public const string UnknownCustomerName = "(unbekannter Kunde)";

    public async Task<Result<PagedResult<RentTransferCustomerDto>>> Handle(ListRentTransferCustomers query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.TransferView);
        if (access.IsFailed)
        {
            return Result.Fail<PagedResult<RentTransferCustomerDto>>(access.Errors);
        }

        var ports = RentTransferRules.EnsurePorts(names, null, null);
        if (ports.IsFailed)
        {
            return Result.Fail<PagedResult<RentTransferCustomerDto>>(ports.Errors);
        }

        var counts = await store.ListCustomersAsync(cancellationToken);
        var customers = new Dictionary<Guid, WarehouseCustomer>();
        if (counts.Count > 0)
        {
            foreach (var customer in await names.GetCustomersAsync([.. counts.Select(count => count.CustomerId).Distinct()], cancellationToken))
            {
                customers[customer.Id] = customer;
            }
        }

        var addressIds = customers.Values
            .Where(customer => !customer.IsDeleted)
            .Select(customer => customer.AddressId)
            .OfType<Guid>()
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();
        var addresses = new Dictionary<Guid, WarehouseAddress>();
        if (addressIds.Count > 0)
        {
            foreach (var address in await names.GetAddressesAsync(addressIds, cancellationToken))
            {
                addresses[address.Id] = address;
            }
        }

        var term = query.Search?.Trim() ?? string.Empty;
        var rows = counts
            .Select(count => customers.TryGetValue(count.CustomerId, out var customer)
                ? customer.IsDeleted
                    ? null
                    : new RentTransferCustomerDto(
                        customer.Id,
                        customer.Number,
                        RentTransferRules.CustomerLine(customer, customer.AddressId is { } addressId ? addresses.GetValueOrDefault(addressId) : null),
                        count.OpenLineCount)
                : new RentTransferCustomerDto(count.CustomerId, 0, UnknownCustomerName, count.OpenLineCount))
            .OfType<RentTransferCustomerDto>()
            .Where(row => Matches(row, term))
            .OrderBy(row => row.Name, RentTransferRules.NameComparer)
            .ThenBy(row => row.Number)
            .ThenBy(row => row.CustomerId)
            .ToList();

        var items = rows.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList();
        return Result.Ok(PagedResult<RentTransferCustomerDto>.Create(items, query.Page, query.PageSize, rows.Count));
    }

    /// <summary>Suche nach Name oder Nummer (Teil), ohne Gross- und Kleinschreibung.</summary>
    internal static bool Matches(RentTransferCustomerDto row, string term) =>
        term.Length == 0
        || RentTransferRules.ContainsText(row.Name, term)
        || (row.Number > 0 && row.Number.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.Ordinal));
}

/// <summary>
/// R-61: Quell-Dossiers = Dossiers der offenen Mietpositionen im Mietkonto des Kunden, nach Nummer absteigend.
/// Original: Dossiers, deren Dossier-Kunde der gewählte ist, auch mit längst zurückgegebenen Positionen.
/// Gelöschte oder unbekannte Dossiers fehlen; gesperrte erscheinen (die Quelle darf gesperrt sein).
/// </summary>
public sealed class ListRentTransferSourcesHandler(IRentTransferReadStore store, IWarehouseNames names, ICurrentUser currentUser)
    : IQueryHandler<ListRentTransferSources, IReadOnlyList<RentTransferDossierDto>>
{
    public async Task<Result<IReadOnlyList<RentTransferDossierDto>>> Handle(ListRentTransferSources query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.TransferView);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<RentTransferDossierDto>>(access.Errors);
        }

        var ports = RentTransferRules.EnsurePorts(names, null, null);
        if (ports.IsFailed)
        {
            return Result.Fail<IReadOnlyList<RentTransferDossierDto>>(ports.Errors);
        }

        var counts = await store.ListSourceDossiersAsync(query.CustomerId, cancellationToken);
        if (counts.Count == 0)
        {
            return Result.Ok<IReadOnlyList<RentTransferDossierDto>>([]);
        }

        var openLines = counts.GroupBy(count => count.DossierId).ToDictionary(group => group.Key, group => group.Sum(count => count.OpenLineCount));
        var dossiers = (await names.GetDossiersAsync([.. openLines.Keys], cancellationToken))
            .Where(dossier => !dossier.IsDeleted && openLines.ContainsKey(dossier.Id))
            .DistinctBy(dossier => dossier.Id)
            .ToList();
        var rows = await RentTransferDossierRows.BuildAsync(
            dossiers,
            dossier => dossier.IsLocked || !dossier.IsActive,
            dossier => openLines[dossier.Id],
            names,
            cancellationToken);
        return Result.Ok<IReadOnlyList<RentTransferDossierDto>>(
            [.. rows.OrderByDescending(row => row.Number ?? long.MinValue).ThenBy(row => row.Name, RentTransferRules.NameComparer).ThenBy(row => row.DossierId)]);
    }
}

/// <summary>
/// R-62: offene Dossiers desselben Bereichs wie die Quelle, ohne die Quelle (Suche des Dossiers, Nummer
/// absteigend). Die Suche filtert nur «offen»: inaktive und gesperrte erscheinen gekennzeichnet und werden
/// beim Transfer abgelehnt. Steht die Quelle auf der Seite, fällt sie weg und die Gesamtzahl sinkt um eins.
/// </summary>
public sealed class ListRentTransferTargetsHandler(IWarehouseNames names, IRentDossierDirectory dossiers, ICurrentUser currentUser)
    : IQueryHandler<ListRentTransferTargets, PagedResult<RentTransferDossierDto>>
{
    public async Task<Result<PagedResult<RentTransferDossierDto>>> Handle(ListRentTransferTargets query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.TransferView);
        if (access.IsFailed)
        {
            return Result.Fail<PagedResult<RentTransferDossierDto>>(access.Errors);
        }

        var ports = RentTransferRules.EnsurePorts(names, null, dossiers);
        if (ports.IsFailed)
        {
            return Result.Fail<PagedResult<RentTransferDossierDto>>(ports.Errors);
        }

        var source = (await names.GetDossiersAsync([query.SourceDossierId], cancellationToken))
            .FirstOrDefault(dossier => dossier.Id == query.SourceDossierId && !dossier.IsDeleted);
        if (source is null)
        {
            return Result.Fail<PagedResult<RentTransferDossierDto>>(RentTransferRules.SourceNotFound());
        }

        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var page = await dossiers.SearchOpenAsync(search, source.DepartmentId, query.Page, query.PageSize, cancellationToken);
        var targets = page.Items
            .Where(dossier => dossier.Id != source.Id && !dossier.IsDeleted && dossier.DepartmentId == source.DepartmentId)
            .DistinctBy(dossier => dossier.Id)
            .ToList();
        var rows = await RentTransferDossierRows.BuildAsync(targets, RentTransferRules.IsLockedTarget, _ => 0, names, cancellationToken);
        var total = Math.Max(0, page.TotalCount - (page.Items.Count - targets.Count));
        return Result.Ok(PagedResult<RentTransferDossierDto>.Create(rows, query.Page, query.PageSize, total));
    }
}

/// <summary>Stand eines Transfers (auch eines unterbrochenen; gelöschte, d. h. ersetzte, sind nicht gefunden).</summary>
public sealed class GetRentTransferHandler(IRentTransferRepository transfers, ICurrentUser currentUser)
    : IQueryHandler<GetRentTransfer, RentTransferDto>
{
    public async Task<Result<RentTransferDto>> Handle(GetRentTransfer query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.TransferView);
        if (access.IsFailed)
        {
            return Result.Fail<RentTransferDto>(access.Errors);
        }

        var transfer = await transfers.GetWithStepsAsync(RentTransferId.From(query.TransferId), cancellationToken);
        return transfer is null || transfer.IsDeleted
            ? Result.Fail<RentTransferDto>(RentalErrors.TransferNotFound(query.TransferId))
            : Result.Ok(RentTransferRules.ToDto(transfer));
    }
}

/// <summary>Zeilen der Dossier-Listen mit Sachbearbeiter und Kunde (je ein Aufruf über die Ids der Seite).</summary>
internal static class RentTransferDossierRows
{
    public static async Task<IReadOnlyList<RentTransferDossierDto>> BuildAsync(
        IReadOnlyList<WarehouseDossier> dossiers,
        Func<WarehouseDossier, bool> isLocked,
        Func<WarehouseDossier, int> openLineCount,
        IWarehouseNames names,
        CancellationToken cancellationToken)
    {
        if (dossiers.Count == 0)
        {
            return [];
        }

        var userIds = dossiers.Select(dossier => dossier.ResponsibleUserId).OfType<Guid>().Where(id => id != Guid.Empty).Distinct().ToList();
        var customerIds = dossiers.Select(dossier => dossier.CustomerId).OfType<Guid>().Where(id => id != Guid.Empty).Distinct().ToList();
        var users = new Dictionary<Guid, string>();
        if (userIds.Count > 0)
        {
            foreach (var user in await names.GetUsersAsync(userIds, cancellationToken))
            {
                users[user.Id] = user.DisplayName;
            }
        }

        var customers = new Dictionary<Guid, string>();
        if (customerIds.Count > 0)
        {
            foreach (var customer in await names.GetCustomersAsync(customerIds, cancellationToken))
            {
                customers[customer.Id] = customer.Name;
            }
        }

        return [.. dossiers.Select(dossier => new RentTransferDossierDto(
            dossier.Id,
            dossier.Number,
            dossier.Name1,
            dossier.ResponsibleUserId is { } userId && users.TryGetValue(userId, out var userName) ? userName : string.Empty,
            dossier.CustomerId,
            dossier.CustomerId is { } customerId && customers.TryGetValue(customerId, out var customerName) ? customerName : string.Empty,
            isLocked(dossier),
            openLineCount(dossier)))];
    }
}
