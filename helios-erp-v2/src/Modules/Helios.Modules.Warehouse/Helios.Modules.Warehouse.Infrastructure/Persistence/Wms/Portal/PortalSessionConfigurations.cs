using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.Warehouse.Infrastructure.Persistence.Wms.Portal;

// Einmal-Links, Sitzungen und Protokoll des Kundenportals (Entwurf «Kundenportal» 3.2, 3.7). Mandantenbezogen ohne weiches
// Löschen; Token und Sitzungen sind über den Hash ohne Mandanten auffindbar (eindeutiger Index über alle Mandanten).

/// <summary>Tabelle <c>warehouse.wms_portal_tokens</c>.</summary>
internal sealed class PortalCredentialTokenConfiguration : IEntityTypeConfiguration<PortalCredentialToken>
{
    public const string TableName = "wms_portal_tokens";
    public const string HashIndex = "ix_wms_portal_tokens_token_hash";
    public const string OpenIndex = "ix_wms_portal_tokens_account_purpose_open";
    public const string ExpiresIndex = "ix_wms_portal_tokens_expires_at";

    public void Configure(EntityTypeBuilder<PortalCredentialToken> builder)
    {
        builder.ToTable(TableName, table => table.HasCheckConstraint("ck_wms_portal_tokens_purpose", "purpose IN (1, 2)"));
        builder.HasKey(token => token.Id);
        builder.Property(token => token.Id).IsGuidId();
        builder.Property(token => token.Version).IsRowVersionToken();
        builder.Property(token => token.TenantId).IsRequired();
        builder.Property(token => token.AccountId).IsWmsReference();
        builder.Property(token => token.Purpose).HasConversion<short>().IsRequired();
        builder.Property(token => token.TokenHash).HasMaxLength(PortalLimits.TokenHashLength).IsFixedLength().IsRequired();
        builder.Property(token => token.CreatedAt).IsRequired();
        builder.Property(token => token.ExpiresAt).IsRequired();
        builder.Property(token => token.UsedAt);
        builder.Property(token => token.RevokedAt);
        builder.Property(token => token.CreatedBy).IsWmsText(PortalLimits.ActorMaxLength);
        builder.Ignore(token => token.DomainEvents);

        builder.HasIndex(token => token.TokenHash, HashIndex).IsUnique();

        // Offene Links eines Kontos und Zwecks (Widerruf beim neuen Link, WR-P04); 3.7 nennt (account_id, ended_at), die
        // Tabelle hat kein ended_at.
        builder.HasIndex(token => new { token.AccountId, token.Purpose }, OpenIndex)
            .HasFilter("used_at IS NULL AND revoked_at IS NULL");

        // Tägliches Aufräumen abgelaufener Links (WP2 PortalSessionCleanupJob, WR-P61); nicht in 3.7.
        builder.HasIndex(token => token.ExpiresAt, ExpiresIndex);
    }
}

/// <summary>Tabelle <c>warehouse.wms_portal_sessions</c>.</summary>
internal sealed class PortalSessionConfiguration : IEntityTypeConfiguration<PortalSession>
{
    public const string TableName = "wms_portal_sessions";
    public const string HashIndex = "ix_wms_portal_sessions_token_hash";
    public const string AccountIndex = "ix_wms_portal_sessions_account_ended";
    public const string ExpiresIndex = "ix_wms_portal_sessions_expires_at";

    public void Configure(EntityTypeBuilder<PortalSession> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(session => session.Id);
        builder.Property(session => session.Id).IsGuidId();
        builder.Property(session => session.Version).IsRowVersionToken();
        builder.Property(session => session.TenantId).IsRequired();
        builder.Property(session => session.AccountId).IsWmsReference();
        builder.Property(session => session.TokenHash).HasMaxLength(PortalLimits.TokenHashLength).IsFixedLength().IsRequired();
        builder.Property(session => session.CreatedAt).IsRequired();
        builder.Property(session => session.LastSeenAt).IsRequired();
        builder.Property(session => session.ExpiresAt).IsRequired();
        builder.Property(session => session.EndedAt);
        builder.Property(session => session.EndReason).HasMaxLength(PortalLimits.EndReasonMaxLength);
        builder.Property(session => session.ClientAddress).IsWmsText(PortalLimits.ClientAddressMaxLength);
        builder.Property(session => session.UserAgent).IsWmsText(PortalLimits.UserAgentMaxLength);
        builder.Ignore(session => session.DomainEvents);

        builder.HasIndex(session => session.TokenHash, HashIndex).IsUnique();
        builder.HasIndex(session => new { session.AccountId, session.EndedAt }, AccountIndex);

        // Tägliches Aufräumen abgelaufener Sitzungen (WP2 PortalSessionCleanupJob, WR-P61); nicht in 3.7.
        builder.HasIndex(session => session.ExpiresAt, ExpiresIndex);
    }
}

/// <summary>Tabelle <c>warehouse.wms_portal_events</c>: nur anhängen (WR-P61).</summary>
internal sealed class PortalEventConfiguration : IEntityTypeConfiguration<PortalEvent>
{
    public const string TableName = "wms_portal_events";
    public const string AccountIndex = "ix_wms_portal_events_account_at";
    public const string AtIndex = "ix_wms_portal_events_at";
    public const string OrderOperationIndex = "ix_wms_portal_events_order_operation";

    /// <summary>Arten der Auftragsvorgänge mit Vorgangsschlüssel (WP4 <c>PortalOrderEvents</c>).</summary>
    public const string OrderOperationFilter = "kind IN ('order_created', 'order_changed', 'order_deleted')";

    public void Configure(EntityTypeBuilder<PortalEvent> builder)
    {
        builder.ToTable(TableName);
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).ValueGeneratedNever();
        builder.Property(entry => entry.TenantId).IsRequired();
        builder.Property(entry => entry.WmsClientId);
        builder.Property(entry => entry.AccountId);
        builder.Property(entry => entry.Kind).IsWmsText(PortalLimits.EventKindMaxLength);
        builder.Property(entry => entry.At).IsRequired();
        builder.Property(entry => entry.Actor).IsWmsText(PortalLimits.ActorMaxLength);
        builder.Property(entry => entry.SubjectId);
        builder.Property(entry => entry.Detail).HasMaxLength(PortalLimits.EventDetailMaxLength);

        builder.HasIndex(entry => new { entry.AccountId, entry.At }, AccountIndex);

        // Aufbewahrung (WR-P61) und Liste nach Zeit.
        builder.HasIndex(entry => entry.At, AtIndex);

        // Ein Auftragsvorgang je Konto, Art und Vorgangsschlüssel (WR-P42; detail = «‹Nr› op:‹Schlüssel›»): eine zweite,
        // gleichzeitige Anfrage mit derselben Idempotency-Key scheitert an diesem Index (409, nichts gespeichert, keine
        // zweiten Mails); ihre Wiederholung findet den ersten Vorgang. Nicht in 3.7.
        builder.HasIndex(entry => new { entry.AccountId, entry.Kind, entry.Detail }, OrderOperationIndex)
            .IsUnique()
            .HasFilter(OrderOperationFilter);
    }
}
