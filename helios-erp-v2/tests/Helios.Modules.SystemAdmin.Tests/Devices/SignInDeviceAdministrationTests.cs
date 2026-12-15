using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Security;

namespace Helios.Modules.SystemAdmin.Tests.Devices;

/// <summary>Maske «Handgeräte»: Liste, Anlegen, Ändern, Einmalcode, Sperren.</summary>
public sealed class SignInDeviceAdministrationTests
{
    private readonly DeviceWorld _world = new();

    private DeviceAdminUser Viewer => _world.Admin(SignInDevicePermissions.View);

    private DeviceAdminUser Editor => _world.Admin(SignInDevicePermissions.View, SignInDevicePermissions.Edit);

    private DeviceAdminUser Blocker => _world.Admin(SignInDevicePermissions.View, SignInDevicePermissions.Delete);

    [Fact]
    public async Task Liste_zeigt_die_Geraete_der_eigenen_Firma_mit_letztem_Benutzer()
    {
        await _world.SignInAsync();
        var other = _world.Identity.AddCompany("Muster Logistik AG");
        _world.AddDevice("Scanner Logistik", other);
        var pending = _world.AddDevice("Scanner Lager 2");
        var (_, hash) = EnrollmentCodes.Create();
        pending.IssueEnrollmentCode(hash, _world.Clock.UtcNow.AddMinutes(15));

        var result = await new ListSignInDevicesHandler(_world.Devices, Viewer, _world.Clock).Handle(new ListSignInDevices(), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(device => device.Name).Should().Equal("Scanner Lager 1", "Scanner Lager 2");
        var first = result.Value[0];
        first.IsEnrolled.Should().BeTrue();
        first.LastUserName.Should().Be(_world.User.UserName);
        first.LastSeenAt.Should().Be(_world.Clock.UtcNow);
        first.EnrollmentExpiresAt.Should().BeNull();
        result.Value[1].IsEnrolled.Should().BeFalse();
        result.Value[1].EnrollmentExpiresAt.Should().Be(_world.Clock.UtcNow.AddMinutes(15));

        _world.Clock.Advance(TimeSpan.FromMinutes(16));
        var later = await new ListSignInDevicesHandler(_world.Devices, Viewer, _world.Clock).Handle(new ListSignInDevices(), CancellationToken.None);
        later.Value[1].EnrollmentExpiresAt.Should().BeNull("ein abgelaufener Code ist kein offener Code");
    }

    [Fact]
    public async Task Ohne_Recht_keine_Liste_und_keine_Aenderung()
    {
        var nobody = _world.Admin();

        var list = await new ListSignInDevicesHandler(_world.Devices, nobody, _world.Clock).Handle(new ListSignInDevices(), CancellationToken.None);
        var create = await new CreateSignInDeviceHandler(_world.Devices, Viewer).Handle(new CreateSignInDevice("Neu", null, null, null), CancellationToken.None);
        var block = await new BlockSignInDeviceHandler(_world.Devices, Editor, _world.Clock).Handle(new BlockSignInDevice(_world.Device.Id.Value), CancellationToken.None);

        list.Errors[0].Should().BeOfType<ForbiddenError>();
        create.Errors[0].Should().BeOfType<ForbiddenError>();
        block.Errors[0].Should().BeOfType<ForbiddenError>("Sperren verlangt das Recht «Löschen»");
        _world.Device.IsBlocked.Should().BeFalse();
    }

    [Fact]
    public async Task Anlegen_in_der_eigenen_Firma_mit_eindeutigem_Namen()
    {
        var handler = new CreateSignInDeviceHandler(_world.Devices, Editor);

        var created = await handler.Handle(new CreateSignInDevice("Scanner Rampe", "TC52", "SN-77", "Rampe Süd"), CancellationToken.None);
        var duplicate = await handler.Handle(new CreateSignInDevice(" scanner rampe ", null, null, null), CancellationToken.None);

        created.IsSuccess.Should().BeTrue();
        var device = _world.Devices.Devices.Single(entry => entry.Id.Value == created.Value);
        device.TenantId.Should().Be(_world.Company.Id.Value);
        device.Note.Should().Be("Rampe Süd");
        duplicate.Errors[0].Should().BeOfType<ConflictError>();
    }

    [Fact]
    public async Task Aendern_findet_kein_Geraet_einer_anderen_Firma()
    {
        var other = _world.Identity.AddCompany("Muster Logistik AG");
        var foreign = _world.AddDevice("Scanner Logistik", other);
        var handler = new UpdateSignInDeviceHandler(_world.Devices, Editor);

        var result = await handler.Handle(new UpdateSignInDevice(foreign.Id.Value, "Gekapert", null, null, null), CancellationToken.None);
        var own = await handler.Handle(new UpdateSignInDevice(_world.Device.Id.Value, "Scanner Lager 1", "TC57", "SN-9", "neu"), CancellationToken.None);

        result.Errors[0].Should().BeOfType<NotFoundError>();
        foreign.Name.Should().Be("Scanner Logistik");
        own.IsSuccess.Should().BeTrue("der eigene Name kollidiert nicht mit sich selbst");
        _world.Device.Model.Should().Be("TC57");
    }

    [Fact]
    public async Task Einmalcode_wird_einmal_gezeigt_und_gilt_15_Minuten()
    {
        var device = _world.AddDevice("Scanner Lager 2");
        var handler = new IssueDeviceEnrollmentCodeHandler(_world.Devices, Editor, _world.Clock, _world.Options);

        var result = await handler.Handle(new IssueDeviceEnrollmentCode(device.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.ExpiresAt.Should().Be(_world.Clock.UtcNow.AddMinutes(15));
        result.Value.Code.Should().HaveLength(9);
        device.EnrollmentCodeHash.Should().Be(EnrollmentCodes.HashOfInput(result.Value.Code));
    }

    [Fact]
    public async Task Gesperrtes_Geraet_erhaelt_keinen_Einmalcode()
    {
        _world.Device.Block(_world.Clock.UtcNow);
        var handler = new IssueDeviceEnrollmentCodeHandler(_world.Devices, Editor, _world.Clock, _world.Options);

        var result = await handler.Handle(new IssueDeviceEnrollmentCode(_world.Device.Id.Value), CancellationToken.None);

        result.Errors[0].Should().BeOfType<BusinessRuleError>();
        result.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("systemadmin.device.blocked");
    }

    [Fact]
    public async Task Sperren_beendet_die_Sitzungen_am_Geraet_und_nur_diese()
    {
        var onDevice = await _world.SignInAsync();
        var (desktop, _) = _world.Identity.OpenSession();

        var result = await new BlockSignInDeviceHandler(_world.Devices, Blocker, _world.Clock)
            .Handle(new BlockSignInDevice(_world.Device.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.Device.IsBlocked.Should().BeTrue();
        _world.SessionOf(onDevice).EndReason.Should().Be(SessionEndReason.DeviceBlocked);
        desktop.EndedAt.Should().BeNull();

        var unblock = await new UnblockSignInDeviceHandler(_world.Devices, Blocker)
            .Handle(new UnblockSignInDevice(_world.Device.Id.Value), CancellationToken.None);
        unblock.IsSuccess.Should().BeTrue();
        (await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Geheimnis_und_Code_gehoeren_nicht_in_die_Liste()
    {
        var properties = typeof(SignInDeviceDto).GetProperties().Select(property => property.Name);

        properties.Should().NotContain(name => name.Contains("Hash", StringComparison.Ordinal) || name.Contains("Secret", StringComparison.Ordinal));
        SessionTokens.HasValidFormat(_world.DeviceSecret).Should().BeTrue();
    }
}
