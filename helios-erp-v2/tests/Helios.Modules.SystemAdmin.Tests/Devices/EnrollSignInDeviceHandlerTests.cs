using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Identity.Devices;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Security;

namespace Helios.Modules.SystemAdmin.Tests.Devices;

/// <summary>Einrichten eines Handgeräts mit dem Einmalcode der Verwaltung (WR-S04).</summary>
public sealed class EnrollSignInDeviceHandlerTests
{
    private readonly DeviceWorld _world = new();

    private EnrollSignInDeviceHandler CreateHandler() => new(_world.Devices, _world.Store, _world.Clock, _world.Options);

    /// <summary>Neues Gerät mit offenem Einmalcode; liefert Gerät und Code zur Anzeige.</summary>
    private (SignInDevice Device, string Code) DeviceWithCode(string name = "Scanner Lager 2")
    {
        var device = _world.AddDevice(name);
        var (code, hash) = EnrollmentCodes.Create();
        device.IssueEnrollmentCode(hash, _world.Clock.UtcNow.Add(_world.Options.EnrollmentCodeValidity));
        return (device, code);
    }

    [Fact]
    public async Task Gueltiger_Code_richtet_das_Geraet_ein_und_ist_danach_verbraucht()
    {
        var (device, code) = DeviceWithCode();
        _world.Options.EnvironmentLabel = "Test";

        var result = await CreateHandler().Handle(new EnrollSignInDevice(code.ToLowerInvariant(), "Scanner"), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.DeviceName.Should().Be("Scanner Lager 2");
        result.Value.CompanyName.Should().Be(_world.Company.Name);
        result.Value.EnvironmentLabel.Should().Be("Test");
        SessionTokens.HasValidFormat(result.Value.DeviceSecret).Should().BeTrue();
        device.SecretHash.Should().Be(SessionTokens.Hash(result.Value.DeviceSecret), "gespeichert ist nur der Hash");
        device.EnrollmentCodeHash.Should().BeNull();

        var again = await CreateHandler().Handle(new EnrollSignInDevice(code, "Scanner"), CancellationToken.None);
        ShouldBeInvalidCode(again);
    }

    [Fact]
    public async Task Eingerichtetes_Geraet_meldet_mit_seinem_Geheimnis_an()
    {
        var (_, code) = DeviceWithCode();
        var enrolled = await CreateHandler().Handle(new EnrollSignInDevice(code, null), CancellationToken.None);

        var signIn = await _world.CreateSignInHandler()
            .Handle(_world.SignInCommand() with { DeviceSecret = enrolled.Value.DeviceSecret }, CancellationToken.None);

        signIn.IsSuccess.Should().BeTrue();
        signIn.Value.Session.DeviceName.Should().Be("Scanner Lager 2");
    }

    [Fact]
    public async Task Abgelaufener_Code_richtet_nichts_ein()
    {
        var (device, code) = DeviceWithCode();
        _world.Clock.Advance(_world.Options.EnrollmentCodeValidity);

        var result = await CreateHandler().Handle(new EnrollSignInDevice(code, null), CancellationToken.None);

        ShouldBeInvalidCode(result);
        device.IsEnrolled.Should().BeFalse();
    }

    [Theory]
    [InlineData("ABCD-EFGU")]
    [InlineData("1234")]
    [InlineData("nicht ein Code, sondern ein langer Text")]
    public async Task Eingabe_die_kein_Code_sein_kann_wird_abgelehnt(string input)
    {
        var result = await CreateHandler().Handle(new EnrollSignInDevice(input, null), CancellationToken.None);

        ShouldBeInvalidCode(result);
    }

    [Fact]
    public async Task Neu_einrichten_beendet_die_Sitzungen_und_das_alte_Geheimnis_gilt_nicht_mehr()
    {
        var signedIn = await _world.SignInAsync();
        var (code, hash) = EnrollmentCodes.Create();
        _world.Device.IssueEnrollmentCode(hash, _world.Clock.UtcNow.AddMinutes(15));

        var result = await CreateHandler().Handle(new EnrollSignInDevice(code, null), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _world.SessionOf(signedIn).EndReason.Should().Be(SessionEndReason.DeviceBlocked);
        var withOldSecret = await _world.CreateSignInHandler().Handle(_world.SignInCommand(), CancellationToken.None);
        withOldSecret.Errors[0].Message.Should().Be(DeviceSignInMessages.DeviceNotRegistered);
    }

    [Fact]
    public async Task Firma_ohne_Anmeldung_richtet_kein_Geraet_ein()
    {
        var closed = _world.Identity.AddCompany("Geschlossen AG", isLoginAllowed: false);
        var device = _world.AddDevice("Scanner Geschlossen", closed);
        var (code, hash) = EnrollmentCodes.Create();
        device.IssueEnrollmentCode(hash, _world.Clock.UtcNow.AddMinutes(15));

        var result = await CreateHandler().Handle(new EnrollSignInDevice(code, null), CancellationToken.None);

        ShouldBeInvalidCode(result);
        device.IsEnrolled.Should().BeFalse();
    }

    private static void ShouldBeInvalidCode(FluentResults.Result<DeviceEnrollmentResult> result)
    {
        result.IsFailed.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>().Subject;
        error.Message.Should().Be(DeviceSignInMessages.EnrollmentInvalid);
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(DeviceSignInMessages.EnrollmentInvalidRule);
    }
}
