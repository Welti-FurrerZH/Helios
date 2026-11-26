using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Helios.Modules.SystemAdmin.Infrastructure.Persistence;

// Hinweis zu den Fremdschlüsseln ohne Navigation (Zuordnung -> Rolle, Zuordnung -> Benutzer,
// Sitzung -> Benutzer): sie sind jeweils in der Konfiguration der Hauptseite (Rolle, Benutzer)
// hinterlegt, unmittelbar nach deren Schlüssel. So hängt das Modell nicht davon ab, in welcher
// Reihenfolge EF Core die Konfigurationen dieser Datei anwendet.

internal sealed class ScreenAccessConfiguration : IEntityTypeConfiguration<ScreenAccess>
{
    /// <summary>Fremdschlüssel auf die Rolle; im Domänenmodell nicht als Eigenschaft sichtbar.</summary>
    public const string RoleIdProperty = "RoleId";

    public void Configure(EntityTypeBuilder<ScreenAccess> builder)
    {
        builder.ToTable("role_screen_access");

        builder.HasKey(access => access.Id);
        builder.Property(access => access.Id).IsGuidId();
        builder.Property<RoleId>(RoleIdProperty).HasConversion(new GuidIdConverter<RoleId>());

        builder.Property(access => access.ScreenKey).HasMaxLength(ScreenAccess.ScreenKeyMaxLength).IsRequired();

        builder.Ignore(access => access.Rights);
        builder.Ignore(access => access.DomainEvents);

        // Je Rolle und Maske gibt es höchstens einen Eintrag.
        builder.HasIndex(RoleIdProperty, nameof(ScreenAccess.ScreenKey)).IsUnique();
    }
}
