using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Goods;

/// <summary>
/// «Neu» (R-KL-30): 1 bis 1000 neue Güter des Kunden, je mit neuer Nr. und der nächsten Etiketten-Nr. im Bereich
/// Objekt bzw. Kiste (<see cref="IGoodsNumberAllocator"/>, über dem Höchsten auch gelöschter Güter, daher frei);
/// Menge 0, sofort gespeichert. Die Nummern sind verbraucht, auch wenn der Befehl scheitert (wie im Original). Der
/// Kunde muss aktiv sein (das Original bietet nur aktive Kunden an).
/// </summary>
public sealed class CreateCustomerGoodsHandler(
    ICustomerGoodRepository goods,
    IGoodsNumberAllocator numbers,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<CreateCustomerGoods, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(CreateCustomerGoods command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.GoodsEdit);
        if (access.IsFailed)
        {
            return Result.Fail<IReadOnlyList<Guid>>(access.Errors);
        }

        if (command.Count < 1 || command.Count > CustomerStorageValues.MaxNewGoods)
        {
            return Result.Fail<IReadOnlyList<Guid>>(CustomerStorageErrors.CountInvalid());
        }

        var customer = await CustomerGoodsLoading.ActiveCustomerAsync(
            names,
            command.CustomerId,
            caption => $"Der Kunde {caption} ist nicht aktiv; für ihn lassen sich keine Güter anlegen.",
            cancellationToken).ConfigureAwait(false);
        if (customer.IsFailed)
        {
            return Result.Fail<IReadOnlyList<Guid>>(customer.Errors);
        }

        try
        {
            var uniqueNumbers = await numbers.NextUniqueNumbersAsync(command.Count, cancellationToken).ConfigureAwait(false);
            var labelNumbers = await numbers.NextLabelNumbersAsync(command.CustomerId, command.IsCrate, command.Count, cancellationToken).ConfigureAwait(false);
            if (uniqueNumbers.Count != command.Count || labelNumbers.Count != command.Count)
            {
                throw new InvalidOperationException("Der Zähler lieferte nicht die verlangte Anzahl Nummern.");
            }

            var ids = new List<Guid>(command.Count);
            for (var index = 0; index < command.Count; index++)
            {
                var good = CustomerGood.Create(command.CustomerId, uniqueNumbers[index], labelNumbers[index], command.IsCrate);
                await goods.AddAsync(good, cancellationToken).ConfigureAwait(false);
                ids.Add(good.Id.Value);
            }

            return Result.Ok<IReadOnlyList<Guid>>(ids);
        }
        catch (DomainException exception)
        {
            return Result.Fail<IReadOnlyList<Guid>>(CustomerStorageErrors.FromException(exception));
        }
    }
}

/// <summary>
/// «Speichern» (R-KL-31): Beschreibung, Bemerkungen, Eigentümer, Etiketten-Nr., Nettogewicht und Ersteinlagerung
/// jederzeit, die Menge nur ohne Lagerort (berichtigt F-KL-15). Eine geänderte Etiketten-Nr. muss beim Kunden frei
/// sein (A-KL-16; geprüft nach allen Änderungen, so gelingt auch ein Tausch zweier Nummern). Scheitert eine Zeile,
/// bleibt alles unverändert.
/// </summary>
public sealed class UpdateCustomerGoodsHandler(ICustomerGoodRepository goods, ICurrentUser currentUser)
    : ICommandHandler<UpdateCustomerGoods>
{
    public async Task<Result> Handle(UpdateCustomerGoods command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.GoodsEdit);
        if (access.IsFailed)
        {
            return access;
        }

        var loaded = await CustomerGoodsLoading
            .LoadAsync(goods, [.. command.Rows.Select(row => (row.Id, row.ExpectedVersion))], cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var changedLabels = new List<CustomerGood>();
        try
        {
            for (var index = 0; index < command.Rows.Count; index++)
            {
                var row = command.Rows[index];
                var good = loaded.Value[index];
                var previousLabel = good.LabelNumber;
                good.Update(new CustomerGoodData(
                    row.Description ?? string.Empty,
                    row.Remarks ?? string.Empty,
                    row.Owner ?? string.Empty,
                    row.LabelNumber,
                    row.Quantity,
                    row.NetWeight,
                    row.StoredSince));
                goods.Update(good);
                if (good.LabelNumber is not null && good.LabelNumber != previousLabel)
                {
                    changedLabels.Add(good);
                }
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(CustomerStorageErrors.FromException(exception));
        }

        foreach (var good in changedLabels)
        {
            var label = good.LabelNumber!.Value;
            if (await goods.LabelInUseAsync(good.CustomerId, label, good.Id, cancellationToken).ConfigureAwait(false))
            {
                return Result.Fail(CustomerStorageErrors.LabelInUse(label));
            }
        }

        return Result.Ok();
    }
}
