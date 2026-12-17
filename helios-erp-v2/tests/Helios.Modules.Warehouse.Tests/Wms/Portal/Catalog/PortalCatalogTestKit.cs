using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Pricing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Tests.Wms.Clients;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Catalog;

/// <summary>
/// Bausteine der Tests der Stammdaten-Schnittstelle (Paket WP3): angemeldetes Konto mit Funktionen, echter Portal-Wächter,
/// Teil 1 und die Ports als Attrappen. Alle Werte sind erfunden.
/// </summary>
internal sealed class PortalCatalogTestKit
{
    public static readonly Guid TenantId = Guid.Parse("0190b000-0000-7000-8000-0000000000a1");
    public static readonly Guid OtherClientId = Guid.Parse("0190b000-0000-7000-8000-0000000000c2");
    public static readonly Guid SwitzerlandId = Guid.Parse("0190b000-0000-7000-8000-0000000000d1");
    public static readonly Guid GermanyId = Guid.Parse("0190b000-0000-7000-8000-0000000000d2");
    public static readonly PortalAccountId AccountId = new(Guid.Parse("0190b000-0000-7000-8000-0000000000b1"));

    public PortalCatalogTestKit(params string[] functions)
        : this(signedIn: true, functions)
    {
    }

    private PortalCatalogTestKit(bool signedIn, string[] functions)
    {
        Client = WmsMasterDataKit.Client();
        Context = new PortalRequestContext();
        if (signedIn)
        {
            Context.Set(Principal(ClientId, functions));
        }

        Guard = new PortalAccessGuard(Context);
        Countries.IsAvailable.Returns(true);
        Countries.ListAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
        [
            new PortalCountry(GermanyId, 276, "DE", "Deutschland"),
            new PortalCountry(SwitzerlandId, 756, "CH", "Schweiz"),
        ]);
        Store.SearchAsync(Arg.Any<WmsItemQuery>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new WmsItemIdPage([], 0));
        Store.ListByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);
        Store.StockAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<Guid, WmsItemStock>());
        Store.PicturesAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, IReadOnlyList<WmsItemPicture>>());
    }

    public WmsClient Client { get; }

    public Guid ClientId => Client.Id.Value;

    public PortalRequestContext Context { get; }

    public IPortalAccessGuard Guard { get; }

    public IPortalCountryDirectory Countries { get; } = Substitute.For<IPortalCountryDirectory>();

    public IPortalTypeDirectory Types { get; } = Substitute.For<IPortalTypeDirectory>();

    public IPortalAddressReadStore AddressStore { get; } = Substitute.For<IPortalAddressReadStore>();

    public IPortalAddressRepository Addresses { get; } = Substitute.For<IPortalAddressRepository>();

    public IPortalClientSettingsRepository ClientSettings { get; } = Substitute.For<IPortalClientSettingsRepository>();

    public IWmsItemReadStore Store { get; } = Substitute.For<IWmsItemReadStore>();

    public IWmsItemCatalog Catalog { get; } = Substitute.For<IWmsItemCatalog>();

    public IWmsPriceCalculator Prices { get; } = Substitute.For<IWmsPriceCalculator>();

    public PortalSettings Settings { get; } = new() { MaxUploadMegabytes = 1 };

    /// <summary>Ohne Anmeldung (kein Portal-Kontext).</summary>
    public static PortalCatalogTestKit Anonymous() => new(signedIn: false, []);

    public static PortalPrincipal Principal(Guid clientId, params string[] functions) => new(
        AccountId,
        TenantId,
        clientId,
        4711,
        new PortalRoleId(Guid.Parse("0190b000-0000-7000-8000-0000000000aa")),
        "kunde@example.ch",
        "fr",
        new PortalSessionId(Guid.Parse("0190b000-0000-7000-8000-0000000000ab")),
        new HashSet<string>(functions, StringComparer.Ordinal),
        false);

    public static PortalAddressData AddressData(string name = "Muster AG", Guid? countryId = null, string email = "") =>
        new(3, "MUS", name, string.Empty, "Bahnhofstrasse 1", string.Empty, string.Empty, "B1", "8001", "Zürich", countryId,
            "044 000 00 00", string.Empty, email, string.Empty);

    public static WmsItemInput ItemInput(string number = "A-1", bool serials = false) =>
        new(number, "N1", new WmsTexts("Stuhl", "Chair", "Chaise", "Sedia"), new WmsTexts("Holz", string.Empty, string.Empty), null, null, null,
            0.5m, 40m, 45m, 90m, 7m, "braun", "Holz", string.Empty, 1, false, false, serials, 4m, 0m, 0m,
            Number2: "X2", Price: 12m, QuantityOnPallet: 8m, HasAssetNumber: true, IsWarehouseBox: true, IsActive: false);

    /// <summary>Kundenartikel des Lagerkunden (oder eines anderen) in der Lesesicht von Teil 1.</summary>
    public WmsItem Item(Guid? clientId = null, string number = "A-1", bool active = true)
    {
        var owner = clientId is { } other ? new WmsClientId(other) : Client.Id;
        var item = WmsItem.Create(WmsItemId.New(), WmsItemMapping.Data(owner, ItemInput(number) with { IsActive = active }, null));
        Store.ListByIdsAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(item.Id.Value)), Arg.Any<CancellationToken>()).Returns([item]);
        return item;
    }

    public PortalAddress Address(Guid? clientId = null, string name = "Muster AG") =>
        PortalAddress.Create(clientId ?? ClientId, 1, AddressData(name, SwitzerlandId));

    public void ShowPrices(bool show)
    {
        var settings = PortalClientSettings.Create(ClientId);
        settings.Update(true, [], null, show);
        ClientSettings.GetByClientAsync(ClientId, Arg.Any<CancellationToken>()).Returns(settings);
    }
}
