using System.Text.Json;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;

// Adressbuch, Einstellungen und Ausgangsliste je Lagerkunde (Entwurf «Kundenportal» 3.2, 3.7).

/// <summary>Tabelle <c>warehouse.wms_portal_addresses</c>.</summary>
internal sealed class PortalAddressConfiguration : IEntityTypeConfiguration<PortalAddress>
{
    public const string TableName = "wms_portal_addresses";
    public const string NumberIndex = "ix_wms_portal_addresses_client_number";
    public const string NameIndex = "ix_wms_portal_addresses_client_name";
    public const string ZipIndex = "ix_wms_portal_addresses_client_zip";
    public const string LegacyIndex = "ix_wms_portal_addresses_tenant_legacy";

    public void Configure(EntityTypeBuilder<PortalAddress> builder)
    {
        builder.ConfigureWmsRow<PortalAddress, PortalAddressId>(TableName);
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_wms_portal_addresses_number", "number >= 1");
            table.HasCheckConstraint("ck_wms_portal_addresses_building_number", "building_number IS NULL OR building_number >= 0");
        });

        builder.Property(address => address.WmsClientId).IsRequired();
        builder.Property(address => address.Number).IsRequired();
        builder.Property(address => address.BuildingNumber);
        builder.Property(address => address.ShortName).IsWmsText(PortalLimits.AddressShortNameMaxLength);
        builder.Property(address => address.Name).IsWmsText(PortalLimits.AddressNameMaxLength);
        builder.Property(address => address.FirstName).IsWmsText(PortalLimits.AddressFirstNameMaxLength);
        builder.Property(address => address.AddressLine1).IsWmsText(PortalLimits.AddressLineMaxLength);
        builder.Property(address => address.AddressLine2).IsWmsText(PortalLimits.AddressLineMaxLength);
        builder.Property(address => address.AddressLine3).IsWmsText(PortalLimits.AddressLineMaxLength);
        builder.Property(address => address.BuildingCode).IsWmsText(PortalLimits.BuildingCodeMaxLength);
        builder.Property(address => address.Zip).IsWmsText(PortalLimits.ZipMaxLength);
        builder.Property(address => address.City).IsWmsText(PortalLimits.CityMaxLength);
        builder.Property(address => address.CountryId);
        builder.Property(address => address.Phone).IsWmsText(PortalLimits.PhoneMaxLength);
        builder.Property(address => address.Mobile).IsWmsText(PortalLimits.PhoneMaxLength);
        builder.Property(address => address.Email).IsWmsText(PortalLimits.EmailMaxLength);
        builder.Property(address => address.Web).IsWmsText(PortalLimits.WebMaxLength);
        builder.Property(address => address.IsActive).IsRequired();
        builder.Property(address => address.LegacyId);
        builder.Ignore(address => address.Data);

        builder.HasIndex(address => new { address.WmsClientId, address.Number }, NumberIndex)
            .IsUnique()
            .HasFilter(WmsModelBuilding.NotDeletedFilter);

        // Suche nach Name und PLZ (WR-P27).
        builder.HasIndex(address => new { address.WmsClientId, address.Name }, NameIndex);
        builder.HasIndex(address => new { address.WmsClientId, address.Zip }, ZipIndex);

        builder.HasIndex(address => new { address.TenantId, address.LegacyId }, LegacyIndex)
            .IsUnique()
            .HasFilter(WmsModelBuilding.LegacyIdFilter);
    }
}

/// <summary>Tabelle <c>warehouse.wms_portal_client_settings</c>.</summary>
internal sealed class PortalClientSettingsConfiguration : IEntityTypeConfiguration<PortalClientSettings>
{
    public const string TableName = "wms_portal_client_settings";
    public const string ClientIndex = "ix_wms_portal_client_settings_client";
    public const string LegacyIndex = "ix_wms_portal_client_settings_tenant_legacy";

    public void Configure(EntityTypeBuilder<PortalClientSettings> builder)
    {
        builder.ConfigureWmsRow<PortalClientSettings, PortalClientSettingsId>(TableName);

        builder.Property(settings => settings.WmsClientId).IsRequired();
        builder.Property(settings => settings.IsEnabled).IsRequired();
        builder.Property(settings => settings.ConfirmationRecipients)
            .HasConversion(PortalRecipientsConversion.Converter, PortalRecipientsConversion.Comparer)
            .HasMaxLength(PortalLimits.RecipientsMaxLength)
            .UsePropertyAccessMode(PropertyAccessMode.Property)
            .IsRequired();
        builder.Property(settings => settings.ConfirmationText).HasColumnType("text");
        builder.Property(settings => settings.ShowItemPrices).IsRequired();
        builder.Property(settings => settings.LegacyId);

        builder.HasIndex(settings => settings.WmsClientId, ClientIndex)
            .IsUnique()
            .HasFilter(WmsModelBuilding.NotDeletedFilter);
        builder.HasIndex(settings => new { settings.TenantId, settings.LegacyId }, LegacyIndex)
            .IsUnique()
            .HasFilter(WmsModelBuilding.LegacyIdFilter);
    }
}

/// <summary>Tabelle <c>warehouse.wms_portal_notifications</c>: Ausgangsliste (E-P5).</summary>
internal sealed class PortalNotificationConfiguration : IEntityTypeConfiguration<PortalNotification>
{
    public const string TableName = "wms_portal_notifications";
    public const string DueIndex = "ix_wms_portal_notifications_due";
    public const string OrderIndex = "ix_wms_portal_notifications_order";
    public const string ClientIndex = "ix_wms_portal_notifications_client_status";
    public const string ClientCreatedIndex = "ix_wms_portal_notifications_client_created";

    public void Configure(EntityTypeBuilder<PortalNotification> builder)
    {
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_wms_portal_notifications_kind", "kind BETWEEN 1 AND 6");
            table.HasCheckConstraint("ck_wms_portal_notifications_status", "status BETWEEN 1 AND 4");
            table.HasCheckConstraint("ck_wms_portal_notifications_variant", "(kind <= 3) = (variant IS NOT NULL) AND (variant IS NULL OR variant BETWEEN 1 AND 4)");
            table.HasCheckConstraint("ck_wms_portal_notifications_snapshot", "kind > 3 OR snapshot IS NOT NULL");
            table.HasCheckConstraint("ck_wms_portal_notifications_attempts", "attempts >= 0");
        });
        builder.HasKey(notification => notification.Id);
        builder.Property(notification => notification.Id).IsGuidId();
        builder.Property(notification => notification.Version).IsRowVersionToken();
        builder.Property(notification => notification.TenantId).IsRequired();
        builder.Property(notification => notification.WmsClientId).IsRequired();
        builder.Property(notification => notification.Kind).HasConversion<short>().IsRequired();
        builder.Property(notification => notification.Variant).HasConversion<short?>();
        builder.Property(notification => notification.IsUrgent).IsRequired();
        builder.Property(notification => notification.OrderId);
        builder.Property(notification => notification.TaskId);
        builder.Property(notification => notification.AccountId).IsOptionalWmsReference();
        builder.Property(notification => notification.Snapshot)
            .HasConversion(PortalSnapshotConversion.Converter, PortalSnapshotConversion.Comparer)
            .HasColumnType(WmsModelBuilding.JsonColumnType);
        builder.Property(notification => notification.Status).HasConversion<short>().IsRequired();
        builder.Property(notification => notification.Attempts).IsRequired();
        builder.Property(notification => notification.NextAttemptAt);
        builder.Property(notification => notification.LastError).HasMaxLength(PortalLimits.LastErrorMaxLength);
        builder.Property(notification => notification.CreatedAt).IsRequired();
        builder.Property(notification => notification.SentAt);
        builder.Ignore(notification => notification.DomainEvents);

        // Fällige offene Benachrichtigungen (Versanddienst, WR-P55).
        builder.HasIndex(notification => new { notification.Status, notification.NextAttemptAt }, DueIndex)
            .HasFilter("status = 1");
        builder.HasIndex(notification => notification.OrderId, OrderIndex)
            .HasFilter("order_id IS NOT NULL");

        // Fehlgeschlagene Mails eines Lagerkunden (Bereich «Portal» der Maske «Lagerkunde», WR-P55); nicht in 3.7.
        builder.HasIndex(notification => new { notification.WmsClientId, notification.Status }, ClientIndex);

        // Interne Liste der Ausgangsliste je Lagerkunde, neueste zuerst, höchstens 200 (WP4 PortalNotificationReader); nicht in 3.7.
        builder.HasIndex(notification => new { notification.WmsClientId, notification.CreatedAt }, ClientCreatedIndex)
            .IsDescending(false, true);
    }
}

/// <summary>Empfänger der Bestätigung als Text «a@b.ch;c@d.ch» (wie <c>strOtherPagesTray</c>).</summary>
internal static class PortalRecipientsConversion
{
    public static readonly ValueConverter<IReadOnlyList<string>, string> Converter = new(
        recipients => string.Join(PortalClientSettings.RecipientSeparator, recipients),
        text => PortalClientSettings.SplitRecipients(text));

    public static readonly ValueComparer<IReadOnlyList<string>> Comparer = new(
        (left, right) => (left ?? Array.Empty<string>()).SequenceEqual(right ?? Array.Empty<string>()),
        recipients => string.Join(PortalClientSettings.RecipientSeparator, recipients).GetHashCode(StringComparison.Ordinal),
        recipients => recipients.ToList());
}

/// <summary>Momentaufnahme einer Auftragsmail als jsonb.</summary>
internal static class PortalSnapshotConversion
{
    public static readonly ValueConverter<PortalNotificationSnapshot?, string> Converter = new(
        snapshot => Serialize(snapshot),
        json => Deserialize(json));

    public static readonly ValueComparer<PortalNotificationSnapshot?> Comparer = new(
        (left, right) => Serialize(left) == Serialize(right),
        snapshot => Serialize(snapshot).GetHashCode(StringComparison.Ordinal),
        snapshot => snapshot == null ? null : Deserialize(Serialize(snapshot)));

    public static string Serialize(PortalNotificationSnapshot? snapshot) =>
        snapshot is null ? string.Empty : JsonSerializer.Serialize(snapshot, WmsModelBuilding.JsonOptions);

    public static PortalNotificationSnapshot Deserialize(string json) =>
        JsonSerializer.Deserialize<PortalNotificationSnapshot>(json, WmsModelBuilding.JsonOptions)
        ?? throw new InvalidOperationException("Die Momentaufnahme der Benachrichtigung ist leer.");
}
