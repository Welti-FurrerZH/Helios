using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Clients.WmsMasterDataKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Clients;

/// <summary>Lagerkunden, Sparten und Standorte der Scanner-Benutzer (WR-01 bis WR-05; Paket WS).</summary>
public sealed class WmsClientHandlerTests
{
    private readonly IWmsClientRepository _clients = Substitute.For<IWmsClientRepository>();
    private readonly IWmsClientReadStore _store = Substitute.For<IWmsClientReadStore>();

    private SaveWmsClientHandler SaveHandler(params string[] permissions) =>
        new(_clients, _store, Names(), User(permissions.Length == 0 ? [WmsPermissions.ClientsEdit] : permissions));

    [Fact]
    public async Task Save_without_right_is_forbidden()
    {
        var result = await SaveHandler(WmsPermissions.ClientsView).Handle(new SaveWmsClient(null, null, Input()), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _clients.DidNotReceive().Add(Arg.Any<WmsClient>());
    }

    [Fact]
    public async Task Save_creates_active_client_with_texts()
    {
        _clients.NumberExistsAsync(CustomerNumber, null, Arg.Any<CancellationToken>()).Returns(false);
        WmsClient? added = null;
        _clients.When(repository => repository.Add(Arg.Any<WmsClient>())).Do(call => added = call.Arg<WmsClient>());

        var result = await SaveHandler().Handle(new SaveWmsClient(null, null, Input() with { IsActive = false }), default);

        result.IsSuccess.Should().BeTrue();
        added.Should().NotBeNull();
        added!.Id.Value.Should().Be(result.Value);
        added.Number.Should().Be(CustomerNumber);
        added.IsActive.Should().BeFalse();
        added.Texts.For("de").DocumentHeader.Should().Be("Kopf");
    }

    [Fact]
    public async Task Save_rejects_number_of_another_client()
    {
        // WR-01: das Original prüft die Eindeutigkeit nirgends (Berichtigung).
        _clients.NumberExistsAsync(CustomerNumber, null, Arg.Any<CancellationToken>()).Returns(true);

        var result = await SaveHandler().Handle(new SaveWmsClient(null, null, Input()), default);

        RuleOf(result).Should().Be(WmsRuleNames.ClientNumberExists);
    }

    [Fact]
    public async Task Save_rejects_inactive_customer_and_branch_of_other_department()
    {
        var inactive = await SaveHandler().Handle(new SaveWmsClient(null, null, Input(customerId: InactiveCustomerId)), default);
        var foreignBranch = await SaveHandler().Handle(new SaveWmsClient(null, null, Input(branchId: ForeignBranchId)), default);

        RuleOf(inactive).Should().Be(WmsClientRuleNames.CustomerInactive);
        RuleOf(foreignBranch).Should().Be(WmsClientRuleNames.BranchNotOfDepartment);
    }

    [Fact]
    public async Task Save_rejects_distance_on_new_client_and_foreign_distance_on_update()
    {
        var distance = Guid.Parse("7a000000-0000-4000-8000-0000000000d1");
        var created = await SaveHandler().Handle(new SaveWmsClient(null, null, Input(distanceId: distance)), default);

        var client = Client();
        _clients.GetAsync(client.Id, Arg.Any<CancellationToken>()).Returns(client);
        _store.DistanceBelongsToAsync(client.Id.Value, distance, Arg.Any<CancellationToken>()).Returns(false);
        var updated = await SaveHandler().Handle(new SaveWmsClient(client.Id.Value, client.Version, Input(distanceId: distance)), default);

        RuleOf(created).Should().Be(WmsClientRuleNames.DistanceNotOfClient);
        RuleOf(updated).Should().Be(WmsClientRuleNames.DistanceNotOfClient);
    }

    [Fact]
    public async Task Save_with_stale_version_is_a_conflict_and_unchanged_customer_is_not_checked_again()
    {
        var client = Client(customerId: InactiveCustomerId);
        _clients.GetAsync(client.Id, Arg.Any<CancellationToken>()).Returns(client);

        var stale = await SaveHandler().Handle(new SaveWmsClient(client.Id.Value, client.Version + 1, Input(customerId: InactiveCustomerId)), default);
        var renamed = await SaveHandler().Handle(
            new SaveWmsClient(client.Id.Value, client.Version, Input(customerId: InactiveCustomerId) with { Name = "Neu" }), default);

        stale.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        renamed.IsSuccess.Should().BeTrue("ein später inaktiv gewordener Kunde sperrt das Ändern anderer Felder nicht");
        client.Name.Should().Be("Neu");
    }

    [Fact]
    public async Task Delete_is_blocked_by_stock_and_open_lines()
    {
        // WR-04: das Original löscht ohne Prüfung (Berichtigung).
        var client = Client();
        _clients.GetAsync(client.Id, Arg.Any<CancellationToken>()).Returns(client);
        var handler = new DeleteWmsClientHandler(_clients, _store, User(WmsPermissions.ClientsDelete));

        _store.HasStockAsync(client.Id.Value, Arg.Any<CancellationToken>()).Returns(true);
        var withStock = await handler.Handle(new DeleteWmsClient(client.Id.Value, client.Version), default);
        _store.HasStockAsync(client.Id.Value, Arg.Any<CancellationToken>()).Returns(false);
        _store.HasOpenLinesAsync(client.Id.Value, Arg.Any<CancellationToken>()).Returns(true);
        var withLines = await handler.Handle(new DeleteWmsClient(client.Id.Value, client.Version), default);
        _store.HasOpenLinesAsync(client.Id.Value, Arg.Any<CancellationToken>()).Returns(false);
        var deleted = await handler.Handle(new DeleteWmsClient(client.Id.Value, client.Version), default);

        RuleOf(withStock).Should().Be(WmsRuleNames.ClientNotDeletable);
        RuleOf(withLines).Should().Be(WmsRuleNames.ClientNotDeletable);
        deleted.IsSuccess.Should().BeTrue();
        _clients.Received(1).Remove(client);
    }

    [Fact]
    public async Task Branch_with_orders_is_not_deletable()
    {
        var client = Client();
        var branch = client.AddBranch(1, "ZH", "Zürich", string.Empty);
        _clients.GetAsync(client.Id, Arg.Any<CancellationToken>()).Returns(client);
        _store.BranchHasOrdersAsync(client.Id.Value, branch.Id.Value, Arg.Any<CancellationToken>()).Returns(true);
        var handler = new DeleteWmsClientBranchHandler(_clients, _store, User(WmsPermissions.ClientsDelete));

        var result = await handler.Handle(new DeleteWmsClientBranch(client.Id.Value, branch.Id.Value), default);

        RuleOf(result).Should().Be(WmsRuleNames.BranchNotDeletable);
        client.Branches.Should().ContainSingle();
    }

    [Fact]
    public async Task Get_shows_hint_when_number_differs_from_customer_number()
    {
        // WR-02: Hinweis, kein Fehler (Altdaten).
        var client = Client(number: 99);
        _store.FindAsync(client.Id.Value, Arg.Any<CancellationToken>()).Returns(client);
        _store.ListBranchesAsync(client.Id.Value, Arg.Any<CancellationToken>()).Returns([]);
        var handler = new GetWmsClientHandler(_store, Names(), User(WmsPermissions.ClientsView));

        var result = await handler.Handle(new GetWmsClient(client.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.CustomerName.Should().Be("Muster AG");
        result.Value.CustomerNumber.Should().Be(CustomerNumber);
        result.Value.NumberHint.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Order_group_needs_known_user_and_updates_existing_setting()
    {
        var settings = Substitute.For<IWmsUserSettingRepository>();
        var handler = new SetWmsUserOrderGroupHandler(settings, Names(), User(WmsPermissions.ScannerSetupEdit));

        var unknown = await handler.Handle(new SetWmsUserOrderGroup(Guid.Parse("7a000000-0000-4000-8000-0000000000ff"), "ZH"), default);
        var created = await handler.Handle(new SetWmsUserOrderGroup(UserId, "ZH"), default);
        var existing = WmsUserSetting.Create(Guid.CreateVersion7(), UserId, "ZH");
        settings.FindAsync(UserId, Arg.Any<CancellationToken>()).Returns(existing);
        var changed = await handler.Handle(new SetWmsUserOrderGroup(UserId, "IET"), default);

        RuleOf(unknown).Should().Be(WmsClientRuleNames.UserUnknown);
        created.IsSuccess.Should().BeTrue();
        settings.Received(1).Add(Arg.Is<WmsUserSetting>(setting => setting.UserId == UserId && setting.OrderGroup == "ZH"));
        changed.IsSuccess.Should().BeTrue();
        existing.OrderGroup.Should().Be("IET");
    }

    [Fact]
    public async Task Visible_clients_follow_the_department_of_the_user()
    {
        var names = Names();
        names.GetUserDepartmentIdAsync(UserId, Arg.Any<CancellationToken>()).Returns(DepartmentId);
        var own = Guid.Parse("7a000000-0000-4000-8000-0000000000c1");
        _store.ListIdsOfDepartmentAsync(DepartmentId, Arg.Any<CancellationToken>()).Returns([own]);

        var limited = await new WmsClientDirectory(_store, names, User(WmsPermissions.ClientsView)).GetVisibleClientIdsAsync(default);
        var all = await new WmsClientDirectory(_store, names, User("system.administrator")).GetVisibleClientIdsAsync(default);

        limited.Should().BeEquivalentTo([own]);
        all.Should().BeNull();
    }

    [Fact]
    public async Task Paper_facts_use_texts_of_the_language_and_fall_back_to_german()
    {
        var client = Client();
        _store.FindAsync(client.Id.Value, Arg.Any<CancellationToken>()).Returns(client);
        var directory = new WmsClientDirectory(_store, Names(), User());

        var facts = await directory.GetPaperFactsAsync(client.Id.Value, "fr", default);

        facts.Should().NotBeNull();
        facts!.Name.Should().Be("Muster");
        facts.HeaderRichText.Should().Be("Kopf");
        facts.FooterRichText.Should().Be("Fuss");
    }
}
