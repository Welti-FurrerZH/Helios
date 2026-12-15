using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence.Devices;
using Helios.Shared.Domain.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NSubstitute;

namespace Helios.Modules.SystemAdmin.Tests.Devices;

/// <summary>
/// Tabellen, Spalten und Indizes der Anmeldung am Gerät, wie sie die Migration <c>DeviceSignIn</c>
/// anlegen muss. Modell ohne Datenbank; eine Verbindung wird nie geöffnet.
/// </summary>
public sealed class SignInDeviceModelTests
{
    private static IModel Model()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.HasTenant.Returns(false);
        var options = new DbContextOptionsBuilder<SystemAdminDbContext>()
            .UseNpgsql("Host=model-only.invalid;Database=helios_model_only")
            .Options;
        using var context = new SystemAdminDbContext(options, tenantContext);
        return context.GetService<IDesignTimeModel>().Model;
    }

    private static IEntityType Entity<T>(IModel model) =>
        model.FindEntityType(typeof(T)) ?? throw new InvalidOperationException($"{typeof(T).Name} fehlt im Modell.");

    [Fact]
    public void Tabelle_der_Geraete_mit_Spalten_und_eindeutigen_Teilindizes()
    {
        var device = Entity<SignInDevice>(Model());

        device.GetTableName().Should().Be("sign_in_devices");
        device.GetSchema().Should().Be("system_admin");
        device.GetProperties().Select(property => property.GetColumnName()).Should().Contain(new[]
        {
            "id", "tenant_id", "name", "model", "serial_number", "note", "secret_hash", "enrollment_code_hash",
            "enrollment_expires_at", "enrolled_at", "is_blocked", "blocked_at", "last_seen_at", "last_user_id",
            "created_at", "created_by", "modified_at", "modified_by", "is_deleted", "deleted_at", "deleted_by",
        });
        device.FindProperty(nameof(SignInDevice.SecretHash))!.GetMaxLength().Should().Be(64);
        device.FindProperty(nameof(SignInDevice.Name))!.GetMaxLength().Should().Be(100);
        device.FindProperty(nameof(SignInDevice.Note))!.GetMaxLength().Should().Be(200);

        var secret = device.GetIndexes().Single(index => index.GetDatabaseName() == SignInDeviceConfiguration.SecretHashIndexName);
        secret.IsUnique.Should().BeTrue();
        secret.GetFilter().Should().Be("secret_hash IS NOT NULL");

        var code = device.GetIndexes().Single(index => index.GetDatabaseName() == SignInDeviceConfiguration.EnrollmentCodeHashIndexName);
        code.IsUnique.Should().BeTrue();
        code.GetFilter().Should().Be("enrollment_code_hash IS NOT NULL");

        var list = device.GetIndexes().Single(index => index.GetDatabaseName() == SignInDeviceConfiguration.TenantNameIndexName);
        list.Properties.Select(property => property.GetColumnName()).Should().Equal("tenant_id", "name");
    }

    [Fact]
    public void Benutzer_tragen_den_PIN_Hash_und_sind_ueber_die_Personal_Nr_auffindbar()
    {
        var user = Entity<User>(Model());

        user.GetProperties().Select(property => property.GetColumnName())
            .Should().Contain(new[] { "device_pin_hash", "device_pin_set_at", "device_pin_must_change" });
        user.FindProperty(nameof(User.HasDevicePin)).Should().BeNull();

        var index = user.GetIndexes().Single(candidate => candidate.GetDatabaseName() == "ix_users_abacus_number");
        index.GetFilter().Should().Be("abacus_number IS NOT NULL");
        index.IsUnique.Should().BeFalse("übernommene Benutzer können dieselbe Nummer tragen");
    }

    [Fact]
    public void Sitzungen_verweisen_auf_das_Geraet()
    {
        var model = Model();
        var session = Entity<Session>(model);

        session.FindProperty(nameof(Session.DeviceId))!.GetColumnName().Should().Be("device_id");
        session.FindProperty(nameof(Session.DeviceId))!.IsNullable.Should().BeTrue();
        var index = session.GetIndexes().Single(candidate => candidate.GetDatabaseName() == "ix_sessions_device_id_expires_at");
        index.Properties.Select(property => property.GetColumnName()).Should().Equal("device_id", "expires_at");

        var foreignKey = session.GetForeignKeys().Single(key => key.PrincipalEntityType.ClrType == typeof(SignInDevice));
        foreignKey.DeleteBehavior.Should().Be(DeleteBehavior.Restrict);
        foreignKey.GetConstraintName().Should().Be("fk_sessions_sign_in_devices_device_id");

        var lastUser = Entity<SignInDevice>(model).GetForeignKeys().Single(key => key.PrincipalEntityType.ClrType == typeof(User));
        lastUser.Properties.Single().GetColumnName().Should().Be("last_user_id");
        lastUser.DeleteBehavior.Should().Be(DeleteBehavior.Restrict);
    }
}
