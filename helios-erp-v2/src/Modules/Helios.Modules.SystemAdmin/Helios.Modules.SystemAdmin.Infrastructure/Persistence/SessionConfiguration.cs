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

internal sealed class SessionConfiguration : IEntityTypeConfiguration<Session>
{
    public void Configure(EntityTypeBuilder<Session> builder)
    {
        // Sitzungen sind weder mandantengefiltert noch logisch löschbar: die Anmeldung findet
        // sie über den Token-Hash, bevor die Firma der Anfrage feststeht.
        builder.ToTable("sessions");

        builder.HasKey(session => session.Id);
        builder.Property(session => session.Id).IsGuidId();

        // Der Fremdschlüssel auf den Benutzer steht in dessen Konfiguration.
        builder.Property(session => session.UserId).HasConversion(new GuidIdConverter<UserId>());

        builder.Property(session => session.TokenHash)
            .HasMaxLength(Session.TokenHashLength)
            .IsFixedLength()
            .IsRequired();
        builder.Property(session => session.EndReason).HasMaxLength(Session.EndReasonMaxLength);
        builder.Property(session => session.ClientAddress).HasMaxLength(Session.ClientAddressMaxLength).IsRequired();
        builder.Property(session => session.UserAgent).HasMaxLength(Session.UserAgentMaxLength).IsRequired();

        builder.Ignore(session => session.DomainEvents);

        builder.HasIndex(session => session.TokenHash).IsUnique();
        builder.HasIndex(session => session.UserId);
    }
}
