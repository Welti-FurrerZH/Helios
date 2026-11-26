using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Tests.OfferCalculations;

/// <summary>Benutzer der Offerte mit genau den angegebenen Rechten.</summary>
internal sealed class CalculationUser : ICurrentUser
{
    private readonly HashSet<string> _permissions;

    public CalculationUser(params string[] permissions)
    {
        _permissions = new HashSet<string>(permissions, StringComparer.Ordinal);
    }

    public UserId? Id { get; init; } = UserId.From(Guid.Parse("0193a0c1-0000-7000-8000-000000000001"));

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    public static CalculationUser Editor() => new(OfferPermissions.View, OfferPermissions.Edit);

    public static CalculationUser Reader() => new(OfferPermissions.View);
}

/// <summary>Uhr mit festem Zeitpunkt.</summary>
internal sealed class CalculationClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow { get; } = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>Offerten aus Sicht der Kalkulation, im Arbeitsspeicher.</summary>
internal sealed class FakeCalculationOffers : IOfferCalculationOffers
{
    public static readonly DateOnly OfferDate = new(2026, 11, 20);

    private readonly Dictionary<OfferId, OfferCalculationOffer> _offers = [];

    public OfferCalculationOffer Add(bool editable = true, params OfferCalculationStage[] stages)
    {
        var offer = new OfferCalculationOffer(
            OfferId.New(),
            OfferDate,
            Guid.Parse("0193a0c1-0000-7000-8000-0000000000d1"),
            editable ? Result.Ok() : Result.Fail(new BusinessRuleError("Die Offerte ist in einen Auftrag umgewandelt und deshalb schreibgeschützt.")),
            stages);
        _offers[offer.Id] = offer;
        return offer;
    }

    public Task<OfferCalculationOffer?> FindAsync(OfferId id, CancellationToken ct) =>
        Task.FromResult(_offers.GetValueOrDefault(id));
}

/// <summary>Sätze, Kurse und Summen der Positionen nach Vorgabe des Tests.</summary>
internal sealed class FakeCalculationSources : IOfferCalculationSources
{
    public Dictionary<Guid, decimal?> VatRates { get; } = [];

    public Dictionary<OfferStageId, StagePositionTotals>? PositionTotals { get; set; } = [];

    public Dictionary<Guid, decimal> ExchangeRates { get; } = [];

    public bool VatRatesAvailable { get; set; } = true;

    public Task<OfferCalculationContext> GetContextAsync(OfferId offerId, DateOnly offerDate, CancellationToken ct) =>
        Task.FromResult(new OfferCalculationContext(VatRates, PositionTotals));

    public Task<Result<decimal>> GetExchangeRateAsync(Guid currencyId, DateOnly offerDate, CancellationToken ct) =>
        Task.FromResult(ExchangeRates.TryGetValue(currencyId, out var rate)
            ? Result.Ok(rate)
            : Result.Fail<decimal>(new NotFoundError("Währung", currencyId)));
}

/// <summary>Freigabegrenzen nach Vorgabe des Tests.</summary>
internal sealed class FakeApprovalLimits : IOfferApprovalLimits
{
    public bool IsAvailable { get; set; } = true;

    public decimal? Limit { get; set; }

    public List<(Guid UserId, Guid? DepartmentId)> Calls { get; } = [];

    public Task<Result<decimal?>> GetLimitAsync(Guid userId, Guid? departmentId, CancellationToken cancellationToken)
    {
        Calls.Add((userId, departmentId));
        return Task.FromResult(Result.Ok(Limit));
    }
}

/// <summary>Verkehrsträger im Arbeitsspeicher; Löschen blendet aus wie der Löschfilter des echten Speichers.</summary>
internal sealed class InMemoryOfferCarrierRepository : IOfferCarrierRepository
{
    private readonly List<OfferCarrier> _items = [];

    public IReadOnlyList<OfferCarrier> All => _items;

    public List<OfferCarrier> Removed { get; } = [];

    public int Updates { get; private set; }

    public Task<OfferCarrier?> GetByIdAsync(OfferCarrierId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(carrier => carrier.Id == id));

    public Task AddAsync(OfferCarrier entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(OfferCarrier entity) => Updates++;

    public void Remove(OfferCarrier entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(OfferCarrierId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(carrier => carrier.Id == id));

    public Task<IReadOnlyList<OfferCarrier>> ListByOfferAsync(OfferId offerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OfferCarrier>>(_items.Where(carrier => carrier.OfferId == offerId).OrderBy(carrier => carrier.SortOrder).ToList());

    public Task<IReadOnlyList<OfferCarrier>> ListByOfferForReadingAsync(OfferId offerId, CancellationToken cancellationToken = default) =>
        ListByOfferAsync(offerId, cancellationToken);
}

/// <summary>Kurzformen für Verkehrsträger und Zeilen in den Tests.</summary>
internal static class Carriers
{
    public static OfferCarrierData Data(int sortOrder = 1, bool isActive = true, int carrierType = 3) =>
        OfferCarrierData.New(sortOrder) with { IsActive = isActive, CarrierTypeNumber = carrierType };

    public static OfferCarrier Active(OfferId offerId, int sortOrder = 1) =>
        OfferCarrier.Create(OfferCarrierId.New(), offerId, Data(sortOrder));

    public static OfferCalculationLineData Line(
        decimal quantity = 0m,
        decimal price = 0m,
        decimal priceForeign = 0m,
        decimal rate = 1m,
        decimal salesPrice = 0m,
        decimal marginPercent = 0m,
        bool isMarginPercentManual = false,
        Guid? vatCodeId = null,
        Guid? currencyId = null,
        string? calcCode = null,
        bool isIncluded = true,
        string? description = "Zeile") =>
        OfferCalculationLineData.Empty with
        {
            Description = description,
            Quantity = quantity,
            Price = price,
            PriceForeign = priceForeign,
            ExchangeRate = rate,
            SalesPrice = salesPrice,
            MarginPercent = marginPercent,
            IsMarginPercentManual = isMarginPercentManual,
            VatCodeId = vatCodeId,
            CurrencyId = currencyId,
            CalcCode = calcCode,
            IsIncluded = isIncluded,
        };
}
