using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence.Devices;

/// <summary>Tabelle <c>system_admin.sign_in_devices</c>: Handgeräte für die Anmeldung mit Personal-Nr. und PIN.</summary>
internal sealed class SignInDeviceConfiguration : IEntityTypeConfiguration<SignInDevice>
{
    /// <summary>Teilindex: das Geräte-Geheimnis (Hash) ist eindeutig; nur eingerichtete Geräte haben eines.</summary>
    public const string SecretHashIndexName = "ix_sign_in_devices_secret_hash";

    /// <summary>Teilindex: der Hash eines offenen Einmalcodes ist eindeutig.</summary>
    public const string EnrollmentCodeHashIndexName = "ix_sign_in_devices_enrollment_code_hash";

    /// <summary>Liste der Maske: die nicht gelöschten Geräte einer Firma nach Name.</summary>
    public const string TenantNameIndexName = "ix_sign_in_devices_tenant_id_name";

    public void Configure(EntityTypeBuilder<SignInDevice> builder)
    {
        builder.ToTable("sign_in_devices");

        builder.HasKey(device => device.Id);
        builder.Property(device => device.Id).IsGuidId();
        builder.Property(device => device.Version).IsRowVersionToken();

        builder.Property(device => device.Name).HasMaxLength(SignInDevice.NameMaxLength).IsRequired();
        builder.Property(device => device.Model).HasMaxLength(SignInDevice.ModelMaxLength).IsRequired();
        builder.Property(device => device.SerialNumber).HasMaxLength(SignInDevice.SerialNumberMaxLength).IsRequired();
        builder.Property(device => device.Note).HasMaxLength(SignInDevice.NoteMaxLength).IsRequired();

        builder.Property(device => device.SecretHash).HasMaxLength(SignInDevice.HashLength).IsFixedLength();
        builder.Property(device => device.EnrollmentCodeHash).HasMaxLength(SignInDevice.HashLength).IsFixedLength();

        // Der Fremdschlüssel auf den Benutzer steht in dessen Konfiguration.
        builder.Property(device => device.LastUserId).HasConversion(new GuidIdConverter<UserId>());

        builder.Property(device => device.CreatedBy).HasMaxLength(100).IsRequired();
        builder.Property(device => device.ModifiedBy).HasMaxLength(100);
        builder.Property(device => device.DeletedBy).HasMaxLength(100);

        builder.Ignore(device => device.IsEnrolled);
        builder.Ignore(device => device.DomainEvents);

        // Sitzungen an einem Gerät verweisen auf das Gerät. Geräte werden nie physisch gelöscht.
        builder.HasMany<Session>()
            .WithOne()
            .HasForeignKey(session => session.DeviceId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(device => device.SecretHash)
            .HasDatabaseName(SecretHashIndexName)
            .IsUnique()
            .HasFilter("secret_hash IS NOT NULL");

        builder.HasIndex(device => device.EnrollmentCodeHash)
            .HasDatabaseName(EnrollmentCodeHashIndexName)
            .IsUnique()
            .HasFilter("enrollment_code_hash IS NOT NULL");

        builder.HasIndex(device => new { device.TenantId, device.Name })
            .HasDatabaseName(TenantNameIndexName)
            .HasFilter("is_deleted = false");
    }
}
