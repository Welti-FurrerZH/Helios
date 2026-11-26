using FluentResults;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Users;
using MediatR;

namespace Helios.Api.Integration.Disposition;

/// <summary>
/// Adapter des Ports <see cref="IDispositionNames"/> (Disposition → Kunde, Adresse, Dossier,
/// Systemverwaltung; Entwurf Disposition 8.2, Geschäftskern-Vertrag M-4, K-2): holt Namen und
/// Kurzangaben gebündelt über MediatR (<see cref="ListCustomerOptionsByIds"/>,
/// <see cref="ListAddressOptionsByIds"/>, <see cref="GetDossierSummaries"/>,
/// <see cref="GetUserOption"/> mit <see cref="ListUserContactsByIds"/>,
/// <see cref="ListDepartmentOptions"/>), über 200 Ids in Paketen (K-6). Eine Fachregel enthält er
/// nicht.
/// </summary>
/// <remarks>
/// Der Port hat keinen Fehlerkanal. Scheitert eine Abfrage, bleiben die Namen leer, und der Adapter
/// protokolliert eine Warnung. Ein gelöschtes Dossier gilt als nicht aktiv.
/// </remarks>
internal sealed class DispositionNamesAdapter(ISender sender, ILogger<DispositionNamesAdapter> logger) : IDispositionNames
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var customers = new List<DispoCustomer>(ids.Count);
        foreach (var chunk in DispositionOrderMapping.InChunks(ids))
        {
            var found = await ReadAsync(new ListCustomerOptionsByIds(chunk), cancellationToken);
            customers.AddRange(found.Select(customer => new DispoCustomer(customer.Id, customer.Name, customer.Priority, customer.AddressId)));
        }

        return customers;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var addresses = new List<DispoAddress>(ids.Count);
        foreach (var chunk in DispositionOrderMapping.InChunks(ids))
        {
            var found = await ReadAsync(new ListAddressOptionsByIds(chunk), cancellationToken);
            addresses.AddRange(found.Select(address => new DispoAddress(address.Id, address.DisplayName, address.City)));
        }

        return addresses;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoDossier>> GetDossiersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var dossiers = new List<DispoDossier>(ids.Count);
        foreach (var chunk in DispositionOrderMapping.InChunks(ids))
        {
            var found = await ReadAsync(new GetDossierSummaries(chunk), cancellationToken);
            dossiers.AddRange(found.Select(dossier => new DispoDossier(dossier.Id, dossier.Number, dossier.IsActive && !dossier.IsDeleted)));
        }

        return dossiers;
    }

    /// <inheritdoc />
    public async Task<DispoUser?> GetUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await sender.Send(new GetUserOption(userId), cancellationToken);
        if (user.IsFailed)
        {
            Warn(nameof(GetUserOption), user.Errors);
            return null;
        }

        // Telefon und Mail stehen in den Kontaktangaben (Reg. C-051); fehlen sie, bleibt beides leer.
        var contacts = await ReadAsync(new ListUserContactsByIds([userId]), cancellationToken);
        var contact = contacts.FirstOrDefault(candidate => candidate.Id == userId);
        return new DispoUser(
            user.Value.Id,
            user.Value.DisplayName,
            user.Value.DepartmentId,
            contact?.Phone ?? string.Empty,
            contact?.Email ?? string.Empty);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken)
    {
        var departments = await ReadAsync(new ListDepartmentOptions(IncludeDeleted: true), cancellationToken);
        return departments
            .Select(department => new DispoDepartment(
                department.Id,
                department.Number,
                department.Name,
                department.IsSchedulingDepartment,
                department.IsDeleted,
                department.LegacyId))
            .ToList();
    }

    // Der Port kennt keinen Fehler: Eine gescheiterte Abfrage ergibt eine leere Liste und eine Warnung.
    private async Task<IReadOnlyList<T>> ReadAsync<T>(IRequest<Result<IReadOnlyList<T>>> request, CancellationToken cancellationToken)
    {
        var result = await sender.Send(request, cancellationToken);
        if (result.IsFailed)
        {
            Warn(request.GetType().Name, result.Errors);
            return [];
        }

        return result.Value;
    }

    private void Warn(string request, IReadOnlyList<IError> errors) =>
        logger.LogWarning(
            "Disposition: Die Abfrage {Request} ist gescheitert: {Errors}",
            request,
            string.Join("; ", errors.Select(error => error.Message)));
}
