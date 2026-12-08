using FluentAssertions;
using FluentResults;
using FluentValidation.TestHelper;
using Helios.Modules.Warehouse.Application.Rental.Accounts;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Printing;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Tests.Rental.Domain;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Rental.Accounts;

/// <summary>«Festpreis je Periode» an der Mietposition (Reg. C-091): Domäne, Befehl, Lesesicht und Druck.</summary>
public sealed class RentFixedPriceTests
{
    private readonly RentAccountTestKit _kit = new();
    private readonly FakeRentLines _lines = new();

    [Fact]
    public void Festpreis_setzen_und_entfernen_laesst_Menge_und_Journal_unveraendert()
    {
        var line = RentSamples.Line();
        line.Deliver(RentJournalEntryId.New(), 7m, new DateOnly(2026, 11, 3), "Lieferung", RentEntrySource.Manual, null, null, RentSamples.Now);

        line.SetFixedPricePerPeriod(250m);
        line.FixedPricePerPeriod.Should().Be(250m);
        line.SetFixedPricePerPeriod(0m);
        line.FixedPricePerPeriod.Should().Be(0m, "0 heisst: ohne Betrag verrechnen, nicht «kein Festpreis»");
        line.SetFixedPricePerPeriod(null);

        line.FixedPricePerPeriod.Should().BeNull();
        line.Quantity.Should().Be(7m);
        line.Entries.Should().ContainSingle();
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(10.005)]
    [InlineData(100000000)]
    public void Festpreis_negativ_mit_drei_Stellen_oder_zu_gross_wird_abgelehnt(double value)
    {
        var line = RentSamples.Line();
        var price = (decimal)value;

        var set = () => line.SetFixedPricePerPeriod(price);

        set.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.FixedPriceInvalid);
        line.FixedPricePerPeriod.Should().BeNull();
        RentalValues.IsValidFixedPrice(price).Should().BeFalse();
        RentalValues.IsValidFixedPrice(RentalValues.FixedPriceMax).Should().BeTrue();
    }

    [Fact]
    public void Auf_geschlossener_Position_kein_Festpreis()
    {
        var line = RentSamples.Line();
        line.Deliver(RentJournalEntryId.New(), 2m, new DateOnly(2026, 11, 3), "Lieferung", RentEntrySource.Manual, null, null, RentSamples.Now);
        line.Close(RentCloseReason.Manual, RentSamples.Now);

        var set = () => line.SetFixedPricePerPeriod(100m);

        set.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(RentalRules.LineClosed);
        RentLineRules.CanSetFixedPrice(line).Should().BeFalse();
    }

    [Fact]
    public void Pruefung_der_Eingabe()
    {
        var validator = new SetRentLineFixedPriceValidator();
        var valid = new SetRentLineFixedPrice(Guid.NewGuid(), 0, 120.5m);

        validator.TestValidate(valid).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(valid with { FixedPricePerPeriod = null }).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(valid with { FixedPricePerPeriod = -1m }).ShouldHaveValidationErrorFor(command => command.FixedPricePerPeriod);
        validator.TestValidate(valid with { FixedPricePerPeriod = 1.005m }).ShouldHaveValidationErrorFor(command => command.FixedPricePerPeriod);
        validator.TestValidate(valid with { LineId = Guid.Empty }).ShouldHaveValidationErrorFor(command => command.LineId);
    }

    [Fact]
    public async Task Befehl_setzt_und_entfernt_mit_Recht_manage()
    {
        var line = Line();
        var handler = Handler(RentAccountTestKit.User(RentalPermissions.Manage));

        var set = await handler.Handle(new SetRentLineFixedPrice(line.Id.Value, line.Version, 180m), CancellationToken.None);
        line.FixedPricePerPeriod.Should().Be(180m);
        var removed = await handler.Handle(new SetRentLineFixedPrice(line.Id.Value, line.Version, null), CancellationToken.None);

        set.IsSuccess.Should().BeTrue();
        removed.IsSuccess.Should().BeTrue();
        line.FixedPricePerPeriod.Should().BeNull();
        line.Quantity.Should().Be(5m);
    }

    [Fact]
    public async Task Befehl_verlangt_manage_die_Versionsmarke_und_eine_bekannte_Position()
    {
        var line = Line();

        var forbidden = await Handler(RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Edit))
            .Handle(new SetRentLineFixedPrice(line.Id.Value, line.Version, 10m), CancellationToken.None);
        var outdated = await Handler(RentAccountTestKit.User(RentalPermissions.Manage))
            .Handle(new SetRentLineFixedPrice(line.Id.Value, line.Version + 1, 10m), CancellationToken.None);
        var missing = await Handler(RentAccountTestKit.User(RentalPermissions.Manage))
            .Handle(new SetRentLineFixedPrice(Guid.NewGuid(), 0, 10m), CancellationToken.None);

        forbidden.Errors.Single().Should().BeOfType<ForbiddenError>();
        outdated.Errors.Single().Should().BeOfType<ConflictError>();
        missing.Errors.Single().Should().BeOfType<NotFoundError>();
        line.FixedPricePerPeriod.Should().BeNull();
    }

    [Fact]
    public async Task Kundenlager_und_fremder_Bereich_sind_nicht_gefunden_R20_R21()
    {
        var storage = Line(account: _kit.StorageAccount());
        var foreign = Line(departmentId: RentAccountTestKit.OtherDepartmentId);
        var administrator = RentAccountTestKit.User(RentalPermissions.Manage, RentalPermissions.Administrator);
        var user = RentAccountTestKit.User(RentalPermissions.Manage);

        var onStorage = await Handler(administrator).Handle(new SetRentLineFixedPrice(storage.Id.Value, storage.Version, 10m), CancellationToken.None);
        var onForeign = await Handler(user).Handle(new SetRentLineFixedPrice(foreign.Id.Value, foreign.Version, 10m), CancellationToken.None);
        var asAdministrator = await Handler(administrator).Handle(new SetRentLineFixedPrice(foreign.Id.Value, foreign.Version, 10m), CancellationToken.None);

        onStorage.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        onForeign.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        storage.FixedPricePerPeriod.Should().BeNull();
        asAdministrator.IsSuccess.Should().BeTrue();
        foreign.FixedPricePerPeriod.Should().Be(10m);
    }

    [Fact]
    public async Task Geschlossene_Position_meldet_statt_still_nichts_zu_tun()
    {
        var line = Line();
        line.Close(RentCloseReason.Manual, RentSamples.Now);

        var result = await Handler(RentAccountTestKit.User(RentalPermissions.Manage))
            .Handle(new SetRentLineFixedPrice(line.Id.Value, line.Version, 10m), CancellationToken.None);

        RuleOf(result).Should().Be(RentalErrors.LineClosedRule);
        result.Errors.Single().Message.Should().Contain("geschlossen");
        line.FixedPricePerPeriod.Should().BeNull();
    }

    [Fact]
    public async Task Lesesicht_liefert_Festpreis_Raster_und_ob_er_gesetzt_werden_darf()
    {
        var open = Line();
        open.SetFixedPricePerPeriod(95.5m);
        var closed = Line();
        closed.Close(RentCloseReason.Manual, RentSamples.Now);
        var keys = new[] { RentAccountTestKit.KeyOf(open), RentAccountTestKit.KeyOf(closed) };

        var manager = await _kit.LoadHandler(RentAccountTestKit.User(RentalPermissions.View, RentalPermissions.Manage))
            .Handle(new LoadRentAccounts(keys), CancellationToken.None);
        var reader = await _kit.LoadHandler(RentAccountTestKit.User(RentalPermissions.View)).Handle(new LoadRentAccounts(keys), CancellationToken.None);

        var lines = manager.Value.SelectMany(account => account.Lines).ToDictionary(line => line.Id);
        lines[open.Id.Value].Should().Match<RentLineDto>(line => line.FixedPricePerPeriod == 95.5m && line.CanSetFixedPrice && !line.IsWarehouseRent);
        lines[closed.Id.Value].Should().Match<RentLineDto>(line => line.FixedPricePerPeriod == null && !line.CanSetFixedPrice);
        reader.Value.SelectMany(account => account.Lines).Should().OnlyContain(line => !line.CanSetFixedPrice);
    }

    [Fact]
    public void Druck_zeigt_den_Festpreis_nur_wenn_gesetzt()
    {
        var line = RentSamples.Line();

        RentAccountPrintComposer.FixedPriceText(line).Should().BeEmpty();
        line.SetFixedPricePerPeriod(250m);
        RentAccountPrintComposer.FixedPriceText(line).Should().Be("Festpreis CHF 250.00 je Periode");
        RentAccountPrintComposer.Money(0.5m).Should().Be("0.50");
    }

    private RentAccountLine Line(RentAccount? account = null, Guid? departmentId = null)
    {
        var line = _kit.Line(delivered: 5m, orderId: Guid.NewGuid(), departmentId: departmentId, account: account);
        _lines.Lines.Add(line);
        return line;
    }

    private SetRentLineFixedPriceHandler Handler(ICurrentUser user) => new(_lines, _kit.Store, _kit.Names, user);

    private static string? RuleOf(IResultBase result) =>
        result.Errors.SingleOrDefault()?.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) == true ? rule as string : null;
}
