using FluentResults;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.Banks;

/// <summary>
/// Alle Bankverbindungen des Mandanten, sortiert nach Name und Ort
/// (Altsystem: <c>usp_COMM_GetBank</c>).
/// </summary>
public sealed record ListBanks : IQuery<IReadOnlyList<BankDto>>;

public sealed class ListBanksHandler(
    IBankRepository repository,
    ICurrencyDefinitionRepository currencies,
    ICurrentUser currentUser)
    : IQueryHandler<ListBanks, IReadOnlyList<BankDto>>
{
    public async Task<Result<IReadOnlyList<BankDto>>> Handle(ListBanks query, CancellationToken cancellationToken)
    {
        var permission = BankSupport.EnsurePermission(currentUser, BankPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var banks = await repository.ListAsync(cancellationToken);

        // Code und Bezeichnung der Währung gehören zur Anzeige der Bank; dafür braucht es
        // kein Recht auf die Maske «Währung».
        var currencyById = new Dictionary<CurrencyDefinitionId, CurrencyDefinition>();
        if (banks.Any(bank => bank.CurrencyId is not null))
        {
            foreach (var currency in await currencies.ListAsync(cancellationToken))
            {
                currencyById[currency.Id] = currency;
            }
        }

        IReadOnlyList<BankDto> result = banks
            .OrderBy(bank => bank.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(bank => bank.City, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(bank => bank.Id.Value)
            .Select(bank => bank.ToDto(
                bank.CurrencyId is { } currencyId ? currencyById.GetValueOrDefault(currencyId) : null))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Bankverbindung.</summary>
public sealed record GetBank(Guid Id) : IQuery<BankDto>;

public sealed class GetBankHandler(
    IBankRepository repository,
    ICurrencyDefinitionRepository currencies,
    ICurrentUser currentUser)
    : IQueryHandler<GetBank, BankDto>
{
    public async Task<Result<BankDto>> Handle(GetBank query, CancellationToken cancellationToken)
    {
        var permission = BankSupport.EnsurePermission(currentUser, BankPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var bank = await repository.GetByIdAsync(BankId.From(query.Id), cancellationToken);
        if (bank is null)
        {
            return Result.Fail<BankDto>(BankSupport.BankNotFound(query.Id));
        }

        var currency = bank.CurrencyId is { } currencyId
            ? await currencies.GetByIdAsync(currencyId, cancellationToken)
            : null;

        return Result.Ok(bank.ToDto(currency));
    }
}
