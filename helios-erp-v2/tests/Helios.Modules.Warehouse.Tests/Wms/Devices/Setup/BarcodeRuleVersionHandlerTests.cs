using FluentAssertions;
using FluentResults;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Helios.Modules.Warehouse.Application.Wms.Devices.Setup;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Primitives;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Wms.Clients.WmsMasterDataKit;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Setup;

/// <summary>
/// Versionsmarke der Barcode-Regeln in der Maske «Handscanner» (Abgleich T3, S5 P5): Die Liste liefert sie, Ändern und
/// Löschen nennen sie; weicht sie ab, meldet der Server einen Konflikt (409) mit eigener Regel, statt den letzten
/// Schreiber gewinnen zu lassen. Alle Werte frei erfunden.
/// </summary>
public sealed class BarcodeRuleVersionHandlerTests
{
    private static readonly Guid ClientId = Guid.Parse("5e000000-0000-4000-8000-0000000000b1");
    private static readonly Guid DeletedClientId = Guid.Parse("5e000000-0000-4000-8000-0000000000b2");

    private readonly IBarcodeRuleRepository _rules = Substitute.For<IBarcodeRuleRepository>();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();

    public BarcodeRuleVersionHandlerTests()
    {
        WmsClientInfo[] known =
        [
            new(ClientId, 7, "MUS", "Muster Lager", string.Empty, Guid.Empty, Guid.Empty, Guid.Empty, "ZH", true, false, null),
            new(DeletedClientId, 8, "ALT", "Alt Lager", string.Empty, Guid.Empty, Guid.Empty, Guid.Empty, "ZH", true, true, null),
        ];
        _clients.GetAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(known.FirstOrDefault(client => client.Id == call.Arg<Guid>())));
        _clients.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<WmsClientInfo>>([.. known.Where(client => call.Arg<IReadOnlyCollection<Guid>>().Contains(client.Id))]));
    }

    [Fact]
    public async Task Liste_liefert_die_Versionsmarke_jeder_Regel()
    {
        var first = Stored(10, "ima", version: 41);
        var second = Stored(20, "87", version: 7, clientId: ClientId);
        _rules.ListAllAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<BarcodeRule>>([second, first]));

        var result = await new ListBarcodeRulesHandler(_rules, _clients, User(WmsScannerPermissions.SetupView))
            .Handle(new ListBarcodeRules(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(rule => (rule.Pattern, rule.Version)).Should().Equal(("ima", 41u), ("87", 7u));
    }

    [Fact]
    public async Task Aendern_mit_passender_Marke_aendert_die_Regel()
    {
        var rule = Stored(10, "ima", version: 12);

        var result = await SaveHandler().Handle(Change(rule.Id, "imb", expectedVersion: 12), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(rule.Id);
        rule.Pattern.Should().Be("imb");
    }

    [Fact]
    public async Task Aendern_mit_abweichender_Marke_meldet_Konflikt_und_aendert_nichts()
    {
        var rule = Stored(10, "ima", version: 13);

        var result = await SaveHandler().Handle(Change(rule.Id, "imb", expectedVersion: 12), CancellationToken.None);

        ShouldBeRuleChanged(result);
        rule.Pattern.Should().Be("ima", "der letzte Schreiber gewinnt nicht mehr");
        rule.SortOrder.Should().Be(10);
    }

    [Fact]
    public async Task Konflikt_geht_vor_der_Pruefung_des_Lagerkunden()
    {
        var rule = Stored(10, "ima", version: 3);
        var command = Change(rule.Id, "ima", expectedVersion: 2) with { ClientId = DeletedClientId };

        var result = await SaveHandler().Handle(command, CancellationToken.None);

        ShouldBeRuleChanged(result);
        rule.ClientId.Should().BeNull();
    }

    [Fact]
    public async Task Aendern_einer_geloeschten_Regel_bleibt_nicht_gefunden()
    {
        var result = await SaveHandler().Handle(Change(Guid.NewGuid(), "ima", expectedVersion: 1), CancellationToken.None);

        result.HasError<NotFoundError>().Should().BeTrue();
        result.HasError<ConflictError>().Should().BeFalse();
    }

    [Fact]
    public async Task Anlegen_braucht_keine_Marke_und_achtet_nicht_auf_eine_mitgesandte()
    {
        BarcodeRule? added = null;
        _rules.When(rules => rules.Add(Arg.Any<BarcodeRule>())).Do(call => added = call.Arg<BarcodeRule>());
        var command = new SaveBarcodeRule(null, ClientId, 5, BarcodeMatchKind.Contains, "uzh", BarcodeTransform.None, true, string.Empty, 99);

        var result = await SaveHandler().Handle(command, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        added.Should().NotBeNull();
        added!.Pattern.Should().Be("uzh");
    }

    [Fact]
    public async Task Loeschen_mit_passender_Marke_loescht_mit_abweichender_meldet_Konflikt()
    {
        var current = Stored(10, "ima", version: 5);
        var changed = Stored(20, "uzh", version: 6);
        var handler = new DeleteBarcodeRuleHandler(_rules, User(WmsScannerPermissions.SetupDelete));

        var deleted = await handler.Handle(new DeleteBarcodeRule(current.Id, 5), CancellationToken.None);
        var stale = await handler.Handle(new DeleteBarcodeRule(changed.Id, 5), CancellationToken.None);

        deleted.IsSuccess.Should().BeTrue();
        _rules.Received(1).Remove(current);
        ShouldBeRuleChanged(stale);
        _rules.DidNotReceive().Remove(changed);
    }

    [Fact]
    public async Task Loeschen_einer_schon_geloeschten_Regel_bleibt_nicht_gefunden()
    {
        var result = await new DeleteBarcodeRuleHandler(_rules, User(WmsScannerPermissions.SetupDelete))
            .Handle(new DeleteBarcodeRule(Guid.NewGuid(), 1), CancellationToken.None);

        result.HasError<NotFoundError>().Should().BeTrue();
        _rules.DidNotReceive().Remove(Arg.Any<BarcodeRule>());
    }

    [Fact]
    public void Marke_ist_beim_Aendern_und_Loeschen_Pflicht_beim_Anlegen_nicht()
    {
        var id = Guid.Parse("5e000000-0000-4000-8000-0000000000c1");

        new SaveBarcodeRuleValidator().TestValidate(new SaveBarcodeRule(id, null, 1, BarcodeMatchKind.Contains, "ima", BarcodeTransform.None, true, string.Empty))
            .ShouldHaveValidationErrorFor(command => command.ExpectedVersion)
            .WithErrorMessage("Beim Ändern ist die Versionsmarke Pflicht.");
        new SaveBarcodeRuleValidator().TestValidate(Change(id, "ima", expectedVersion: ScannerSetupLimits.NoVersion))
            .ShouldHaveValidationErrorFor(command => command.ExpectedVersion);
        new SaveBarcodeRuleValidator().TestValidate(Change(id, "ima", expectedVersion: 12))
            .ShouldNotHaveAnyValidationErrors();
        new SaveBarcodeRuleValidator().TestValidate(new SaveBarcodeRule(null, null, 1, BarcodeMatchKind.Contains, "ima", BarcodeTransform.None, true, string.Empty))
            .ShouldNotHaveAnyValidationErrors();
        new DeleteBarcodeRuleValidator().TestValidate(new DeleteBarcodeRule(id, ScannerSetupLimits.NoVersion))
            .ShouldHaveValidationErrorFor(command => command.ExpectedVersion)
            .WithErrorMessage("Beim Löschen ist die Versionsmarke Pflicht.");
        new DeleteBarcodeRuleValidator().TestValidate(new DeleteBarcodeRule(id, 7))
            .ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task Ohne_Marke_gewinnt_auch_ohne_Pruefung_der_Pipeline_nicht_der_letzte_Schreiber()
    {
        // Nachprüfung BRV, Punkt 1: Ein Aufrufer ohne Pipeline (Haken, Werkzeug) lässt die Marke weg. Der Handler
        // vergleicht streng; die fehlende Marke (0) trägt keine gespeicherte Regel (xmin ist nie 0).
        var changed = Stored(10, "ima", version: 21);
        var deleted = Stored(20, "uzh", version: 22);

        var save = await SaveHandler().Handle(
            new SaveBarcodeRule(changed.Id, null, 15, BarcodeMatchKind.Contains, "imb", BarcodeTransform.None, true, string.Empty),
            CancellationToken.None);
        var delete = await new DeleteBarcodeRuleHandler(_rules, User(WmsScannerPermissions.SetupDelete))
            .Handle(new DeleteBarcodeRule(deleted.Id, ScannerSetupLimits.NoVersion), CancellationToken.None);

        ShouldBeRuleChanged(save);
        changed.Pattern.Should().Be("ima");
        changed.SortOrder.Should().Be(10);
        ShouldBeRuleChanged(delete);
        _rules.DidNotReceive().Remove(Arg.Any<BarcodeRule>());
    }

    [Fact]
    public void Konflikt_traegt_Regelname_und_Text_der_Maske()
    {
        var error = ScannerSetupErrors.RuleChanged();

        error.Message.Should().Be("Die Regel wurde inzwischen geändert. Bitte neu laden.");
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("wms.scanner.barcode_rule_changed");
        ScannerSetupRuleNames.RuleChanged.Should().Be("wms.scanner.barcode_rule_changed");
    }

    private SaveBarcodeRuleHandler SaveHandler() => new(_rules, _clients, User(WmsScannerPermissions.SetupEdit));

    private static SaveBarcodeRule Change(Guid id, string pattern, uint expectedVersion) =>
        new(id, null, 15, BarcodeMatchKind.Contains, pattern, BarcodeTransform.None, true, string.Empty, expectedVersion);

    /// <summary>Gespeicherte Regel mit der Marke, die sonst nur die Datenbank vergibt (<c>xmin</c>).</summary>
    private BarcodeRule Stored(int sortOrder, string pattern, uint version, Guid? clientId = null)
    {
        var rule = BarcodeRule.Create(Guid.CreateVersion7(), clientId, sortOrder, BarcodeMatchKind.Contains, pattern, BarcodeTransform.None, string.Empty);
        typeof(AggregateRoot<Guid>).GetProperty(nameof(AggregateRoot<Guid>.Version))!.SetValue(rule, version);
        _rules.GetAsync(rule.Id, Arg.Any<CancellationToken>()).Returns(Task.FromResult<BarcodeRule?>(rule));
        return rule;
    }

    private static void ShouldBeRuleChanged(IResultBase result)
    {
        result.IsFailed.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Subject;
        error.Message.Should().Be(ScannerSetupErrors.RuleChangedMessage);
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(ScannerSetupRuleNames.RuleChanged);
    }
}
