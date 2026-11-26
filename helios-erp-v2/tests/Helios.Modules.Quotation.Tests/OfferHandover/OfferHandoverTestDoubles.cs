using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.OfferHandover;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Modules.Quotation.Tests.Offers;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Tests.OfferHandover;

/// <summary>Verknüpfungen im Arbeitsspeicher; aufgehobene bleiben in <see cref="All"/>, sind aber nicht mehr sichtbar.</summary>
internal sealed class InMemoryOfferOrderLinkRepository : IOfferOrderLinkRepository
{
    private readonly List<OfferOrderLink> _items = [];

    public IReadOnlyList<OfferOrderLink> All => _items;

    public IEnumerable<OfferOrderLink> Visible => _items.Where(link => !link.IsDeleted);

    public Task<OfferOrderLink?> FindAsync(OfferId offerId, Guid orderId, CancellationToken ct) =>
        Task.FromResult(Visible.FirstOrDefault(link => link.OfferId == offerId && link.OrderId == orderId));

    public Task<IReadOnlyList<OfferOrderLink>> ListByOfferAsync(OfferId offerId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OfferOrderLink>>(Visible.Where(link => link.OfferId == offerId).ToList());

    public Task<bool> AnyAsync(OfferId offerId, CancellationToken ct) => Task.FromResult(Visible.Any(link => link.OfferId == offerId));

    public Task AddAsync(OfferOrderLink link, CancellationToken ct)
    {
        _items.Add(link);
        return Task.CompletedTask;
    }

    public void Remove(OfferOrderLink link) => link.MarkDeleted(new DateTimeOffset(2026, 11, 25, 9, 0, 0, TimeSpan.Zero), "anna");
}

/// <summary>Kurzangaben aus dem Repository der Offerten, auch gelöschte.</summary>
internal sealed class InMemoryOfferSummaryRepository(InMemoryOfferRepository offers) : IOfferSummaryRepository
{
    public Task<IReadOnlyList<Offer>> ListByIdsIncludingDeletedAsync(IReadOnlyCollection<OfferId> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Offer>>(offers.All.Where(offer => ids.Contains(offer.Id)).ToList());
}

internal sealed class TestDossierDirectory : IOfferDossierDirectory
{
    public bool IsAvailable { get; init; } = true;

    public Dictionary<Guid, List<OfferDossierRef>> Dossiers { get; } = [];

    public Task<IReadOnlyList<OfferDossierRef>> FindDossiersAsync(Guid offerId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OfferDossierRef>>(Dossiers.TryGetValue(offerId, out var list) ? list : []);
}

/// <summary>Namen der Adressen; hält jeden Aufruf fest (gebündelt, Vertrag K-2).</summary>
internal sealed class TestAddresseeNames : IOfferAddresseeNames
{
    public bool IsAvailable => true;

    public Dictionary<Guid, string> Names { get; } = [];

    public List<IReadOnlyCollection<Guid>> Calls { get; } = [];

    public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken)
    {
        Calls.Add(addressIds);
        IReadOnlyDictionary<Guid, string> found = addressIds.Where(Names.ContainsKey).ToDictionary(id => id, id => Names[id]);
        return Task.FromResult(found);
    }
}

internal sealed class TestPositionReader : IOfferPositionReader
{
    public List<OfferPositionDto> Positions { get; } = [];

    public Task<IReadOnlyList<OfferPositionDto>> ListAsync(OfferId id, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OfferPositionDto>>(Positions.Where(position => position.OfferId == id.Value).ToList());

    public Task<IReadOnlyList<OfferStageKindTotal>> GetStageKindTotalsAsync(OfferId id, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OfferStageKindTotal>>([]);

    public Task<IReadOnlyList<VatLine>> GetVatLinesAsync(OfferId id, CancellationToken ct) => Task.FromResult<IReadOnlyList<VatLine>>([]);
}

internal sealed class TestCarrierReader : IOfferCarrierReader
{
    public List<OfferCarrierDto> Carriers { get; } = [];

    public Task<IReadOnlyList<OfferCarrierDto>> ListAsync(OfferId id, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<OfferCarrierDto>>(Carriers.Where(carrier => carrier.OfferId == id.Value).ToList());
}

internal sealed class TestAmountReader(bool isLegacySnapshot) : IOfferAmountReader
{
    public Task<IReadOnlyDictionary<OfferId, OfferAmounts>> GetAsync(IReadOnlyCollection<OfferId> ids, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<OfferId, OfferAmounts>>(
            ids.ToDictionary(id => id, _ => new OfferAmounts(100m, 0m, 100m, null, null, 100m, 0m, 100m, isLegacySnapshot)));
}

/// <summary>Kurzformen der Datensätze anderer Pakete für die Tests.</summary>
internal static class OfferHandoverSamples
{
    public static OfferPositionDto Position(Offer offer, Guid stageId, int sortOrder = 1, PriceLineKind kind = PriceLineKind.Service) =>
        new(
            Guid.NewGuid(),
            7,
            offer.Id.Value,
            stageId,
            kind,
            sortOrder,
            Guid.NewGuid(),
            "D-100",
            "Packer",
            3,
            true,
            false,
            Guid.NewGuid(),
            true,
            Period: 4m,
            Quantity: 2m,
            UnitPrice: 95m,
            UnitPriceForeign: 90m,
            DiscountPercent: 10m,
            NetAmount: 760m,
            DiscountAmount: 76m,
            TotalAmount: 684m,
            NetAmountForeign: 720m,
            DiscountAmountForeign: 72m,
            TotalAmountForeign: 648m);

    public static OfferCalculationLineDto Line(int sortOrder, CalculationLineKind kind, CalculationCostSource costSource) =>
        new()
        {
            Id = Guid.NewGuid(),
            Version = 3,
            LegacyId = null,
            Kind = kind,
            TemplateLineId = Guid.NewGuid(),
            SortOrder = sortOrder,
            Description = "Seefracht",
            AgentCustomerId = Guid.NewGuid(),
            CurrencyId = Guid.NewGuid(),
            ExchangeRate = 0.9512m,
            CalcCode = "SEA",
            Quantity = 1m,
            PriceForeign = 1200m,
            AmountForeign = 1200m,
            Price = 1141.44m,
            Amount = 1141.44m,
            MarginPercent = 15m,
            MarginAmount = 171.22m,
            IsMarginPercentManual = true,
            IsMarginAmountManual = false,
            SalesPrice = 1312.66m,
            SalesAmount = 1312.66m,
            VatCodeId = Guid.NewGuid(),
            VatRatePercent = 8.1m,
            VatAmount = 106.33m,
            ActualQuantity = 1m,
            ActualAmount = 1150m,
            IsIncluded = true,
            CostSource = costSource,
            IsPriceLocked = true,
            StageIds = [Guid.NewGuid()],
        };

    public static OfferCarrierDto Carrier(Offer offer, int sortOrder, params OfferCalculationLineDto[] lines) =>
        new()
        {
            Id = Guid.NewGuid(),
            OfferId = offer.Id.Value,
            LegacyId = null,
            Version = 5,
            SortOrder = sortOrder,
            CarrierTypeNumber = 3,
            Description = "FCL 20'",
            ShippingAddressId = Guid.NewGuid(),
            ShippingContactId = null,
            Duration = "6 Wochen",
            VolumeM3 = 30.5m,
            VolumeCuft = 1077m,
            WeightCuft = 7001m,
            WeightKg = 3200m,
            WeightLbs = 7055m,
            CollisCount = 120,
            PickupDate = new DateOnly(2026, 12, 1),
            DeliveryDate = new DateOnly(2027, 1, 20),
            PackingDate = new DateOnly(2026, 11, 30),
            Airline = string.Empty,
            ShipName = "MSC Aurora",
            Awb = string.Empty,
            BillOfLadingNo = "BL-1",
            SealNo = "S-1",
            ContainerNo = "MSCU1234567",
            EtsDate = new DateOnly(2026, 12, 5),
            EtsCity = "Basel",
            EtaDate = new DateOnly(2027, 1, 15),
            EtaCity = "New York",
            ChargeableWeightText = "7055",
            MotorVehicleText = "VW Golf",
            LiftvanCount = 2,
            SkyboxCount = 1,
            IsPrint = true,
            IsActive = true,
            IsApproved = true,
            ApprovedByUserId = OfferTestUser.AnnaId,
            ApprovedAt = new DateTimeOffset(2026, 11, 24, 8, 0, 0, TimeSpan.Zero),
            CostAmountForeign = 1200m,
            CostAmount = 1141.44m,
            MarginPercent = 15m,
            MarginAmount = 171.22m,
            SalesAmount = 1312.66m,
            ExtrasSalesAmount = 40m,
            VatAmount = 106.33m,
            MarginOverrideKind = MarginOverrideKind.None,
            MarginOverrideValue = 0m,
            IsCalculationLocked = true,
            Lines = lines,
        };
}
