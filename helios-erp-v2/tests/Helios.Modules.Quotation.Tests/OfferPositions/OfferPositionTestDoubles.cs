using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferPositions;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Business;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Tests.OfferPositions;

/// <summary>Benutzer mit genau den angegebenen Berechtigungen.</summary>
internal sealed class PositionTestUser(params string[] permissions) : ICurrentUser
{
    private readonly HashSet<string> _permissions = new(permissions, StringComparer.Ordinal);

    public UserId? Id => null;

    public string? UserName => "anna";

    public TenantId? TenantId => null;

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => _permissions;

    public bool HasPermission(string permission) => _permissions.Contains(permission);

    public static PositionTestUser Editor() => new(OfferPermissions.View, OfferPermissions.Edit);

    public static PositionTestUser Reader() => new(OfferPermissions.View);

    public static PositionTestUser SignedInOnly() => new();
}

/// <summary>Uhr mit festem Zeitpunkt.</summary>
internal sealed class PositionTestClock : IDateTimeProvider
{
    public DateTimeOffset UtcNow => PositionData.Now;

    public DateOnly Today => DateOnly.FromDateTime(UtcNow.UtcDateTime);

    public TimeZoneInfo SwissTimeZone => TimeZoneInfo.Utc;

    public DateTimeOffset NowInSwitzerland => UtcNow;
}

/// <summary>Offerten im Arbeitsspeicher; nur, was dieses Paket braucht.</summary>
internal sealed class PositionTestOffers : IOfferRepository
{
    private readonly List<Offer> _items = [];

    public int Updates { get; private set; }

    public Offer Add(Offer offer)
    {
        _items.Add(offer);
        return offer;
    }

    public Task<Offer?> GetByIdAsync(OfferId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(offer => offer.Id == id));

    public Task<Offer?> GetWithStagesAsync(OfferId id, CancellationToken ct) => GetByIdAsync(id, ct);

    public Task AddAsync(Offer entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(Offer entity) => Updates++;

    public void Remove(Offer entity) => _items.Remove(entity);

    public Task<bool> ExistsAsync(OfferId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(offer => offer.Id == id));

    public Task<OfferSearchResult> SearchAsync(OfferSearchCriteria criteria, int skip, int take, CancellationToken ct) =>
        Task.FromResult(new OfferSearchResult(_items.ToList(), _items.Count));

    public Task<int> GetHighestFollowUpSequenceAsync(OfferId sourceId, CancellationToken ct) => Task.FromResult(0);

    public Task<bool> HasFollowUpCopiesAsync(OfferId sourceId, CancellationToken ct) => Task.FromResult(false);

    public Task<bool> IsCurrencyUsedAsync(Guid currencyId, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>Positionen im Arbeitsspeicher; Löschen blendet sie aus wie der Löschfilter des echten Speichers.</summary>
internal sealed class PositionTestPositions : IOfferPositionRepository
{
    private readonly List<OfferPosition> _items = [];

    public IReadOnlyList<OfferPosition> All => _items;

    public List<OfferPosition> Removed { get; } = [];

    public Task<OfferPosition?> GetByIdAsync(OfferPositionId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(position => position.Id == id));

    public Task AddAsync(OfferPosition entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(OfferPosition entity)
    {
    }

    public void Remove(OfferPosition entity)
    {
        _items.Remove(entity);
        Removed.Add(entity);
    }

    public Task<bool> ExistsAsync(OfferPositionId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(position => position.Id == id));

    public Task<IReadOnlyList<OfferPosition>> ListByOfferAsync(OfferId id, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OfferPosition>>(_items.Where(position => position.OfferId == id.Value).ToList());

    public IReadOnlyList<OfferPosition> OfStage(Guid stageId) => _items.Where(position => position.StageId == stageId).ToList();
}

/// <summary>Summen im Arbeitsspeicher.</summary>
internal sealed class PositionTestTotals : IOfferTotalsRepository
{
    private readonly List<OfferTotals> _items = [];

    public IReadOnlyList<OfferTotals> All => _items;

    public OfferTotals? Of(OfferId id) => _items.FirstOrDefault(totals => totals.Id.Value == id.Value);

    public Task<OfferTotals?> GetByIdAsync(OfferTotalsId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.FirstOrDefault(totals => totals.Id == id));

    public Task AddAsync(OfferTotals entity, CancellationToken cancellationToken = default)
    {
        _items.Add(entity);
        return Task.CompletedTask;
    }

    public void Update(OfferTotals entity)
    {
    }

    public void Remove(OfferTotals entity) => _items.Remove(entity);

    public Task<bool> ExistsAsync(OfferTotalsId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Any(totals => totals.Id == id));

    public Task<IReadOnlyList<OfferTotals>> ListAsync(IReadOnlyCollection<Guid> offerIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OfferTotals>>(_items.Where(totals => offerIds.Contains(totals.OfferId)).ToList());
}

/// <summary>Artikel des Tests.</summary>
internal sealed class PositionTestCatalog : IOfferItemCatalog
{
    private readonly Dictionary<Guid, OfferCatalogItem> _items = [];

    public bool IsAvailable => true;

    public string? LastLanguage { get; private set; }

    public OfferCatalogItem Add(
        int groupTypeNumber,
        string number,
        bool isWarehouseRent = false,
        bool isActive = true,
        bool isHelperItem = false,
        bool isDiscountAllowed = true,
        bool isFlatPrice = false,
        Guid? vatCodeId = null)
    {
        var item = new OfferCatalogItem(
            Guid.NewGuid(), number, "Artikel " + number, groupTypeNumber, isWarehouseRent, 1, vatCodeId,
            isDiscountAllowed, isFlatPrice, isActive, isHelperItem);
        _items[item.ItemId] = item;
        return item;
    }

    public Task<Result<IReadOnlyList<OfferCatalogItem>>> GetItemsAsync(IReadOnlyCollection<Guid> itemIds, string language, CancellationToken cancellationToken)
    {
        LastLanguage = language;
        IReadOnlyList<OfferCatalogItem> found = itemIds.Where(_items.ContainsKey).Select(id => _items[id]).ToList();
        return Task.FromResult(Result.Ok(found));
    }
}

/// <summary>Preise des Tests: ein Preis je Artikel; hält die Anfragen fest.</summary>
internal sealed class PositionTestPrices : IOfferPriceSource
{
    private readonly Dictionary<Guid, decimal> _prices = [];

    public bool IsAvailable => true;

    public OfferPriceListRef Fallback { get; set; } = new(Guid.Parse("6a1f0c00-0000-4000-8000-0000000000f0"), null);

    public Dictionary<Guid, OfferPriceListRef> CustomerLists { get; } = [];

    public List<OfferPriceRequest> Requests { get; } = [];

    public int CustomerCalls { get; private set; }

    public void Price(Guid itemId, decimal unitPrice) => _prices[itemId] = unitPrice;

    public Task<Result<OfferPriceListRef>> GetFallbackPriceListAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(Fallback));

    public Task<Result<OfferPriceListRef>> GetCustomerPriceListAsync(Guid customerId, CancellationToken cancellationToken)
    {
        CustomerCalls++;
        return Task.FromResult(Result.Ok(CustomerLists.GetValueOrDefault(customerId) ?? OfferPriceListRef.None));
    }

    public Task<Result<OfferPriceQuote>> FindPriceAsync(OfferPriceRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Result.Ok(_prices.TryGetValue(request.ItemId, out var price)
            ? new OfferPriceQuote(true, price, "Preisliste", request.PriceList.PriceListId)
            : OfferPriceQuote.None));
    }
}

/// <summary>MwSt.-Sätze des Tests (Beispielsätze des Vertrags).</summary>
internal sealed class PositionTestVatRates : IOfferVatRates
{
    public bool IsAvailable => true;

    public List<DateOnly> Dates { get; } = [];

    public Task<Result<IReadOnlyDictionary<Guid, decimal?>>> GetRatesOnAsync(DateOnly date, CancellationToken cancellationToken)
    {
        Dates.Add(date);
        return Task.FromResult(Result.Ok(PositionData.Rates));
    }

    public Task<Result<decimal?>> GetRateOnAsync(Guid vatCodeId, DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(PositionData.Rates.GetValueOrDefault(vatCodeId)));
}

/// <summary>Kurse des Tests: Hauswährung CHF, Euro mit Kurs am Stichtag.</summary>
internal sealed class PositionTestCurrencies : IOfferCurrencyRates
{
    public static readonly Guid Franc = Guid.Parse("6a1f0c00-0000-4000-8000-0000000000e0");

    public bool IsAvailable => true;

    public Dictionary<Guid, OfferExchangeRate> Rates { get; } = new()
    {
        [Franc] = new OfferExchangeRate(Franc, "CHF", true, 1m, true),
        [PositionData.Euro] = new OfferExchangeRate(PositionData.Euro, "EUR", false, 0.9345m, true),
    };

    public string HomeIsoCode { get; set; } = "CHF";

    public List<(Guid CurrencyId, DateOnly Date)> Requests { get; } = [];

    public Task<Result<OfferExchangeRate>> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken)
    {
        Requests.Add((currencyId, date));
        return Task.FromResult(Rates.TryGetValue(currencyId, out var rate)
            ? Result.Ok(rate)
            : Result.Fail<OfferExchangeRate>(new Helios.Shared.Application.Errors.NotFoundError("Währung", currencyId)));
    }

    public Task<Result<OfferHomeCurrency?>> GetHomeCurrencyAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<OfferHomeCurrency?>(new OfferHomeCurrency(Franc, HomeIsoCode)));
}

/// <summary>Eine Offerte mit einer Etappe und allen Doppeln, wie die Handler sie brauchen.</summary>
internal sealed class PositionTestWorld
{
    public static readonly DateOnly OfferDate = new(2026, 11, 20);

    public PositionTestWorld()
    {
        Offer = Offers.Add(Offer.Create(
            new OfferData { OfferDate = OfferDate, DepartmentId = Guid.NewGuid(), CustomerId = Guid.NewGuid(), Language = "fr" },
            "3002026-1001",
            OfferId.New()));
        Stage = Offer.AddStage(new OfferStageData("Umzug", null, OfferDate, null, new TimeOnly(8, 0), new TimeOnly(11, 30), null, false));
    }

    public PositionTestOffers Offers { get; } = new();

    public PositionTestPositions Positions { get; } = new();

    public PositionTestTotals Totals { get; } = new();

    public PositionTestCatalog Catalog { get; } = new();

    public PositionTestPrices Prices { get; } = new();

    public PositionTestVatRates VatRates { get; } = new();

    public PositionTestCurrencies Currencies { get; } = new();

    public PricingOptions Options { get; set; } = new();

    public Offer Offer { get; }

    public OfferStage Stage { get; }

    public OfferTotals? OfferTotals => Totals.Of(Offer.Id);

    public OfferRecalculator Recalculator(IOfferVatRates? vatRates = null, IOfferCurrencyRates? currencies = null) =>
        new(Offers, Positions, Totals, vatRates ?? VatRates, currencies ?? Currencies, Options, new PositionTestClock());

    public AddOfferPositionsHandler AddHandler(ICurrentUser? user = null, IOfferItemCatalog? catalog = null) =>
        new(Offers, Positions, catalog ?? Catalog, Prices, Recalculator(), user ?? PositionTestUser.Editor());

    public UpdateOfferPositionHandler UpdateHandler(ICurrentUser? user = null) =>
        new(Offers, Positions, Recalculator(), user ?? PositionTestUser.Editor());

    public RemoveOfferPositionHandler RemoveHandler(ICurrentUser? user = null) =>
        new(Offers, Positions, Recalculator(), user ?? PositionTestUser.Editor());

    public SetOfferPositionsDiscountHandler DiscountHandler(ICurrentUser? user = null) =>
        new(Offers, Positions, Recalculator(), user ?? PositionTestUser.Editor());

    public ChangeOfferPricingHandler PricingHandler(ICurrentUser? user = null, IOfferCurrencyRates? currencies = null) =>
        new(Offers, Positions, currencies ?? Currencies, Recalculator(currencies: currencies), user ?? PositionTestUser.Editor());

    public RefreshOfferExchangeRateHandler RefreshHandler(ICurrentUser? user = null) =>
        new(Offers, Positions, Currencies, Recalculator(), user ?? PositionTestUser.Editor());

    public OfferPositionStructureParticipant Participant() => new(Offers, Positions, Totals, Recalculator());

    /// <summary>Fügt der Etappe Artikel hinzu und verlangt Erfolg.</summary>
    public async Task<OfferPositionsAdded> AddAsync(PriceLineKind kind, params OfferCatalogItem[] items)
    {
        var result = await AddHandler().Handle(new AddOfferPositions(Offer.Id.Value, Stage.Id.Value, kind, items.Select(item => item.ItemId).ToList()), default);
        if (result.IsFailed)
        {
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(error => error.Message)));
        }

        return result.Value;
    }

    /// <summary>Offertpreise ändern wie der Kasten «Währung und Beträge».</summary>
    public static OfferPricingInput Pricing(
        Guid? currencyId = null,
        decimal? exchangeRate = null,
        decimal discountPercent = 0m,
        bool isFlatRate = false,
        decimal flatTotal = 0m,
        decimal flatTotalForeign = 0m,
        bool flatTotalInForeignCurrency = false,
        Guid? priceListId = null) =>
        new(priceListId, currencyId, exchangeRate, isFlatRate, flatTotal, flatTotalForeign, flatTotalInForeignCurrency, discountPercent);
}

/// <summary>Ersatz-Umsetzungen der Ports, wie sie ohne Adapter eingetragen sind.</summary>
internal static class UnavailablePorts
{
    public static IOfferItemCatalog Catalog { get; } = new UnavailableOfferItemCatalog();

    public static IOfferPriceSource Prices { get; } = new UnavailableOfferPriceSource();

    public static IOfferVatRates VatRates { get; } = new UnavailableOfferVatRates();

    public static IOfferCurrencyRates Currencies { get; } = new UnavailableOfferCurrencyRates();

    public static string RuleOf(IReadOnlyList<IError> errors) =>
        errors.Count > 0 && errors[0].Metadata.TryGetValue("rule", out var rule) ? rule as string ?? string.Empty : string.Empty;

    public static string UnavailableRule(string port) => (string)IntegrationErrors.Unavailable(port).Metadata["rule"];
}
