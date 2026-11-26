using FluentResults;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.Currencies;

/// <summary>
/// Alle Währungen des Mandanten mit ihren aktiven Kursperioden, sortiert nach
/// Bezeichnung (Altsystem: <c>usp_COMM_GetCurrency</c>).
/// </summary>
/// <param name="RateDate">Stichtag für <see cref="CurrencyDto.CurrentRate"/>; ohne Angabe heute.</param>
public sealed record ListCurrencies(DateOnly? RateDate = null) : IQuery<IReadOnlyList<CurrencyDto>>;

public sealed class ListCurrenciesHandler(
    ICurrencyDefinitionRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<ListCurrencies, IReadOnlyList<CurrencyDto>>
{
    public async Task<Result<IReadOnlyList<CurrencyDto>>> Handle(ListCurrencies query, CancellationToken cancellationToken)
    {
        var permission = CurrencySupport.EnsurePermission(currentUser, FinancePermissions.Currencies.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var rateDate = query.RateDate ?? clock.Today;
        var currencies = await repository.ListAsync(cancellationToken);

        IReadOnlyList<CurrencyDto> result = currencies
            .OrderBy(currency => currency.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(currency => currency.IsoCode, StringComparer.Ordinal)
            .Select(currency => currency.ToDto(rateDate))
            .ToList();

        return Result.Ok(result);
    }
}

/// <summary>Eine Währung mit ihren aktiven Kursperioden.</summary>
public sealed record GetCurrency(Guid Id, DateOnly? RateDate = null) : IQuery<CurrencyDto>;

public sealed class GetCurrencyHandler(
    ICurrencyDefinitionRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<GetCurrency, CurrencyDto>
{
    public async Task<Result<CurrencyDto>> Handle(GetCurrency query, CancellationToken cancellationToken)
    {
        var permission = CurrencySupport.EnsurePermission(currentUser, FinancePermissions.Currencies.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var currency = await repository.GetByIdAsync(CurrencyDefinitionId.From(query.Id), cancellationToken);
        return currency is null
            ? Result.Fail<CurrencyDto>(CurrencySupport.CurrencyNotFound(query.Id))
            : Result.Ok(currency.ToDto(query.RateDate ?? clock.Today));
    }
}
