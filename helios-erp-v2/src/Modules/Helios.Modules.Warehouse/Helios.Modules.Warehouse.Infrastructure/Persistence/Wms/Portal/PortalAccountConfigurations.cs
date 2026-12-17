using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;

// Tabellen der Konten, Rollen und Rechte des Kundenportals (Entwurf «Kundenportal» 3.2, Indizes 3.7). Namen in snake_case
// und die Abfragefilter (Mandant, gelöscht) setzt HeliosDbContext; Indexnamen ausdrücklich. Zwischen den Aggregaten keine
// Fremdschlüssel (weiches Löschen, Muster WMS-Kern); nur die Zeilen der Rechte hängen am Kopf.

/// <summary>Tabelle <c>warehouse.wms_portal_roles</c>.</summary>
internal sealed class PortalRoleConfiguration : IEntityTypeConfiguration<PortalRole>
{
    public const string TableName = "wms_portal_roles";
    public const string NumberIndex = "ix_wms_portal_roles_tenant_number";
    public const string LegacyIndex = "ix_wms_portal_roles_tenant_legacy";

    public void Configure(EntityTypeBuilder<PortalRole> builder)
    {
        builder.ConfigureWmsRow<PortalRole, PortalRoleId>(TableName);
        builder.ToTable(TableName, table => table.HasCheckConstraint("ck_wms_portal_roles_number", "number >= 1"));

        builder.Property(role => role.Number).IsRequired();
        builder.Property(role => role.Name).IsWmsText(PortalLimits.RoleNameMaxLength);
        builder.Property(role => role.Description).HasColumnType("text").IsRequired();
        builder.Property(role => role.IsActive).IsRequired();
        builder.Property(role => role.LegacyId);

        builder.HasIndex(role => new { role.TenantId, role.Number }, NumberIndex)
            .IsUnique()
            .HasFilter(WmsModelBuilding.NotDeletedFilter);
        builder.HasIndex(role => new { role.TenantId, role.LegacyId }, LegacyIndex)
            .IsUnique()
            .HasFilter(WmsModelBuilding.LegacyIdFilter);
    }
}

/// <summary>Tabelle <c>warehouse.wms_portal_access</c>: Kopf der Rechte eines Lagerkunden mit Versionsprüfung (WR-P16).</summary>
internal sealed class PortalAccessProfileConfiguration : IEntityTypeConfiguration<PortalAccessProfile>
{
    public const string TableName = "wms_portal_access";
    public const string ClientIndex = "ix_wms_portal_access_client";

    public void Configure(EntityTypeBuilder<PortalAccessProfile> builder)
    {
        builder.ConfigureWmsRow<PortalAccessProfile, PortalAccessProfileId>(TableName);

        builder.Property(profile => profile.WmsClientId).IsRequired();

        // Zähler der Änderungen an den Zeilen: so wird der Kopf mitgeschrieben und seine Versionsmarke geprüft (WR-P16).
        builder.Property(profile => profile.Revision).IsRequired();
        builder.ToTable(TableName, table => table.HasCheckConstraint("ck_wms_portal_access_revision", "revision >= 0"));

        builder.HasMany(profile => profile.Permissions)
            .WithOne()
            .HasForeignKey(permission => permission.AccessId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(profile => profile.Permissions).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(profile => profile.WmsClientId, ClientIndex)
            .IsUnique()
            .HasFilter(WmsModelBuilding.NotDeletedFilter);
    }
}

/// <summary>Tabelle <c>warehouse.wms_portal_permissions</c>: Lagerkunde (Kopf) × Rolle × Funktion, nur «berechtigt» wirkt.</summary>
internal sealed class PortalPermissionConfiguration : IEntityTypeConfiguration<PortalPermission>
{
    public const string TableName = "wms_portal_permissions";
    public const string UniqueIndex = "ix_wms_portal_permissions_access_role_function";
    public const string LegacyIndex = "ix_wms_portal_permissions_tenant_legacy";

    public void Configure(EntityTypeBuilder<PortalPermission> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(permission => permission.Id);
        builder.Property(permission => permission.Id).ValueGeneratedNever();
        builder.Property(permission => permission.TenantId).IsRequired();
        builder.Property(permission => permission.AccessId).IsWmsReference();
        builder.Property(permission => permission.RoleId).IsWmsReference();
        builder.Property(permission => permission.Function).IsWmsText(PortalLimits.FunctionMaxLength);
        builder.Property(permission => permission.IsEnabled).IsRequired();
        builder.Property(permission => permission.LegacyId);
        builder.Ignore(permission => permission.DomainEvents);

        // Eine Zeile je Kopf, Rolle und Funktion (3.7); deckt den Fremdschlüssel.
        builder.HasIndex(permission => new { permission.AccessId, permission.RoleId, permission.Function }, UniqueIndex).IsUnique();
        builder.HasIndex(permission => new { permission.TenantId, permission.LegacyId }, LegacyIndex)
            .IsUnique()
            .HasFilter(WmsModelBuilding.LegacyIdFilter);
    }
}

/// <summary>Tabelle <c>warehouse.wms_portal_accounts</c>: Portalkonten.</summary>
internal sealed class PortalAccountConfiguration : IEntityTypeConfiguration<PortalAccount>
{
    public const string TableName = "wms_portal_accounts";
    public const string EmailIndex = "ix_wms_portal_accounts_normalized_email";
    public const string LegacyIdentityIndex = "ix_wms_portal_accounts_legacy_identity";
    public const string ClientStatusIndex = "ix_wms_portal_accounts_client_status";
    public const string TenantStatusIndex = "ix_wms_portal_accounts_tenant_status";
    public const string RoleIndex = "ix_wms_portal_accounts_role";
    public const string LegacyUserIndex = "ix_wms_portal_accounts_tenant_legacy_user";

    public void Configure(EntityTypeBuilder<PortalAccount> builder)
    {
        builder.ConfigureWmsRow<PortalAccount, PortalAccountId>(TableName);
        builder.ToTable(TableName, table =>
        {
            table.HasCheckConstraint("ck_wms_portal_accounts_status", "status BETWEEN 1 AND 4");
            table.HasCheckConstraint("ck_wms_portal_accounts_failed_sign_ins", "failed_sign_ins >= 0");
        });

        builder.Property(account => account.WmsClientId).IsRequired();
        builder.Property(account => account.RoleId).IsWmsReference();
        builder.Property(account => account.Email).IsWmsText(PortalLimits.EmailMaxLength);
        builder.Property(account => account.NormalizedEmail).IsWmsText(PortalLimits.EmailMaxLength);
        builder.Property(account => account.FirstName).IsWmsText(PortalLimits.PersonNameMaxLength);
        builder.Property(account => account.LastName).IsWmsText(PortalLimits.PersonNameMaxLength);
        builder.Property(account => account.Street).IsWmsText(PortalLimits.StreetMaxLength);
        builder.Property(account => account.Zip).IsWmsText(PortalLimits.ZipMaxLength);
        builder.Property(account => account.City).IsWmsText(PortalLimits.CityMaxLength);
        builder.Property(account => account.State).IsWmsText(PortalLimits.StateMaxLength);
        builder.Property(account => account.Phone).IsWmsText(PortalLimits.PhoneMaxLength);
        builder.Property(account => account.Mobile).IsWmsText(PortalLimits.PhoneMaxLength);
        builder.Property(account => account.Language).IsWmsText(PortalLimits.LanguageLength);
        builder.Property(account => account.Status).HasConversion<short>().IsRequired();
        builder.Property(account => account.PasswordHash).HasMaxLength(PortalLimits.PasswordHashMaxLength);
        builder.Property(account => account.PasswordChangedAt);
        builder.Property(account => account.FailedSignIns).IsRequired();
        builder.Property(account => account.LockedOutUntil);
        builder.Property(account => account.LastSignInAt);
        builder.Property(account => account.InvitedAt);
        builder.Property(account => account.InvitedBy).HasMaxLength(PortalLimits.ActorMaxLength);
        builder.Property(account => account.IsMainAccount).IsRequired();
        builder.Property(account => account.LegacyIdentityId).HasMaxLength(PortalLimits.LegacyIdentityIdMaxLength);
        builder.Property(account => account.LegacyUserId);
        builder.Ignore(account => account.Contact);

        // Anmeldename eindeutig über alle Mandanten unter nicht gelöschten Konten (WR-P01).
        builder.HasIndex(account => account.NormalizedEmail, EmailIndex)
            .IsUnique()
            .HasFilter(WmsModelBuilding.NotDeletedFilter);

        // Wiederholbare Übernahme (AspNetUsers.Id).
        builder.HasIndex(account => account.LegacyIdentityId, LegacyIdentityIndex)
            .IsUnique()
            .HasFilter("legacy_identity_id IS NOT NULL");

        // Benutzerliste eines Lagerkunden (WR-P12).
        builder.HasIndex(account => new { account.WmsClientId, account.Status }, ClientStatusIndex);

        // Eingeladene Konten aller Lagerkunden (Stichtag, 7.4 W-P2); nicht in 3.7.
        builder.HasIndex(account => new { account.TenantId, account.Status }, TenantStatusIndex);

        // Konten einer Rolle (WR-P20); nicht in 3.7.
        builder.HasIndex(account => account.RoleId, RoleIndex);

        // Zuordnung alter WMS-Benutzer (B-6, IPortalAccountLookup); nicht in 3.7.
        builder.HasIndex(account => new { account.TenantId, account.LegacyUserId }, LegacyUserIndex)
            .HasFilter("legacy_user_id IS NOT NULL");
    }
}
