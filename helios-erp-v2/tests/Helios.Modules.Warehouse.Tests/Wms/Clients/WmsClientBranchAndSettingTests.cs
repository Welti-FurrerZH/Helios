using FluentAssertions;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using NSubstitute;
using Xunit;
using static Helios.Modules.Warehouse.Tests.Wms.Clients.WmsMasterDataKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Clients;

/// <summary>Sparten (WR-03), Standorte der Scanner-Benutzer und Eingabeprüfung der Lagerkunden (Paket WS, Nachbesserung).</summary>
public sealed class WmsClientBranchAndSettingTests
{
    private readonly IWmsClientRepository _clients = Substitute.For<IWmsClientRepository>();
    private readonly IWmsClientReadStore _store = Substitute.For<IWmsClientReadStore>();
    private readonly IWmsUserSettingRepository _settings = Substitute.For<IWmsUserSettingRepository>();

    private WmsClient Known()
    {
        var client = Client();
        _clients.GetAsync(client.Id, Arg.Any<CancellationToken>()).Returns(client);
        return client;
    }

    [Fact]
    public async Task Branch_number_is_unique_per_client_on_add_and_update()
    {
        // WR-03: das Original prüft die Nummer der Sparte nicht (Berichtigung).
        var client = Known();
        var zurich = client.AddBranch(1, "ZH", "Zürich", string.Empty);
        var bern = client.AddBranch(2, "BE", "Bern", string.Empty);
        var handler = new SaveWmsClientBranchHandler(_clients, User(WmsPermissions.ClientsEdit));

        var added = await handler.Handle(new SaveWmsClientBranch(client.Id.Value, null, 1, "ZH2", "Zürich 2", string.Empty), default);
        var moved = await handler.Handle(new SaveWmsClientBranch(client.Id.Value, bern.Id.Value, 1, "BE", "Bern", string.Empty), default);
        var renamed = await handler.Handle(new SaveWmsClientBranch(client.Id.Value, zurich.Id.Value, 1, "ZH", "Zürich Nord", "Notiz"), default);
        var created = await handler.Handle(new SaveWmsClientBranch(client.Id.Value, null, 3, "BS", "Basel", string.Empty), default);

        RuleOf(added).Should().Be(WmsRuleNames.BranchNumberExists);
        RuleOf(moved).Should().Be(WmsRuleNames.BranchNumberExists);
        renamed.IsSuccess.Should().BeTrue();
        renamed.Value.Should().Be(zurich.Id.Value);
        created.IsSuccess.Should().BeTrue();
        client.Branches.Select(branch => (branch.Number, branch.Name)).Should().BeEquivalentTo([(1, "Zürich Nord"), (2, "Bern"), (3, "Basel")]);
        _clients.Received(2).Update(client);
    }

    [Fact]
    public async Task Branch_of_unknown_client_or_foreign_branch_is_not_found()
    {
        var client = Known();
        var save = new SaveWmsClientBranchHandler(_clients, User(WmsPermissions.ClientsEdit));
        var delete = new DeleteWmsClientBranchHandler(_clients, _store, User(WmsPermissions.ClientsDelete));
        var foreignBranch = Guid.Parse("7a000000-0000-4000-8000-0000000000f2");

        var unknownClient = await save.Handle(new SaveWmsClientBranch(Guid.Parse("7a000000-0000-4000-8000-0000000000f1"), null, 1, "ZH", "Zürich", string.Empty), default);
        var unknownBranch = await save.Handle(new SaveWmsClientBranch(client.Id.Value, foreignBranch, 1, "ZH", "Zürich", string.Empty), default);
        var deleteUnknown = await delete.Handle(new DeleteWmsClientBranch(client.Id.Value, foreignBranch), default);

        unknownClient.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        RuleOf(unknownBranch).Should().Be(WmsRuleNames.BranchNotFound);
        deleteUnknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _clients.DidNotReceive().Update(Arg.Any<WmsClient>());
    }

    [Fact]
    public async Task Branch_without_orders_is_removed()
    {
        var client = Known();
        var branch = client.AddBranch(1, "ZH", "Zürich", string.Empty);
        _store.BranchHasOrdersAsync(client.Id.Value, branch.Id.Value, Arg.Any<CancellationToken>()).Returns(false);

        var result = await new DeleteWmsClientBranchHandler(_clients, _store, User(WmsPermissions.ClientsDelete))
            .Handle(new DeleteWmsClientBranch(client.Id.Value, branch.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        client.Branches.Should().BeEmpty();
        _clients.Received(1).Update(client);
    }

    [Fact]
    public async Task Empty_order_group_is_kept_as_empty_setting()
    {
        // Der Vertrag sagt es so: leer speichert einen leeren Standort, die Einstellung bleibt bestehen.
        var existing = WmsUserSetting.Create(Guid.CreateVersion7(), UserId, "ZH");
        _settings.FindAsync(UserId, Arg.Any<CancellationToken>()).Returns(existing);

        var result = await new SetWmsUserOrderGroupHandler(_settings, Names(), User(WmsPermissions.ScannerSetupEdit))
            .Handle(new SetWmsUserOrderGroup(UserId, string.Empty), default);

        result.IsSuccess.Should().BeTrue();
        existing.OrderGroup.Should().BeEmpty();
        _settings.DidNotReceive().Add(Arg.Any<WmsUserSetting>());
    }

    [Fact]
    public async Task Order_group_without_user_list_is_saved_without_check()
    {
        var unknown = Guid.Parse("7a000000-0000-4000-8000-0000000000fe");

        var result = await new SetWmsUserOrderGroupHandler(_settings, Names(available: false), User(WmsPermissions.ScannerSetupEdit))
            .Handle(new SetWmsUserOrderGroup(unknown, "ZH"), default);

        result.IsSuccess.Should().BeTrue();
        _settings.Received(1).Add(Arg.Is<WmsUserSetting>(setting => setting.UserId == unknown && setting.OrderGroup == "ZH"));
    }

    [Fact]
    public async Task User_settings_list_names_and_sorts_by_name()
    {
        var stranger = Guid.Parse("7a000000-0000-4000-8000-0000000000fd");
        _settings.ListAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([
            WmsUserSetting.Create(Guid.CreateVersion7(), UserId, "ZH"),
            WmsUserSetting.Create(Guid.CreateVersion7(), stranger, "IET"),
        ]);

        var result = await new ListWmsUserSettingsHandler(_settings, Names(), User(WmsPermissions.ScannerSetupView))
            .Handle(new ListWmsUserSettings(), default);
        var forbidden = await new ListWmsUserSettingsHandler(_settings, Names(), User(WmsPermissions.ScannerSetupEdit))
            .Handle(new ListWmsUserSettings(), default);

        result.Value.Should().Equal(
            new WmsUserSettingDto(stranger, string.Empty, string.Empty, "IET"),
            new WmsUserSettingDto(UserId, "Muster Hans", "MH", "ZH"));
        forbidden.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        await _settings.Received(1).ListAsync(WmsClientLimits.MaxUserSettings, Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Client_input_is_checked_for_required_fields_and_limits()
    {
        var validator = new SaveWmsClientValidator();
        var valid = new SaveWmsClient(null, null, Input());
        var missing = new SaveWmsClient(Guid.Parse("7a000000-0000-4000-8000-0000000000c1"), null,
            Input(number: 0) with { Abbreviation = string.Empty, Name = string.Empty, CustomerId = Guid.Empty, Email = "kein-mail" });
        var texts = new SaveWmsClient(null, null, Input() with
        {
            Texts = [new WmsClientTextDto("de", "A", "B", "C", "D"), new WmsClientTextDto("DE", "A", "B", "C", "D"), new WmsClientTextDto("es", "A", "B", "C", "D")],
            Notes = new string('x', WmsClientLimits.MaxNotesLength + 1),
        });

        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();
        var result = validator.TestValidate(missing);
        result.ShouldHaveValidationErrorFor(command => command.ExpectedVersion);
        result.ShouldHaveValidationErrorFor(command => command.Input.Number);
        result.ShouldHaveValidationErrorFor(command => command.Input.Abbreviation);
        result.ShouldHaveValidationErrorFor(command => command.Input.Name);
        result.ShouldHaveValidationErrorFor(command => command.Input.CustomerId);
        result.ShouldHaveValidationErrorFor(command => command.Input.Email);
        var textResult = validator.TestValidate(texts);
        textResult.ShouldHaveValidationErrorFor(command => command.Input.Texts);
        textResult.ShouldHaveValidationErrorFor(command => command.Input.Notes);
    }

    [Fact]
    public void Branch_search_and_order_group_inputs_are_bounded()
    {
        var branch = new SaveWmsClientBranchValidator().TestValidate(
            new SaveWmsClientBranch(Guid.Empty, Guid.Empty, 0, new string('A', WmsValues.AbbreviationMaxLength + 1), string.Empty, string.Empty));
        var search = new SearchWmsClientsValidator().TestValidate(
            new SearchWmsClients(new string('s', WmsClientLimits.MaxSearchLength + 1), false, WmsClientLimits.MaxPage + 1, 50));
        var group = new SetWmsUserOrderGroupValidator().TestValidate(
            new SetWmsUserOrderGroup(Guid.Empty, new string('g', WmsValues.OrderGroupMaxLength + 1)));
        var emptyGroup = new SetWmsUserOrderGroupValidator().TestValidate(new SetWmsUserOrderGroup(UserId, string.Empty));

        branch.ShouldHaveValidationErrorFor(command => command.ClientId);
        branch.ShouldHaveValidationErrorFor(command => command.BranchId);
        branch.ShouldHaveValidationErrorFor(command => command.Number);
        branch.ShouldHaveValidationErrorFor(command => command.Name);
        branch.ShouldHaveValidationErrorFor(command => command.Abbreviation);
        search.ShouldHaveValidationErrorFor(query => query.Search);
        search.ShouldHaveValidationErrorFor(query => query.Page);
        group.ShouldHaveValidationErrorFor(command => command.UserId);
        group.ShouldHaveValidationErrorFor(command => command.OrderGroup);
        emptyGroup.ShouldNotHaveAnyValidationErrors();
    }
}
